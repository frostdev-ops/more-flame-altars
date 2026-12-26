// SPDX-License-Identifier: MIT
// Offline checks for altar upgrades without one long step (0.5.13, TerrainSnapshotHook.cs): the mod's splitting runs on
// two slots laid out as the game's, filled, copied and freed as the game's own functions do it (read on server build
// 27410843 and client build 27410447).
using System.Runtime.InteropServices;
using System.Text.Json;
using MoreFlameAltars;

internal static unsafe class SnapshotChecks
{
    /// <summary>The game's side: the enqueue, the "done" question and the update's snapshot part, on real slot memory.</summary>
    private sealed class Game : IDisposable
    {
        private readonly byte* _slots = (byte*)NativeMemory.AlignedAlloc(2 * 0x30, 16);
        private HashSet<(int, int, int)> _dirty = [];
        public readonly Dictionary<(int X, int Y, int Z), int> Copies = [];
        public readonly HashSet<(int, int, int)> Coarse = [];
        public int Updates, MostBlocks, CoarseRebuilt;
        public double MostMs, MsPerBlock = 0.002;
        public Func<SnapshotBox, bool> Loaded = _ => true;

        public Game() => new Span<byte>(_slots, 2 * 0x30).Clear();
        public void Dispose() => NativeMemory.AlignedFree(_slots);
        public nuint Slots => (nuint)_slots;
        public SnapshotBox BoxOf(ushort handle) => *(SnapshotBox*)(_slots + (handle & 0xff) * 0x30 + 0x10);
        public bool Waiting(ushort handle) => *(ushort*)(_slots + (handle & 0xff) * 0x30) == handle && _slots[(handle & 0xff) * 0x30 + 3] == 0;

        public ushort Enqueue(SnapshotBox box)
        {
            for (var i = 0; i < 2; i++)
            {
                var s = _slots + i * 0x30;
                if (*(ushort*)s != 0) continue;
                var seq = s[2] == 0 ? (byte)1 : s[2];
                s[2] = (byte)(seq + 1);
                *(ushort*)s = (ushort)((seq << 8) | i);
                *(SnapshotBox*)(s + 0x10) = box;
                s[3] = 0;
                return *(ushort*)s;
            }
            return 0;
        }

        public bool IsDone(ushort handle)
        {
            var s = _slots + (handle & 0xff) * 0x30;
            if (handle == 0 || *(ushort*)s != handle || s[3] == 0) return false;
            *(ushort*)s = 0;
            return true;
        }

        /// <summary>One update: the coarse cells of the blocks written last time, then the first waiting slot whose terrain
        /// is loaded, its whole box at once. Returns the time it takes.</summary>
        public double Update()
        {
            Updates++;
            var coarse = _dirty.Count;
            CoarseRebuilt += coarse;
            Coarse.UnionWith(_dirty);
            _dirty = [];
            var blocks = 0;
            for (var i = 0; i < 2; i++)
            {
                var s = _slots + i * 0x30;
                var b = *(SnapshotBox*)(s + 0x10);
                if (*(ushort*)s == 0 || s[3] != 0 || !Loaded(b)) continue;
                for (var x = (int)MathF.Floor(b.MinX * 0.25f); x < (int)MathF.Ceiling(b.MaxX * 0.25f); x++)
                for (var y = (int)MathF.Floor(b.MinY * 0.25f); y < (int)MathF.Ceiling(b.MaxY * 0.25f); y++)
                for (var z = (int)MathF.Floor(b.MinZ * 0.25f); z < (int)MathF.Ceiling(b.MaxZ * 0.25f); z++)
                {
                    blocks++;
                    Copies[(x, y, z)] = Copies.GetValueOrDefault((x, y, z)) + 1;
                    _dirty.Add((x >> 1, y >> 1, z >> 1));
                }
                s[3] = 1;
                break;
            }
            MostBlocks = Math.Max(MostBlocks, blocks);
            var ms = 0.3 + blocks * MsPerBlock + coarse * MsPerBlock;
            MostMs = Math.Max(MostMs, ms);
            return ms;
        }

        /// <summary>An update with the hook in.</summary>
        public void Update(SnapshotPieces pieces, long now)
        {
            if (!SnapshotPieces.AnyOpen(Slots) || !pieces.Narrow(Slots, now)) { Update(); return; }
            pieces.Restore(Slots, Update());
        }
    }

    private static SnapshotBox Altar(float x, float y, float z, float side)
    {
        var h = side / 2;
        return new SnapshotBox(x - h, y - h, z - h, x + h, y + h, z + h);
    }

    public static int Run()
    {
        var n = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("snapshot: " + name);
            n++;
        }
        var now = 1_000_000L;

        // every size an altar's area can have, on and off the block grid, on both sides of 0: every block of the box once,
        // none beside it, the handle and the box in the slot the game's own between two updates, no long update
        foreach (var side in new[] { 40f, 80f, 120f, 160f, 239f })
        foreach (var (x, y, z) in new[] { (0f, 0f, 0f), (2613.4f, 211.7f, 1187.9f), (-51.3f, 16.2f, 33f) })
        {
            using var game = new Game();
            var pieces = new SnapshotPieces();
            var box = Altar(x, y, z, side);
            var what = $"{side} m at {x}, {y}, {z}";
            var handle = game.Enqueue(box);
            var whole = true;
            while (!game.IsDone(handle))
            {
                game.Update(pieces, now += 16);
                whole &= game.BoxOf(handle) == box;
                if (game.Updates > 3000) throw new Exception($"snapshot: {what} never ends");
            }
            var updates = game.Updates;
            game.Update();
            Check(whole, $"{what}: the slot holds the game's own box between two updates");
            Check(game.Copies.Count == box.BlockCount() && game.Copies.Values.All(c => c == 1),
                $"{what}: every block copied once ({game.Copies.Count} of {box.BlockCount()}, most {game.Copies.Values.Max()} times)");
            box.TryBlocks(out var a, out var b);
            Check(game.Copies.Keys.All(k => k.X >= a.X && k.Y >= a.Y && k.Z >= a.Z && k.X < b.X && k.Y < b.Y && k.Z < b.Z), $"{what}: no block beside the box");
            Check(game.CoarseRebuilt == game.Coarse.Count, $"{what}: no coarse cell is rebuilt twice ({game.CoarseRebuilt} for {game.Coarse.Count})");
            Check(game.MostMs < 3 * SnapshotPieces.TargetMs, $"{what}: the longest update takes {game.MostMs:0.0} ms");
            var rows = ((b.X - 1 >> 3) - (a.X >> 3) + 1) * ((b.Y - 1 >> 3) - (a.Y >> 3) + 1);
            Check(updates <= 4 + rows + box.BlockCount() * 0.002 / SnapshotPieces.TargetMs * 2, $"{what}: {rows} rows done after {updates} updates");
            if (x == 0) Console.WriteLine($"[snapshot] {side} m: {box.BlockCount()} blocks, {updates} updates, at most {game.MostBlocks} blocks and {game.MostMs:0.0} ms in one (at once: {box.BlockCount() * 0.002:0} ms)");
        }

        // a slow machine: pieces stay at one tile, and it still ends
        {
            using var game = new Game { MsPerBlock = 0.02 };
            var pieces = new SnapshotPieces();
            var box = Altar(100, 100, 100, 160);
            var handle = game.Enqueue(box);
            while (!game.IsDone(handle)) { game.Update(pieces, now += 16); if (game.Updates > 1000) throw new Exception("snapshot: slow machine never ends"); }
            Check(game.MostBlocks <= 512 && game.Copies.Count == box.BlockCount(), $"ten times slower: at most one tile an update ({game.MostBlocks} blocks)");
        }

        // unloaded in the middle: the game's own update finishes the box, and the slot is free afterwards
        foreach (var after in new[] { 1, 2, 7 })
        {
            using var game = new Game();
            var pieces = new SnapshotPieces();
            var box = Altar(500, 80, 500, 160);
            var handle = game.Enqueue(box);
            for (var i = 0; i < after; i++) game.Update(pieces, now += 16);
            Check(game.Waiting(handle) && game.Copies.Count < box.BlockCount(), $"after {after} update(s) the base is not done");
            game.Update();
            Check(game.IsDone(handle) && game.Copies.Count == box.BlockCount(), $"unloaded after {after} update(s): the game copies the rest at once");
            Check(game.Enqueue(box) != 0 && game.Enqueue(box) != 0, "both slots are free again");
        }

        // terrain that is not loaded: that slot waits as before and does not hold up the other one
        {
            using var game = new Game { Loaded = b => b.MinX < 5000 };
            var pieces = new SnapshotPieces();
            var (far, near) = (Altar(9000, 0, 0, 160), Altar(0, 0, 0, 160));
            ushort first = game.Enqueue(far), second = game.Enqueue(near);
            while (!game.IsDone(second)) { game.Update(pieces, now += 16); if (game.Updates > 500) throw new Exception("snapshot: the near altar waits for the far one"); }
            Check(game.Copies.Count == near.BlockCount() && game.Waiting(first) && game.BoxOf(first) == far, "a far altar waits, the near one is done");
            game.Loaded = _ => true;
            while (!game.IsDone(first)) { game.Update(pieces, now += 16); if (game.Updates > 1000) throw new Exception("snapshot: the far altar never ends"); }
            Check(game.Copies.Count == near.BlockCount() + far.BlockCount() && game.Copies.Values.All(c => c == 1), "the far altar follows once its terrain is there");
        }

        // the slot's next box is a new one: also with the old handle (a world loaded again at the same address)
        {
            using var game = new Game();
            var pieces = new SnapshotPieces();
            var (one, two) = (Altar(0, 0, 0, 120), Altar(800, 0, 0, 80));
            var handle = game.Enqueue(one);
            for (var i = 0; i < 5; i++) game.Update(pieces, now += 16);
            new Span<byte>((void*)game.Slots, 0x30).Clear();
            Check(game.Enqueue(two) == handle, "the new world gives the same handle");
            while (!game.IsDone(handle)) game.Update(pieces, now += 16);
            Check(game.Copies.Count(k => k.Key.X >= 150) == two.BlockCount(), "another box in the slot starts from its beginning");
            new Span<byte>((void*)game.Slots, 0x30).Clear();
            handle = game.Enqueue(one);
            for (var i = 0; i < 5; i++) game.Update(pieces, now += 16);
            game.Copies.Clear();
            now += SnapshotPieces.StaleMs;
            while (!game.IsDone(handle)) game.Update(pieces, now += 16);
            Check(game.Copies.Count == one.BlockCount(), "the same box in a world loaded again starts from its beginning");
        }

        // a world's start: 128 altars at once. Only the first few are split, so the last one's slot comes soon
        {
            using var game = new Game();
            var pieces = new SnapshotPieces();
            var boxes = Enumerable.Range(0, 128).Select(i => Altar(i % 12 * 200, 0, i / 12 * 200, 80)).ToArray();
            var open = new List<ushort>();
            int next = 0, lastSlot = 0;
            while (next < boxes.Length || open.Count > 0)
            {
                open.RemoveAll(game.IsDone);
                while (next < boxes.Length && game.Enqueue(boxes[next]) is var h and not 0) { open.Add(h); next++; lastSlot = game.Updates; }
                game.Update(pieces, now += 16);
                if (game.Updates > 5000) throw new Exception("snapshot: a start never ends");
            }
            Check(game.Copies.Count == boxes.Sum(b => b.BlockCount()) && game.Copies.Values.All(c => c == 1), "a start copies every block once");
            Check(lastSlot < 128 + 100, $"a start with 128 altars: the last one has its slot after {lastSlot} updates (the game's own: 127)");
            // and a player at an altar later on gets pieces again
            game.MostBlocks = 0;
            var handle = game.Enqueue(Altar(0, 5000, 0, 160));
            now += SnapshotPieces.BurstMs;
            while (!game.IsDone(handle)) game.Update(pieces, now += 16);
            Check(game.MostBlocks < 10_000, $"after a start, an upgrade is split again ({game.MostBlocks} blocks at most)");
        }

        // boxes the mod leaves alone
        {
            using var game = new Game();
            var pieces = new SnapshotPieces();
            for (var i = 0; i < 20; i++)
            {
                var placed = game.Enqueue(Altar(i * 50.3f, 16.7f, 16.7f, 40));
                Check(!pieces.Narrow(game.Slots, now), "a new altar's box is not split");
                game.Update();
                if (!game.IsDone(placed)) throw new Exception("snapshot: a new altar's box is not done at once");
            }
            var upgraded = game.Enqueue(Altar(0, 0, 0, 80));
            Check(pieces.Narrow(game.Slots, now), "an upgrade right after twenty new altars is split");
            pieces.Restore(game.Slots, game.Update());
            Check(game.Waiting(upgraded), "and not done after its first piece");
            using var odd = new Game();
            odd.Enqueue(new SnapshotBox(float.NaN, 0, 0, 100, 100, 100));
            Check(!pieces.Narrow(odd.Slots, now), "a box that is no box is not split");
        }

        // no altar changes: nothing is done and nothing allocated
        {
            using var game = new Game();
            var before = GC.GetAllocatedBytesForCurrentThread();
            var any = false;
            for (var i = 0; i < 1000; i++) any |= SnapshotPieces.AnyOpen(game.Slots);
            Check(!any && GC.GetAllocatedBytesForCurrentThread() == before, "without a changed altar the hook reads two numbers");
        }

        // the game's enqueue, byte for byte the same on server 27410843 and client 27410447, says where the slots are
        var code = Convert.FromHexString(
            "4C8BCA488D81401A000033D2448BC290663910741149FFC04883C0304983F80272EE0FB7C2C3" +
            "0FB6480241BA0100000084C98BD1410F44D28D4A018848020FB6CA66C1E10866410BC8668908" +
            "410F28010F114010410F2849100F114820C64003000FB700C3");
        Check(GameCode.TryMatch(TerrainSnapshotHook.EnqueueCode, code, out var holes) && holes["slots"] == 0x1a40, "the slots are at 0x1a40");
        var other = (byte[])code.Clone();
        other[Array.IndexOf(other, (byte)0x30)] = 0x40;
        Check(!GameCode.TryMatch(TerrainSnapshotHook.EnqueueCode, other, out _), "slots of another size are refused");

        var repo = new DirectoryInfo(AppContext.BaseDirectory);
        while (repo is not null && !File.Exists(Path.Combine(repo.FullName, "MoreFlameAltars.csproj"))) repo = repo.Parent;
        foreach (var side in new[] { "client.json", "server.json" })
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(repo!.FullName, "sigdb", side)));
            Check(doc.RootElement.GetProperty("symbols").TryGetProperty("more-flame-altars/VoxelWorldUpdate", out _), $"sigdb/{side} names the update");
        }
        return n;
    }
}
