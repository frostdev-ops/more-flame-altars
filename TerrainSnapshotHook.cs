// SPDX-License-Identifier: MIT
// Flame Altar upgrades without one long step (0.5.13).
//
// When a base area is new or grows, the game copies the terrain of its whole box into the terrain it saves: it puts the
// box into one of two slots of the voxel world (EnqueueTerrainSnapshot, server 0x83e460 / client 0x10d79c0 on builds
// 27410843 / 27410447), and the next VoxelWorld::update (0x85c300 / 0x10f52d0) copies every 4 m block of it at once, with
// no time budget (loop at 0x85d040 / 0x10f6010). Measured on a dedicated server: the step of an upgrade to level 4
// (160 m, 68,921 blocks) takes 120 to 160 ms instead of 17, however many altars there are.
//
// The mod hooks only the update. Before it, the box in a slot is narrowed to the next piece; after it, the whole box is
// put back, and while pieces are left the slot is "not done" again. So the game copies one piece per update, a few
// milliseconds' worth, with its own code. The handle stays the game's own, and between two updates the slot is as the
// game wrote it: without the hook (an unload in the middle) the game copies the whole box in one step, as it always did.
// Terrain the game has not loaded yet, saves and edits work as before: each piece copies what is there at that moment.
//
// A world's start asks for every altar at once, two at a time, and an altar's Shroud goes only once it has a slot. Only
// the first few of such a burst are split; the rest is the game's own, so the last altar does not wait for minutes.
using System.Diagnostics;
using System.Runtime.InteropServices;
using Kiln;

namespace MoreFlameAltars;

/// <summary>The box in a snapshot slot (min xyz + pad, max xyz + pad), in metres.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct SnapshotBox(
    float MinX, float MinY, float MinZ, float Pad0,
    float MaxX, float MaxY, float MaxZ, float Pad1)
{
    public SnapshotBox(float minX, float minY, float minZ, float maxX, float maxY, float maxZ)
        : this(minX, minY, minZ, 0f, maxX, maxY, maxZ, 0f) { }

    /// <summary>The 4 m blocks the update copies: floor(min * 0.25) up to ceil(max * 0.25), without the last.</summary>
    public bool TryBlocks(out (int X, int Y, int Z) from, out (int X, int Y, int Z) to)
    {
        const float limit = 1e6f;  // also false for NaN
        if (!(MathF.Abs(MinX) < limit && MathF.Abs(MinY) < limit && MathF.Abs(MinZ) < limit &&
              MathF.Abs(MaxX) < limit && MathF.Abs(MaxY) < limit && MathF.Abs(MaxZ) < limit))
        {
            from = to = default;
            return false;
        }
        from = ((int)MathF.Floor(MinX * 0.25f), (int)MathF.Floor(MinY * 0.25f), (int)MathF.Floor(MinZ * 0.25f));
        to = ((int)MathF.Ceiling(MaxX * 0.25f), (int)MathF.Ceiling(MaxY * 0.25f), (int)MathF.Ceiling(MaxZ * 0.25f));
        return to.X > from.X && to.Y > from.Y && to.Z > from.Z;
    }

    public long BlockCount() => TryBlocks(out var a, out var b) ? (long)(b.X - a.X) * (b.Y - a.Y) * (b.Z - a.Z) : 0;
}

/// <summary>Feeds a voxel world's two snapshot slots to the game's update piece by piece. Works on the slots' memory only
/// (the offline checks run it on slots of their own).</summary>
internal sealed unsafe class SnapshotPieces
{
    // A slot: handle u16 at 0 (0 = free), sequence u8 at 2, done u8 at 3, the box at 0x10.
    internal const int Slots = 2, SlotSize = 0x30, Done = 3, Box = 0x10;

    /// <summary>A piece is a row of tiles of up to 8 x 8 x 8 blocks, cut on the world's 32 m grid: the terrain's coarser
    /// levels have their borders there too, so no two pieces rebuild the same coarse cell.</summary>
    internal const int TileShift = 3, MaxTiles = 16;

    /// <summary>A box of at most this many blocks is not split: a new altar's (40 m, up to 1,331 blocks) takes 3 to 5 ms.
    /// It does not count as one of a burst either, so an upgrade right after a few new altars is split.</summary>
    internal const int SmallBox = 2048;

    /// <summary>What an update with a piece should take, in ms; the next piece's size follows the last one's time.</summary>
    internal const double TargetMs = 4;

    /// <summary>More split boxes than this within <see cref="BurstMs"/> are a world's start, not a player at an altar.</summary>
    internal const int Burst = 6;
    internal const long BurstMs = 10_000;

    /// <summary>A slot not seen for this long is another world's at the same address: its box starts from the beginning.</summary>
    internal const long StaleMs = 5_000;

    private sealed class Job
    {
        public nuint Slot;
        public ushort Handle;
        public SnapshotBox Whole;
        public bool Split, Narrowed;
        public (int X, int Y, int Z) From, To, At, End;  // the box's blocks, the next piece's first and end block
        public int Tiles = 1;
        public long Seen;
    }

    private readonly object _gate = new();
    private readonly List<Job> _jobs = [];
    private readonly long[] _starts = new long[Burst];  // when the last split boxes began, a ring
    private int _nextStart;

    public SnapshotPieces() => Array.Fill(_starts, long.MinValue / 2);

    /// <summary>A slot waits for the update. Two reads: this is all the hook does while no altar changes.</summary>
    public static bool AnyOpen(nuint slots) => Open(slots) || Open(slots + SlotSize);

    private static bool Open(nuint slot) => *(ushort*)slot != 0 && *(byte*)(slot + Done) == 0;

    /// <summary>Before the update: each waiting slot's box becomes its next piece. False when there is nothing to split.</summary>
    public bool Narrow(nuint slots, long now)
    {
        var any = false;
        lock (_gate)
            for (var i = 0; i < Slots; i++)
            {
                var slot = slots + (nuint)(i * SlotSize);
                if (!Open(slot)) continue;
                var job = JobOf(slot, now);
                if (!job.Split) continue;
                job.End = (Cut(job.At.X, 1, job.To.X), Cut(job.At.Y, 1, job.To.Y), Cut(job.At.Z, job.Tiles, job.To.Z));
                var w = job.Whole;
                *(SnapshotBox*)(slot + Box) = new SnapshotBox(
                    MathF.Max(w.MinX, job.At.X * 4f), MathF.Max(w.MinY, job.At.Y * 4f), MathF.Max(w.MinZ, job.At.Z * 4f), w.Pad0,
                    MathF.Min(w.MaxX, job.End.X * 4f), MathF.Min(w.MaxY, job.End.Y * 4f), MathF.Min(w.MaxZ, job.End.Z * 4f), w.Pad1);
                job.Narrowed = any = true;
            }
        return any;
    }

    /// <summary>After the update that took <paramref name="ms"/>: the whole boxes are back, and a slot whose piece was
    /// copied waits again until its last piece.</summary>
    public void Restore(nuint slots, double ms)
    {
        lock (_gate)
            foreach (var job in _jobs)
            {
                if (!job.Narrowed || job.Slot - slots >= Slots * SlotSize) continue;
                job.Narrowed = false;
                if (*(ushort*)job.Slot != job.Handle) continue;
                *(SnapshotBox*)(job.Slot + Box) = job.Whole;
                if (*(byte*)(job.Slot + Done) == 0) continue;  // the other slot's turn, or its terrain is not loaded yet
                var tiles = ((job.End.Z - 1) >> TileShift) - (job.At.Z >> TileShift) + 1;
                job.Tiles = (int)Math.Clamp(tiles * TargetMs / Math.Max(ms, 0.01), 1, Math.Min(job.Tiles * 2, MaxTiles));
                job.At.Z = job.End.Z;
                if (job.At.Z >= job.To.Z) { job.At.Z = job.From.Z; job.At.Y = job.End.Y; }
                if (job.At.Y >= job.To.Y) { job.At.Y = job.From.Y; job.At.X = job.End.X; }
                if (job.At.X < job.To.X) *(byte*)(job.Slot + Done) = 0;
            }
    }

    private static int Cut(int at, int tiles, int end) => Math.Min(end, ((at >> TileShift) + tiles) << TileShift);

    private Job JobOf(nuint slot, long now)
    {
        var handle = *(ushort*)slot;
        var box = *(SnapshotBox*)(slot + Box);
        foreach (var known in _jobs)
            if (known.Slot == slot && known.Handle == handle && known.Whole == box && now - known.Seen < StaleMs)
            {
                known.Seen = now;
                return known;
            }
        _jobs.RemoveAll(j => j.Slot == slot || now - j.Seen >= StaleMs);
        var job = new Job { Slot = slot, Handle = handle, Whole = box, Seen = now };
        if (box.BlockCount() > SmallBox && now - _starts[_nextStart] >= BurstMs && box.TryBlocks(out job.From, out job.To))
        {
            job.Split = true;
            job.At = job.From;
            _starts[_nextStart] = now;
            _nextStart = (_nextStart + 1) % Burst;
        }
        _jobs.Add(job);
        return job;
    }
}

internal static unsafe class TerrainSnapshotHook
{
    private const string UpdateSymbol = "more-flame-altars/VoxelWorldUpdate";

    /// <summary>EnqueueTerrainSnapshot from its first to its last byte. It writes a slot, so with every byte as read, the
    /// slots' count, size and fields are what <see cref="SnapshotPieces"/> takes them for; the hole says where they are.</summary>
    internal const string EnqueueCode =
        "4C 8B CA 48 8D 81 {slots:d32} 33 D2 44 8B C2 90 66 39 10 74 11 49 FF C0 48 83 C0 30 49 83 F8 02 72 EE 0F B7 C2 C3 " +
        "0F B6 48 02 41 BA 01 00 00 00 84 C9 8B D1 41 0F 44 D2 8D 4A 01 88 48 02 0F B6 CA 66 C1 E1 08 66 41 0B C8 66 89 08 " +
        "41 0F 28 01 0F 11 40 10 41 0F 28 49 10 0F 11 48 20 C6 40 03 00 0F B7 00 C3";

    private static readonly SnapshotPieces _pieces = new();
    private static HookHandle? _hook;
    private static nuint _slots;

    /// <summary>Installs the hook once. False with the reason when Kiln or this game build cannot.</summary>
    public static bool Install(out string why)
    {
        why = "";
        if (_hook is not null) return true;
        try
        {
            if (!Hooks.Available) { why = "Kiln's hooks are not available on this game build"; return false; }
            GameSymbols.Load();
            if (!Symbols.TryGet(UpdateSymbol, out var update)) { why = "the game's voxel world update was not found on this game build"; return false; }
            var enqueue = Symbols.Find(EnqueueCode);
            var slots = enqueue == 0 ? 0 : Symbols.Hole(EnqueueCode, enqueue, "slots");
            if (slots is <= 0 or > 0x10000) { why = "the game's terrain snapshot slots are not as the mod expects them on this game build"; return false; }
            _slots = (nuint)slots;
            _hook = Hooks.Detour(update, OnUpdate);
            return true;
        }
        catch (Exception e)
        {
            why = e.Message;
            return false;
        }
    }

    public static void Release()
    {
        _hook?.Remove();
        _hook = null;
    }

    // Every voxel world of the game comes through here; only the one a server (or a hosting game) runs has slots in use.
    private static nuint OnUpdate(HookCall call)
    {
        var slots = call[0] + _slots;
        if (!SnapshotPieces.AnyOpen(slots) || !_pieces.Narrow(slots, Environment.TickCount64)) return call.CallOriginal();
        var from = Stopwatch.GetTimestamp();
        try { return call.CallOriginal(); }
        finally { _pieces.Restore(slots, Stopwatch.GetElapsedTime(from).TotalMilliseconds); }
    }
}
