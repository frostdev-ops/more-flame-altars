// SPDX-License-Identifier: MIT
// Smooth terrain snapshots on Flame Altar placement and upgrades (0.5.13).
//
// When a Flame Altar is placed or upgraded, SyncBuildZones (client 0xee04b0 / server 0x978d00) calls
// EnqueueTerrainSnapshot(solidVoxelWorld, &newBox) (client 0x10d79c0 / server 0x83e460, only caller) and polls
// IsSnapshotDone(solidVoxelWorld, handle) (client 0x10e4490 / server 0x84b220, only caller) on each server step.
// Unlike Shroud removal right below it in VoxelWorld::update (10 ms budget), the terrain snapshot loop
// (client 0x10f6010..0x10f61bf / server 0x85d040..0x85d1ef) and the next step's updateMips (client 0x10f7050)
// have no time budget: an upgrade to level 2/3/4 (80/120/160 m) or 239 m reads and commits 8,000 / 27,000 /
// 64,000 / 216,000 4x4x4 m blocks in one server step, causing a brief pause (~1 s) at each upgrade.
//
// This hook splits any large snapshot box into disjoint 4 m-grid sub-boxes of at most MaxBlocksPerStep (512 = 8x8x8)
// blocks, preferring even (8 m level-5 mip) interior cuts so interior boundaries never trigger duplicate mip work.
// It feeds one sub-box at a time through the game's own two snapshot slots and returns the real first handle
// (low byte 0 or 1) to SyncBuildZones, so the game's own slot table and bounds stay intact.
using System.Runtime.InteropServices;
using Kiln;

namespace MoreFlameAltars;

/// <summary>The 32-byte axis-aligned box the game passes to EnqueueTerrainSnapshot (min xyz + pad, max xyz + pad).</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct SnapshotBox(
    float MinX, float MinY, float MinZ, float Pad0,
    float MaxX, float MaxY, float MaxZ, float Pad1)
{
    public SnapshotBox(float minX, float minY, float minZ, float maxX, float maxY, float maxZ)
        : this(minX, minY, minZ, 0f, maxX, maxY, maxZ, 0f) { }

    /// <summary>Exact 4 m (8-voxel) block bounds computed by VoxelWorld::update (floor(min * 0.25) .. ceil(max * 0.25)).</summary>
    public bool TryBlockBounds(out int bx0, out int by0, out int bz0, out int bx1, out int by1, out int bz1)
    {
        bx0 = by0 = bz0 = bx1 = by1 = bz1 = 0;
        if (!float.IsFinite(MinX) || !float.IsFinite(MinY) || !float.IsFinite(MinZ) ||
            !float.IsFinite(MaxX) || !float.IsFinite(MaxY) || !float.IsFinite(MaxZ))
            return false;
        const float limit = 1e7f;
        if (MathF.Abs(MinX) > limit || MathF.Abs(MinY) > limit || MathF.Abs(MinZ) > limit ||
            MathF.Abs(MaxX) > limit || MathF.Abs(MaxY) > limit || MathF.Abs(MaxZ) > limit)
            return false;
        bx0 = (int)MathF.Floor(MinX * 0.25f);
        by0 = (int)MathF.Floor(MinY * 0.25f);
        bz0 = (int)MathF.Floor(MinZ * 0.25f);
        bx1 = (int)MathF.Ceiling(MaxX * 0.25f);
        by1 = (int)MathF.Ceiling(MaxY * 0.25f);
        bz1 = (int)MathF.Ceiling(MaxZ * 0.25f);
        return bx1 > bx0 && by1 > by0 && bz1 > bz0;
    }

    public long BlockCount() =>
        TryBlockBounds(out var x0, out var y0, out var z0, out var x1, out var y1, out var z1)
            ? (long)(x1 - x0) * (y1 - y0) * (z1 - z0) : 0;
}

internal static unsafe class TerrainSnapshotHook
{
    private const string EnqueueSymbol = "more-flame-altars/TerrainSnapshotEnqueue";
    private const string DoneSymbol = "more-flame-altars/TerrainSnapshotDone";
    private const string DestroySymbol = "more-flame-altars/VoxelWorldDestroy";

    internal const int MaxTileSideBlocks = 8;
    internal const int MaxBlocksPerStep = MaxTileSideBlocks * MaxTileSideBlocks * MaxTileSideBlocks; // 512 (32x32x32 m)
    internal const int MaxSubBoxes = 4096;
    private const long MaxSplittableBlocks = 100_000_000; // sanity guard against corrupt huge boxes

    private static readonly List<HookHandle> _hooks = [];
    private static nuint _enqueueAddr, _doneAddr;
    private static volatile bool _installed;
    [ThreadStatic] private static bool _bypassEnqueue;
    [ThreadStatic] private static bool _bypassDone;

    private static readonly Controller _live = new(EnqueueNative, IsDoneNative);

    public static bool Installed => _installed;
    public static long ChunkedJobs => _live.ChunkedJobs;
    public static long SubBoxesDone => _live.SubBoxesDone;

    /// <summary>16-byte-aligned address inside a stack buffer (EnqueueTerrainSnapshot copies the box with movaps).</summary>
    internal static nuint Align16(void* raw) => ((nuint)raw + 15u) & ~(nuint)15u;

    /// <summary>Installs the three snapshot hooks once. False with the reason when Kiln or this game build cannot.</summary>
    public static bool Install(out string why)
    {
        why = "";
        if (_installed) return true;
        var added = new List<HookHandle>();
        try
        {
            if (!Hooks.Available) { why = "Kiln's hooks are not available on this game build"; return false; }
            GameSymbols.Load();
            if (!Symbols.TryGet(EnqueueSymbol, out var enqueue)) { why = "the game's terrain snapshot enqueue function was not found on this game build"; return false; }
            if (!Symbols.TryGet(DoneSymbol, out var done)) { why = "the game's terrain snapshot status function was not found on this game build"; return false; }
            if (!Symbols.TryGet(DestroySymbol, out var destroy)) { why = "the game's voxel world teardown function was not found on this game build"; return false; }
            _enqueueAddr = enqueue;
            _doneAddr = done;
            // Tear-down first so a destroyed world's pending sub-boxes are always forgotten once enqueueing can start.
            added.Add(Hooks.Detour(destroy, OnDestroy));
            added.Add(Hooks.Detour(done, OnIsDone));
            added.Add(Hooks.Detour(enqueue, OnEnqueue));
            _hooks.AddRange(added);
            _installed = true;
            return true;
        }
        catch (Exception e)
        {
            foreach (var h in added) h.Remove();
            _enqueueAddr = _doneAddr = 0;
            why = e.Message;
            return false;
        }
    }

    public static void Release()
    {
        _installed = false;
        foreach (var h in _hooks) h.Remove();
        _hooks.Clear();
        _live.Clear();
    }

    private static nuint OnEnqueue(HookCall call)
    {
        if (!_installed || _bypassEnqueue) return call.CallOriginal();
        var world = call[0];
        var boxPtr = call[1];
        if (world == 0 || boxPtr == 0 || !Memory.TryRead<SnapshotBox>(boxPtr, out var box))
            return call.CallOriginal();
        if (box.BlockCount() <= MaxBlocksPerStep && !_live.HasActiveJobs)
            return call.CallOriginal();
        return _live.Enqueue(world, box);
    }

    private static nuint OnIsDone(HookCall call)
    {
        // TerrainSnapshotDone sets only al (mov al, 1 / xor al, al); mask to byte so upper rax bits stay clear.
        if (!_installed || _bypassDone || !_live.HasActiveJobs) return (byte)call.CallOriginal();
        return _live.IsDone(call[0], (ushort)call[1]) ? (nuint)1 : 0;
    }

    private static nuint OnDestroy(HookCall call)
    {
        _live.ForgetWorld(call[0]);
        return call.CallOriginal();
    }

    private static ushort EnqueueNative(nuint world, SnapshotBox box)
    {
        byte* raw = stackalloc byte[32 + 15];
        var aligned = Align16(raw);
        *(SnapshotBox*)aligned = box;
        var prev = _bypassEnqueue;
        _bypassEnqueue = true;
        try
        {
            return (ushort)((delegate* unmanaged<nuint, nuint, uint>)_enqueueAddr)(world, aligned);
        }
        finally
        {
            _bypassEnqueue = prev;
        }
    }

    private static bool IsDoneNative(nuint world, ushort handle)
    {
        var prev = _bypassDone;
        _bypassDone = true;
        try
        {
            return ((delegate* unmanaged<nuint, uint, byte>)_doneAddr)(world, handle) != 0;
        }
        finally
        {
            _bypassDone = prev;
        }
    }

    /// <summary>Splits <paramref name="box"/> into disjoint 4 m-aligned sub-boxes strictly contained in
    /// <paramref name="box"/>, each covering at most <paramref name="maxSide"/>^3 blocks. Interior cuts prefer
    /// even block indices (8 m level-5 mip boundaries) without adding sliver slices.</summary>
    internal static SnapshotBox[] SplitBox(SnapshotBox box, int maxSide = MaxTileSideBlocks)
    {
        if (maxSide < 1) maxSide = MaxTileSideBlocks;
        if (!box.TryBlockBounds(out var bx0, out var by0, out var bz0, out var bx1, out var by1, out var bz1))
            return [box];
        long nx = (long)bx1 - bx0, ny = (long)by1 - by0, nz = (long)bz1 - bz0;
        long total = nx * ny * nz;
        long cap = (long)maxSide * maxSide * maxSide;
        if (total <= cap || total > MaxSplittableBlocks) return [box];

        // Guard against any abnormally huge non-altar box allocating unbounded sub-boxes.
        var step = maxSide;
        while (((nx + step - 1) / step) * ((ny + step - 1) / step) * ((nz + step - 1) / step) > MaxSubBoxes)
            step = checked(step * 2);

        var xs = PartitionAxis(bx0, bx1, step);
        var ys = PartitionAxis(by0, by1, step);
        var zs = PartitionAxis(bz0, bz1, step);
        var result = new SnapshotBox[xs.Count * ys.Count * zs.Count];
        var idx = 0;
        foreach (var (sx0, sx1) in xs)
        foreach (var (sy0, sy1) in ys)
        foreach (var (sz0, sz1) in zs)
        {
            result[idx++] = new SnapshotBox(
                MathF.Max(sx0 * 4f, box.MinX),
                MathF.Max(sy0 * 4f, box.MinY),
                MathF.Max(sz0 * 4f, box.MinZ),
                MathF.Min(sx1 * 4f, box.MaxX),
                MathF.Min(sy1 * 4f, box.MaxY),
                MathF.Min(sz1 * 4f, box.MaxZ));
        }
        return result;
    }

    private static List<(int Start, int End)> PartitionAxis(int b0, int b1, int maxStep)
    {
        var cuts = new List<(int Start, int End)>();
        var cur = b0;
        while (cur < b1)
        {
            var left = b1 - cur;
            if (left <= maxStep)
            {
                cuts.Add((cur, b1));
                break;
            }
            var remSlices = (left + maxStep - 1) / maxStep;
            var step = Math.Min(maxStep, (left + remSlices - 1) / remSlices);
            var next = cur + step;
            if ((next & 1) != 0)
            {
                if (next + 1 - cur <= maxStep && next + 1 < b1)
                    next++;
                else if (next - 1 > cur && (long)(b1 - (next - 1)) <= (long)(remSlices - 1) * maxStep)
                    next--;
            }
            cuts.Add((cur, next));
            cur = next;
        }
        return cuts;
    }

    internal sealed class Controller
    {
        private sealed class Job(SnapshotBox[] subBoxes, ushort currentHandle, int nextIndex)
        {
            public readonly SnapshotBox[] SubBoxes = subBoxes;
            public ushort CurrentHandle = currentHandle;
            public int NextIndex = nextIndex;
        }

        private readonly Func<nuint, SnapshotBox, ushort> _enqueueRaw;
        private readonly Func<nuint, ushort, bool> _isDoneRaw;
        private readonly int _maxSide;
        private readonly object _gate = new();
        private readonly Dictionary<(nuint World, ushort Handle), Job> _jobs = new();
        private int _activeCount;
        private long _chunkedJobs, _subBoxesDone;

        public Controller(Func<nuint, SnapshotBox, ushort> enqueueRaw, Func<nuint, ushort, bool> isDoneRaw,
            int maxSide = MaxTileSideBlocks)
        {
            _enqueueRaw = enqueueRaw;
            _isDoneRaw = isDoneRaw;
            _maxSide = maxSide;
        }

        public bool HasActiveJobs => Volatile.Read(ref _activeCount) > 0;
        public int ActiveJobs => Volatile.Read(ref _activeCount);
        public long ChunkedJobs => Interlocked.Read(ref _chunkedJobs);
        public long SubBoxesDone => Interlocked.Read(ref _subBoxesDone);

        public ushort Enqueue(nuint world, SnapshotBox box)
        {
            if (world == 0) return _enqueueRaw(world, box);
            var subs = SplitBox(box, _maxSide);
            if (subs.Length <= 1 && !HasActiveJobs) return _enqueueRaw(world, box);
            lock (_gate)
            {
                // Collision-proof invariant: while any active job on this world is pending a slot or migrated off its
                // original slot (CurrentSlot != OrigSlot), back off (return 0) so SyncBuildZones retries next step.
                // Otherwise every active job occupies its OrigSlot in the game's 2-slot array, so the real slot
                // returned by _enqueueRaw has a different low byte and can never collide with an existing key.
                foreach (var kv in _jobs)
                {
                    if (kv.Key.World != world) continue;
                    var j = kv.Value;
                    if (j.CurrentHandle == 0 || (j.CurrentHandle & 0xFF) != (kv.Key.Handle & 0xFF))
                        return 0;
                }
                if (subs.Length <= 1) return _enqueueRaw(world, box);
                var first = _enqueueRaw(world, subs[0]);
                if (first == 0) return 0;
                _jobs[(world, first)] = new Job(subs, first, nextIndex: 1);
                Volatile.Write(ref _activeCount, _jobs.Count);
                Interlocked.Increment(ref _chunkedJobs);
                return first;
            }
        }

        public bool IsDone(nuint world, ushort handle)
        {
            if (world == 0 || handle == 0) return _isDoneRaw(world, handle);
            lock (_gate)
            {
                if (!_jobs.TryGetValue((world, handle), out var job))
                    return _isDoneRaw(world, handle);

                if (job.CurrentHandle != 0)
                {
                    if (!_isDoneRaw(world, job.CurrentHandle)) return false;
                    job.CurrentHandle = 0;
                    Interlocked.Increment(ref _subBoxesDone);
                }

                if (job.NextIndex < job.SubBoxes.Length)
                {
                    var next = _enqueueRaw(world, job.SubBoxes[job.NextIndex]);
                    if (next != 0)
                    {
                        job.CurrentHandle = next;
                        job.NextIndex++;
                    }
                    return false;
                }

                _jobs.Remove((world, handle));
                Volatile.Write(ref _activeCount, _jobs.Count);
                return true;
            }
        }

        public void ForgetWorld(nuint world)
        {
            if (world == 0 || !HasActiveJobs) return;
            lock (_gate)
            {
                List<(nuint, ushort)>? remove = null;
                foreach (var key in _jobs.Keys)
                {
                    if (key.World != world) continue;
                    remove ??= [];
                    remove.Add(key);
                }
                if (remove is null) return;
                foreach (var key in remove) _jobs.Remove(key);
                Volatile.Write(ref _activeCount, _jobs.Count);
            }
        }

        public void Clear()
        {
            lock (_gate)
            {
                _jobs.Clear();
                Volatile.Write(ref _activeCount, 0);
            }
        }
    }
}
