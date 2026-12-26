// SPDX-License-Identifier: MIT
// Offline checks for the altar-upgrade terrain snapshot pause (0.5.13):
// simulates the game's 2-slot VoxelWorld snapshot queue (EnqueueTerrainSnapshot / IsSnapshotDone) and
// VoxelWorld::update's unbudgeted 4 m-block loop + next-tick updateMips drain. Measures peak blocks/tick,
// peak level-5 mips/tick, and simulated step time for altar 5 and altar 33 across levels 1..4, 239 m reach,
// and 128-altar load bursts.
using System.Diagnostics;
using System.Text.Json;
using MoreFlameAltars;

internal static class SnapshotChecks
{
    private sealed class FakeVoxelWorld
    {
        private struct Slot
        {
            public ushort Handle;
            public byte Seq;
            public byte Done;
            public SnapshotBox Box;
            public int ReadyAtTick;
        }

        private readonly Slot[] _slots = new Slot[2];
        private readonly HashSet<(int X, int Y, int Z)> _dirtyMips = [];
        public readonly Dictionary<(int X, int Y, int Z), int> VisitCounts = [];
        public readonly List<SnapshotBox> EnqueuedBoxes = [];
        public int Tick { get; private set; }
        public long PeakBlocksInOneTick { get; private set; }
        public long PeakMipsInOneTick { get; private set; }
        public long TotalBlocksProcessed { get; private set; }
        public long TotalMipsProcessed { get; private set; }
        public int NextSlotDelayTicks { get; set; }
        public Func<SnapshotBox, int>? DelayForBox { get; set; }

        public ushort EnqueueRaw(SnapshotBox box)
        {
            EnqueuedBoxes.Add(box);
            for (var i = 0; i < 2; i++)
            {
                if (_slots[i].Handle != 0) continue;
                var seq = _slots[i].Seq == 0 ? (byte)1 : _slots[i].Seq;
                _slots[i].Seq = unchecked((byte)(seq + 1));
                var handle = (ushort)((seq << 8) | i);
                _slots[i].Handle = handle;
                _slots[i].Done = 0;
                _slots[i].Box = box;
                var delay = DelayForBox?.Invoke(box) ?? NextSlotDelayTicks;
                _slots[i].ReadyAtTick = Tick + delay;
                return handle;
            }
            return 0;
        }

        public bool IsDoneRaw(ushort handle)
        {
            if (handle == 0) return false;
            var slot = handle & 0xFF;
            if (slot >= 2) throw new InvalidOperationException($"Out-of-bounds snapshot slot {slot} in handle 0x{handle:x4}");
            if (_slots[slot].Handle != handle || _slots[slot].Done == 0) return false;
            _slots[slot].Handle = 0;
            return true;
        }

        /// <summary>Runs one VoxelWorld::update tick: unbudgeted updateMips first (10f5e43), then at most one ready
        /// snapshot slot (10f5fb9..10f61bf).</summary>
        public (long Blocks, long Mips) StepUpdate(bool recordVisits = true)
        {
            Tick++;
            long mips = _dirtyMips.Count;
            if (mips > 0)
            {
                TotalMipsProcessed += mips;
                if (mips > PeakMipsInOneTick) PeakMipsInOneTick = mips;
                _dirtyMips.Clear();
            }

            long blocks = 0;
            for (var i = 0; i < 2; i++)
            {
                if (_slots[i].Handle == 0 || _slots[i].Done != 0 || Tick < _slots[i].ReadyAtTick) continue;
                if (_slots[i].Box.TryBlockBounds(out var x0, out var y0, out var z0, out var x1, out var y1, out var z1))
                {
                    for (var x = x0; x < x1; x++)
                    for (var y = y0; y < y1; y++)
                    for (var z = z0; z < z1; z++)
                    {
                        blocks++;
                        if (recordVisits)
                        {
                            var key = (x, y, z);
                            VisitCounts[key] = VisitCounts.TryGetValue(key, out var c) ? c + 1 : 1;
                        }
                        _dirtyMips.Add((x >> 1, y >> 1, z >> 1));
                    }
                }
                _slots[i].Done = 1;
                break; // VoxelWorld::update processes at most 1 snapshot slot per tick (10f5ff5 -> 10f61bf -> 10f61c3)
            }

            TotalBlocksProcessed += blocks;
            if (blocks > PeakBlocksInOneTick) PeakBlocksInOneTick = blocks;
            return (blocks, mips);
        }

        public void ResetPeaks()
        {
            PeakBlocksInOneTick = 0;
            PeakMipsInOneTick = 0;
            VisitCounts.Clear();
            EnqueuedBoxes.Clear();
        }
    }

    private static SnapshotBox AltarBox(float cx, float cy, float cz, float side)
    {
        var half = side * 0.5f;
        return new SnapshotBox(cx - half, cy - half, cz - half, cx + half, cy + half, cz + half);
    }

    private static (int Ticks, long PeakBlocks, long PeakMips, long TotalBlocks, double SimPeakMs) RunUpgrade(
        FakeVoxelWorld vw, TerrainSnapshotHook.Controller ctrl, nuint worldPtr, SnapshotBox box, bool recordVisits = true)
    {
        vw.ResetPeaks();
        var handle = ctrl.Enqueue(worldPtr, box);
        if (handle == 0) throw new Exception("enqueue returned 0 on empty world");
        var ticks = 0;
        var simPeakMs = 0.0;
        while (true)
        {
            var sw = Stopwatch.StartNew();
            var (blocks, mips) = vw.StepUpdate(recordVisits);
            // Synthetic per-block work proxy (hash + uniformity check) to measure relative tick pause scaling.
            long acc = 0;
            for (var i = 0L; i < blocks; i++) acc = unchecked(acc * 0x45d9f3b + i);
            for (var i = 0L; i < mips; i++) acc = unchecked(acc * 0x45d9f3b + (i << 3));
            if (acc == long.MinValue) Console.Write("");
            sw.Stop();
            if (sw.Elapsed.TotalMilliseconds > simPeakMs) simPeakMs = sw.Elapsed.TotalMilliseconds;
            ticks++;
            if (ctrl.IsDone(worldPtr, handle)) break;
            if (ticks > 10_000) throw new Exception("snapshot did not complete within 10,000 ticks");
        }
        // Drain the final tick's level-5 mips too so PeakMips includes the tail.
        vw.StepUpdate(recordVisits: false);
        return (ticks, vw.PeakBlocksInOneTick, vw.PeakMipsInOneTick,
            recordVisits ? vw.VisitCounts.Count : box.BlockCount(), simPeakMs);
    }

    public static int Run()
    {
        var n = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("snapshot: " + name);
            n++;
        }

        const nuint world = 0x1000_2000;
        var levels = new (int Level, float VanillaSide, float MaxReachSide)[]
        {
            (1, 40f, 80f),
            (2, 80f, 160f),
            (3, 120f, 239f),
            (4, 160f, 239f),
        };

        // ---- Measure both altar 5 and altar 33 across levels 1..4 (vanilla 100% and buildArea 200% / 239 m)
        foreach (var altarNumber in new[] { 5, 33 })
        {
            var vwBase = new FakeVoxelWorld();
            var vw = new FakeVoxelWorld();
            var ctrl = new TerrainSnapshotHook.Controller((_, b) => vw.EnqueueRaw(b), (_, h) => vw.IsDoneRaw(h));
            var cx = altarNumber * 500f + 1.5f; // non-grid-aligned center as placed by a player
            var cy = 120.25f;
            var cz = -altarNumber * 300f - 0.75f;

            foreach (var (level, side, _) in levels)
            {
                var box = AltarBox(cx, cy, cz, side);
                var expectedBlocks = box.BlockCount();
                // Unhooked baseline (single tick)
                vwBase.ResetPeaks();
                var baseCtrl = new TerrainSnapshotHook.Controller((_, b) => vwBase.EnqueueRaw(b), (_, h) => vwBase.IsDoneRaw(h), maxSide: 1024);
                var baseRes = RunUpgrade(vwBase, baseCtrl, world, box, recordVisits: false);

                var res = RunUpgrade(vw, ctrl, world, box, recordVisits: true);
                Console.WriteLine($"[snapshot] altar {altarNumber,2} L{level} ({side,3:0} m): unhooked peak={baseRes.PeakBlocks,6} blocks / {baseRes.PeakMips,5} mips in 1 tick (sim {baseRes.SimPeakMs:0.00} ms) -> repaired peak={res.PeakBlocks,3} blocks / {res.PeakMips,3} mips across {res.Ticks,3} ticks (sim {res.SimPeakMs:0.00} ms)");
                Check(res.PeakBlocks <= TerrainSnapshotHook.MaxBlocksPerStep,
                    $"altar {altarNumber} L{level} ({side} m): peak {res.PeakBlocks} blocks/tick must be <= {TerrainSnapshotHook.MaxBlocksPerStep} (total {expectedBlocks} blocks, {res.Ticks} ticks, peak mips {res.PeakMips}, sim {res.SimPeakMs:0.00} ms)");
                Check(res.PeakMips <= 125,
                    $"altar {altarNumber} L{level} ({side} m): peak {res.PeakMips} level-5 mips/tick must be <= 125");
                Check(vw.VisitCounts.Count == expectedBlocks && vw.VisitCounts.Values.All(c => c == 1),
                    $"altar {altarNumber} L{level} ({side} m): every 4 m block covered exactly once ({vw.VisitCounts.Count}/{expectedBlocks})");
                Check(vw.EnqueuedBoxes.All(s => s.MinX >= box.MinX && s.MinY >= box.MinY && s.MinZ >= box.MinZ &&
                                                s.MaxX <= box.MaxX && s.MaxY <= box.MaxY && s.MaxZ <= box.MaxZ),
                    $"altar {altarNumber} L{level} ({side} m): every sub-box stays inside the original altar box");
            }
        }

        // ---- Largest reach (239 m at buildArea 200%): 216,000 blocks must also stay <= 512 blocks/tick
        {
            var vw = new FakeVoxelWorld();
            var ctrl = new TerrainSnapshotHook.Controller((_, b) => vw.EnqueueRaw(b), (_, h) => vw.IsDoneRaw(h));
            var box = AltarBox(3200f, 800f, 1600f, 239f);
            var res = RunUpgrade(vw, ctrl, world, box, recordVisits: true);
            Console.WriteLine($"[snapshot] max reach (239 m): unhooked peak={box.BlockCount(),6} blocks / 27000 mips in 1 tick -> repaired peak={res.PeakBlocks,3} blocks / {res.PeakMips,3} mips across {res.Ticks,3} ticks (sim peak {res.SimPeakMs:0.00} ms)");
            Check(res.PeakBlocks <= TerrainSnapshotHook.MaxBlocksPerStep,
                $"239 m altar: peak {res.PeakBlocks} blocks/tick must be <= {TerrainSnapshotHook.MaxBlocksPerStep} (total {box.BlockCount()}, {res.Ticks} ticks, peak mips {res.PeakMips})");
            Check(res.PeakMips <= 64,
                $"aligned 239 m altar: peak {res.PeakMips} level-5 mips/tick must be <= 64 (even 8 m cuts)");
            Check(vw.VisitCounts.Count == box.BlockCount() && vw.VisitCounts.Values.All(c => c == 1),
                $"239 m altar: all {box.BlockCount()} blocks covered exactly once");
        }

        // ---- Aligned L2/L3/L4 boxes produce zero duplicate level-5 mip rebuilds across interior cuts
        foreach (var side in new[] { 80f, 120f, 160f })
        {
            var vw = new FakeVoxelWorld();
            var ctrl = new TerrainSnapshotHook.Controller((_, b) => vw.EnqueueRaw(b), (_, h) => vw.IsDoneRaw(h));
            var box = AltarBox(0f, 0f, 0f, side);
            box.TryBlockBounds(out var x0, out var y0, out var z0, out var x1, out var y1, out var z1);
            long expectedMips = (long)(((x1 - 1) >> 1) - (x0 >> 1) + 1)
                              * (((y1 - 1) >> 1) - (y0 >> 1) + 1)
                              * (((z1 - 1) >> 1) - (z0 >> 1) + 1);
            var res = RunUpgrade(vw, ctrl, world, box, recordVisits: false);
            Check(res.PeakBlocks <= TerrainSnapshotHook.MaxBlocksPerStep && res.PeakMips <= 64 &&
                  vw.TotalMipsProcessed == expectedMips,
                $"aligned {side} m box: zero duplicate level-5 mips ({vw.TotalMipsProcessed} == {expectedMips}, peak {res.PeakMips}/tick)");
        }

        // ---- 128-altar load burst (SyncBuildZones polling BuildZoneSystem.changes with 2 slots)
        {
            var vw = new FakeVoxelWorld();
            var ctrl = new TerrainSnapshotHook.Controller((_, b) => vw.EnqueueRaw(b), (_, h) => vw.IsDoneRaw(h));
            var pending = new List<(SnapshotBox Box, ushort Handle)>();
            for (var i = 0; i < 128; i++)
            {
                var side = (i % 4) switch { 0 => 40f, 1 => 80f, 2 => 120f, _ => 160f };
                pending.Add((AltarBox(i * 400f, 100f, 0f, side), 0));
            }
            var expectedTotal = pending.Sum(p => p.Box.BlockCount());
            var ticks = 0;
            while (pending.Count > 0)
            {
                vw.StepUpdate(recordVisits: false);
                for (var i = 0; i < pending.Count;)
                {
                    var item = pending[i];
                    if (item.Handle == 0)
                    {
                        var h = ctrl.Enqueue(world, item.Box);
                        if (h != 0) pending[i] = (item.Box, h);
                        i++;
                    }
                    else if (ctrl.IsDone(world, item.Handle))
                    {
                        pending.RemoveAt(i);
                    }
                    else
                    {
                        i++;
                    }
                }
                if (++ticks > 50_000) throw new Exception($"128-altar burst did not finish ({pending.Count} left)");
            }
            vw.StepUpdate(recordVisits: false);
            Check(vw.TotalBlocksProcessed == expectedTotal, $"128-altar burst processed every block ({vw.TotalBlocksProcessed}/{expectedTotal})");
            Console.WriteLine($"[snapshot] 128-altar burst: {vw.TotalBlocksProcessed} total blocks, peak={vw.PeakBlocksInOneTick} blocks / {vw.PeakMipsInOneTick} mips in 1 tick across {ticks} ticks");
            Check(vw.PeakBlocksInOneTick <= TerrainSnapshotHook.MaxBlocksPerStep,
                $"128-altar burst peak {vw.PeakBlocksInOneTick} blocks/tick <= {TerrainSnapshotHook.MaxBlocksPerStep}");
            Check(ctrl.ActiveJobs == 0, "128-altar burst leaves no leaked jobs");
        }

        // ---- 16-byte stack alignment for movaps xmm0, [r9] inside EnqueueTerrainSnapshot
        unsafe
        {
            for (nuint offset = 0; offset < 16; offset++)
            {
                var raw = (nuint)0x10000 + offset;
                var aligned = TerrainSnapshotHook.Align16((void*)raw);
                Check((aligned & 15) == 0 && aligned >= raw && aligned + 32 <= raw + 47,
                    $"Align16 for mod-16 offset {offset} stays 16-byte aligned within 47-byte buffer");
            }
        }

        // ---- Far-away altar with unloaded tiles in slot 0 must NOT block nearby altar #33 upgrading in slot 1
        {
            var vw = new FakeVoxelWorld();
            vw.DelayForBox = b => b.MinX < -5000f ? 500 : 0; // far altar waits 500 ticks for streaming tiles
            var ctrl = new TerrainSnapshotHook.Controller((_, b) => vw.EnqueueRaw(b), (_, h) => vw.IsDoneRaw(h));
            var farHandle = ctrl.Enqueue(world, AltarBox(-10_000f, 0f, 0f, 160f));
            var nearHandle = ctrl.Enqueue(world, AltarBox(500f, 0f, 0f, 80f));
            Check(farHandle != 0 && nearHandle != 0 && farHandle != nearHandle,
                "far-away altar in slot 0 and nearby altar #33 in slot 1 get distinct handles");
            var nearFinishedAt = -1;
            for (var t = 1; t <= 100; t++)
            {
                vw.StepUpdate(recordVisits: false);
                if (ctrl.IsDone(world, farHandle)) throw new Exception("far altar should still wait on unloaded tiles");
                if (nearFinishedAt < 0 && ctrl.IsDone(world, nearHandle)) nearFinishedAt = t;
            }
            Check(nearFinishedAt is > 0 and <= 30, $"nearby altar #33 finished in {nearFinishedAt} ticks while far altar waited");
            ctrl.ForgetWorld(world);
            Check(ctrl.ActiveJobs == 0, "VoxelWorldDestroy forgets pending jobs for that world");
        }

        // ---- Rapid double-upgrade (L2 + L3 overlapping) and small-box / invalid-box pass-through
        {
            var vw = new FakeVoxelWorld();
            var ctrl = new TerrainSnapshotHook.Controller((_, b) => vw.EnqueueRaw(b), (_, h) => vw.IsDoneRaw(h));
            var small = AltarBox(0f, 0f, 0f, 32f); // 8x8x8 = 512 blocks
            var hSmall = ctrl.Enqueue(world, small);
            Check(hSmall != 0 && ctrl.ActiveJobs == 0, "a 512-block box passes straight through with zero tracked job");
            vw.StepUpdate(recordVisits: false);
            Check(ctrl.IsDone(world, hSmall), "pass-through box finishes normally");

            var bad = new SnapshotBox(float.NaN, 0, 0, 10, 10, 10);
            var hBad = ctrl.Enqueue(world, bad);
            Check(hBad != 0 && ctrl.ActiveJobs == 0, "a NaN box passes straight through without throwing");
            vw.StepUpdate(recordVisits: false);
            Check(ctrl.IsDone(world, hBad), "NaN pass-through completes cleanly");

            // Rapid L2 -> L3 while L2 is still running
            var h2 = ctrl.Enqueue(world, AltarBox(0f, 0f, 0f, 80f));
            vw.StepUpdate(recordVisits: false);
            var h3 = ctrl.Enqueue(world, AltarBox(0f, 0f, 0f, 120f));
            Check(h2 != 0 && h3 != 0 && h2 != h3, "rapid L2 + L3 upgrades overlap cleanly on the two slots");
            bool d2 = false, d3 = false;
            for (var t = 0; t < 200 && !(d2 && d3); t++)
            {
                vw.StepUpdate(recordVisits: false);
                if (!d2) d2 = ctrl.IsDone(world, h2);
                if (!d3) d3 = ctrl.IsDone(world, h3);
            }
            Check(d2 && d3 && ctrl.ActiveJobs == 0, "both overlapping upgrades complete and clean up");
        }

        // ---- Slot migration collision safety (260+ seq wraps while a job migrated from slot 1 to slot 0)
        {
            var vw = new FakeVoxelWorld();
            var ctrl = new TerrainSnapshotHook.Controller((_, b) => vw.EnqueueRaw(b), (_, h) => vw.IsDoneRaw(h));
            var hSlot0 = ctrl.Enqueue(world, AltarBox(0f, 0f, 0f, 32f)); // occupies slot 0 (1 tick)
            var hMigrating = ctrl.Enqueue(world, AltarBox(500f, 0f, 0f, 239f)); // starts on slot 1 (512 sub-boxes!)
            Check((hSlot0 & 0xFF) == 0 && (hMigrating & 0xFF) == 1, "first job on slot 0, second starts on slot 1");
            vw.StepUpdate(recordVisits: false); // finishes slot 0
            Check(ctrl.IsDone(world, hSlot0), "slot 0 freed");
            vw.StepUpdate(recordVisits: false); // finishes first sub-box of hMigrating on slot 1
            Check(!ctrl.IsDone(world, hMigrating), "hMigrating advances and migrates into free slot 0");
            // While hMigrating has OrigSlot=1 != CurrentSlot=0, new enqueues (large or small) must back off (0) so handles can never collide!
            Check(ctrl.Enqueue(world, AltarBox(1000f, 0f, 0f, 80f)) == 0 &&
                  ctrl.Enqueue(world, AltarBox(1000f, 0f, 0f, 32f)) == 0,
                "while a job migrated off its original slot, new enqueues back off (0) so handles can never collide");
            var ticks = 0;
            while (!ctrl.IsDone(world, hMigrating))
            {
                vw.StepUpdate(recordVisits: false);
                if (++ticks > 1000) throw new Exception("migrated 239 m job did not finish");
            }
            Check(ctrl.ActiveJobs == 0, "migrated 239 m job completes after 255+ seq wraps with zero collisions");
            var after = ctrl.Enqueue(world, AltarBox(1000f, 0f, 0f, 80f));
            Check(after != 0, "new jobs accept immediately again once migrated job finishes");
        }

        // ---- Verify shipped sigdb files declare the three snapshot symbols on both client and server
        var repo = new DirectoryInfo(AppContext.BaseDirectory);
        while (repo is not null && !File.Exists(Path.Combine(repo.FullName, "MoreFlameAltars.csproj"))) repo = repo.Parent;
        Check(repo is not null, "repo root found for sigdb check");
        foreach (var side in new[] { "client.json", "server.json" })
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(repo!.FullName, "sigdb", side)));
            var syms = doc.RootElement.GetProperty("symbols");
            Check(syms.TryGetProperty("more-flame-altars/TerrainSnapshotEnqueue", out _) &&
                  syms.TryGetProperty("more-flame-altars/TerrainSnapshotDone", out _) &&
                  syms.TryGetProperty("more-flame-altars/VoxelWorldDestroy", out _),
                $"sigdb/{side} defines TerrainSnapshotEnqueue, TerrainSnapshotDone and VoxelWorldDestroy");
        }

        return n;
    }
}
