// SPDX-License-Identifier: MIT
// Lab only (steplab.py): how long the server's steps take while Flame Altars are placed and upgraded, what the game's
// terrain snapshot does in each step, and whether terrain changed meanwhile is still there afterwards and after a restart.
// Server build 27410843: the patterns are unique there; other builds end with "STEPLAB FAIL".
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Kiln;

namespace MoreFlameAltars.StepLab;

public sealed class StepLabMod : Mod
{
    // VoxelWorld::update (0x85c300), SyncBuildZones (0x978d00)
    private const string Update = "48 8B C4 55 53 56 57 41 55 48 8D A8 28 F3 FF FF 48 81 EC B0 0D 00 00 48 8B B9 68 01 00 00 33 D2 8B 99 70 01 00 00 0F 57";
    private const string Sync = "48 8B C4 55 56 41 54 48 8D 68 D8 48 81 EC 10 01 00 00 44 8B 61 30 4C 8D 49 38 48 89 58 20";
    private const int Slots = 0x1a40, SlotSize = 0x30, Changes = 0x100, ChangeSize = 0x68;
    private static readonly string StatePath = Path.GetFullPath(Path.Combine("kiln", "data", "mfa-steplab.json"));

    private readonly record struct Upd(long At, double Ms, nuint World, int Blocks, bool Snapshot);
    private static readonly ConcurrentQueue<Upd> Updates = new();
    private static readonly ConcurrentQueue<(long At, double Ms, int Pending, int Waiting)> Syncs = new();
    private static volatile int _pending, _waiting;
    private static long _firstPending, _lastPending, _firstTick;
    private readonly List<(long At, double Gap)> _steps = [];
    private long _last;
    private bool _started;

    private sealed record Pillar(int X, int Y, int Z, int Sx, int Sy, int Sz, bool Solid, string What);
    private sealed record State(List<Pillar> Pillars, List<double[]> Altars);

    private static double MsOf(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
    private static string F(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
    private void Say(string s) => Log.Info("STEPLAB " + s);

    public override void OnLoad()
    {
        nuint update = Symbols.Find(Update), sync = Symbols.Find(Sync);
        if (update == 0 || sync == 0) { Log.Error("STEPLAB FAIL the game's functions were not found"); return; }
        // after the mod's own hook on it: the boxes as the game gets them
        Hooks.Detour(update, OnUpdate, -100);
        // and before it: what lies between the two is the mod's hook (0.5.12: only this mod's own second one)
        Hooks.Detour(update, OnOutside, 100);
        Hooks.Detour(sync, OnSync, 100);
        Context.Tick.Pre += OnPre;
    }

    public override void OnUnload() => Say($"unload: {_pending} change(s) pending, {_waiting} without a slot");

    private static unsafe int BlocksOf(nuint slot)
    {
        var f = (float*)(slot + 0x10);
        long n = 1;
        for (var i = 0; i < 3; i++) n *= (long)(MathF.Ceiling(f[4 + i] * 0.25f) - MathF.Floor(f[i] * 0.25f));
        return (int)n;
    }

    private static unsafe nuint OnUpdate(HookCall call)
    {
        var w = call[0];
        var open = stackalloc bool[2];
        for (var i = 0; i < 2; i++)
        {
            var s = w + Slots + (nuint)(i * SlotSize);
            open[i] = *(ushort*)s != 0 && *(byte*)(s + 3) == 0;
        }
        var t0 = Stopwatch.GetTimestamp();
        var r = call.CallOriginal();
        var ms = _inside = MsOf(Stopwatch.GetTimestamp() - t0);
        int blocks = 0; var snap = false;
        for (var i = 0; i < 2; i++)
        {
            var s = w + Slots + (nuint)(i * SlotSize);
            if (!open[i] || *(byte*)(s + 3) != 1) continue;
            snap = true;
            blocks += BlocksOf(s);
        }
        Updates.Enqueue(new(t0, ms, w, blocks, snap));
        return r;
    }

    private static readonly ConcurrentQueue<double> Between = new();
    private static double _inside;

    private static nuint OnOutside(HookCall call)
    {
        var t0 = Stopwatch.GetTimestamp();
        var r = call.CallOriginal();
        Between.Enqueue(MsOf(Stopwatch.GetTimestamp() - t0) - _inside);
        return r;
    }

    private static unsafe nuint OnSync(HookCall call)
    {
        var bzs = *(nuint*)call[0];
        var t0 = Stopwatch.GetTimestamp();
        var r = call.CallOriginal();
        var now = Stopwatch.GetTimestamp();
        var n = (int)Math.Min(*(ulong*)(bzs + Changes + 8), 100_000);
        var at = *(nuint*)(bzs + Changes);
        var waiting = 0;
        for (var i = 0; i < n; i++) if (*(ushort*)(at + (nuint)(i * ChangeSize) + 0x66) == 0) waiting++;
        _pending = n; _waiting = waiting;
        if (n > 0) { if (_firstPending == 0) _firstPending = now; _lastPending = now; }
        Syncs.Enqueue((t0, MsOf(now - t0), n, waiting));
        return r;
    }

    private void OnPre(in TickInfo tick)
    {
        var now = Stopwatch.GetTimestamp();
        if (_firstTick == 0) _firstTick = now;
        if (_last != 0) _steps.Add((_last, MsOf(now - _last)));
        _last = now;
        if (_started) return;
        _started = true;
        var run = Guard();
    }

    private async Task Guard()
    {
        try { await (File.Exists(StatePath) ? Second() : First()); }
        catch (Exception e) { Log.Error("STEPLAB FAIL " + e); }
    }

    private async Task Ticks(int n) { for (var i = 0; i < n; i++) await Context.Scheduler.NextTick(); }

    private async Task Until(Func<bool> done, double seconds, string what)
    {
        var end = Stopwatch.GetTimestamp() + (long)(seconds * Stopwatch.Frequency);
        while (!done())
        {
            if (Stopwatch.GetTimestamp() > end) throw new TimeoutException(what);
            await Context.Scheduler.NextTick();
        }
    }

    private void Begin() { Between.Clear(); Updates.Clear(); Syncs.Clear(); _steps.Clear(); }

    /// <summary>One line for the window since Begin: the longest steps, what the snapshots took, how long until done.</summary>
    private void Report(string what, long from)
    {
        var updates = Updates.ToArray();
        var syncs = Syncs.ToArray();
        var done = syncs.LastOrDefault(s => s.Pending > 0).At;
        var slot = syncs.LastOrDefault(s => s.Waiting > 0).At;
        var snaps = updates.Where(u => u.Snapshot).ToArray();
        // the update after a snapshot in the same world: the game's mips of the blocks just written
        var after = 0.0;
        foreach (var world in updates.GroupBy(u => u.World))
        {
            var list = world.ToArray();
            for (var i = 1; i < list.Length; i++) if (list[i - 1].Snapshot) after = Math.Max(after, list[i].Ms);
        }
        var gaps = _steps.Select(s => s.Gap).OrderByDescending(g => g).ToArray();
        // the terrain updates' part of the longest steps: the rest is a save, a player leaving, the machine
        var part = string.Join(" ", _steps.OrderByDescending(s => s.Gap).Take(5).Select(s =>
            F(updates.Where(u => u.At >= s.At && MsOf(u.At - s.At) < s.Gap).Sum(u => u.Ms))));
        Say($"RESULT {what}: longest step {F(gaps.FirstOrDefault())} ms (next {string.Join(" ", gaps.Skip(1).Take(4).Select(F))}; terrain in them {part}), steps {gaps.Length}, " +
            $"over 50 ms {gaps.Count(g => g > 50)}, over 100 ms {gaps.Count(g => g > 100)}, median {F(gaps.Length == 0 ? 0 : gaps[gaps.Length / 2])}; " +
            $"snapshots {snaps.Length}, blocks {snaps.Sum(s => (long)s.Blocks)}, longest {F(snaps.Length == 0 ? 0 : snaps.Max(s => s.Ms))} ms, sum {F(snaps.Sum(s => s.Ms))} ms, " +
            $"longest update after one {F(after)} ms; done after {F(done == 0 ? 0 : MsOf(done - from))} ms, last slot after {F(slot == 0 ? 0 : MsOf(slot - from))} ms; " +
            $"longest zone sync {F(syncs.Length == 0 ? 0 : syncs.Max(s => s.Ms))} ms; the hook per update: {Micro(Between.ToArray())}");
    }

    private static string Micro(double[] ms)
    {
        if (ms.Length == 0) return "none";
        Array.Sort(ms);
        string U(double q) => (ms[(int)((ms.Length - 1) * q)] * 1000).ToString("0.0", CultureInfo.InvariantCulture);
        return $"median {U(0.5)} us, 99 % {U(0.99)} us, longest {U(1)} us of {ms.Length}";
    }

    private static async Task<WorldPosition?> Ground(double x, double z)
    {
        try
        {
            var box = Build.BoxBetween(new WorldPosition(x, 500, z), new WorldPosition(x, 1200, z));
            var cells = await Build.ReadAsync(box);
            for (var y = box.SizeY - 1; y >= 0; y--)
            {
                var c = cells[box.Index(0, y, 0)];
                if (c.Fill > 0 && c.Material is > 0 and < 128)
                    return new WorldPosition(x, Build.CornerOf(new CellPos(box.X, box.Y + y, box.Z)).Y + c.Fill / 255.0 * 0.5 + 0.05, z);
            }
        }
        catch (Exception e) when (e is InvalidOperationException or BuildException or TimeoutException) { }
        return null;
    }

    private static PlayerBase? Zone(EntityId altar) => Build.Bases.FirstOrDefault(b => b.Altar == altar);

    private async Task Place(List<EntityId> altars, int upTo, Queue<(double X, double Z)> spots)
    {
        while (altars.Count < upTo)
        {
            var batch = new List<Task<WorldPosition?>>();
            while (batch.Count < 6 && altars.Count + batch.Count < upTo + 1 && spots.TryDequeue(out var s)) batch.Add(Ground(s.X, s.Z));
            if (batch.Count == 0) throw new InvalidOperationException($"no more ground: {altars.Count} altars");
            await Until(() => batch.All(b => b.IsCompleted), 60, "ground");
            foreach (var g in batch)
            {
                if (g.Result is not { } at || altars.Count >= upTo) continue;
                var a = Build.PlaceProp("Home_Base_FlameAltar", at, null, 0, new BuildOptions { Flags = BuildFlags.AllowAltars | BuildFlags.InBases });
                if (a.IsNone) continue;
                altars.Add(a);
                await Ticks(3);
            }
        }
        await Until(() => altars.All(a => Zone(a) is not null), 60, "a zone for every altar");
        await Until(() => _pending == 0, 200, "the snapshots of the placed altars");
        await Ticks(60);
    }

    private static readonly float[] Half = [0, 20, 40, 60, 80, 80];

    private bool _byShape;

    /// <summary>The altar's build area at another level, as the game's own programs make it: from its Level, else from the
    /// trigger shape its zone is made of. Returns once the zone has the new size.</summary>
    private async Task<long> Raise(EntityId altar, int level)
    {
        var from = Stopwatch.GetTimestamp();
        bool Has() => Zone(altar) is { } z && Math.Abs(z.Half.X - Half[level]) < 0.1;
        if (!_byShape && World.ReadBytes(altar, "Level") is { Length: >= 16 } b)
        {
            var at = BitConverter.ToUInt16(b, 4);
            if (at < 8 || at + 4 > b.Length) at = 8;
            World.WriteRaw(altar, "Level", at, (uint)level);
            for (var i = 0; i < 20 && !Has(); i++) await Ticks(1);
            if (!Has()) World.WriteRaw(altar, "Level", at, BitConverter.ToUInt32(b, at));
        }
        if (!Has())
        {
            if (!_byShape) Say($"the Level of altar {altar} does not move its zone: by its trigger shape from here on");
            _byShape = true;
            from = Stopwatch.GetTimestamp();
            for (var i = 0; i < 3; i++) World.WriteRaw(altar, "TriggerShape", 4 + i * 4, Half[level]);
            await Until(Has, 10, $"the zone of altar {altar} at level {level}");
        }
        return from;
    }

    private async Task Upgrade(string who, EntityId altar)
    {
        for (var level = 2; level <= 4; level++)
        {
            await Ticks(40);
            Begin();
            var from = await Raise(altar, level);
            await Ticks(3);
            await Until(() => _pending == 0, 200, "the snapshot");
            await Ticks(40);
            Report($"{who} level {level - 1} to {level}", from);
        }
    }

    private static CellBox CellsOf(Pillar p) => new(p.X, p.Y, p.Z, p.Sx, p.Sy, p.Sz);

    /// <summary>A 2 x 4 x 2 m block built (or a hole dug) with the game's own save rule: only the base's area keeps it.</summary>
    private async Task Change(List<Pillar> made, WorldPosition at, bool solid, string what)
    {
        var shape = new BuildShape(ShapeKind.Box, new WorldPosition(at.X + 1, at.Y + 2, at.Z + 1), new Vector3(1, 2, 1));
        var o = new BuildOptions { Flags = BuildFlags.InBases | BuildFlags.GameSave };
        var r = solid ? await Build.Add(shape, 1, o) : await Build.Dig(shape, o);
        if (!r.Ok) { Say($"no change {what}: {r.Refusal}"); return; }
        var c = Build.BoxBetween(new WorldPosition(at.X + 0.6, at.Y + 0.6, at.Z + 0.6), new WorldPosition(at.X + 1.4, at.Y + 3.4, at.Z + 1.4));
        made.Add(new(c.X, c.Y, c.Z, c.SizeX, c.SizeY, c.SizeZ, solid, what));
    }

    private async Task<int> CheckPillars(List<Pillar> made, string when)
    {
        var lost = 0;
        foreach (var p in made)
        {
            var cells = await Build.ReadAsync(CellsOf(p));
            var solid = cells.Count(c => c.IsSolid);
            var ok = p.Solid ? solid == cells.Length : solid == 0;
            if (!ok) { lost++; Say($"LOST {when}: {p.What}: {solid} of {cells.Length} cells solid, should be {(p.Solid ? "all" : "none")}"); }
        }
        Say($"TERRAIN {when}: {made.Count - lost} of {made.Count} changes there");
        return lost;
    }

    /// <summary>Changes terrain all over the new area while its snapshot is on its way.</summary>
    private async Task ChangeMeanwhile(List<Pillar> made, EntityId altar, string who)
    {
        var c = Zone(altar)!.Center;
        var n = 0;
        foreach (var (dx, dz) in new[] { (-76, -76), (72, 72), (-76, 72), (72, -76), (0, 60), (60, 0), (-60, 10), (10, -60), (40, 40), (-40, -40) })
        {
            var was = _pending;
            await Change(made, new WorldPosition(c.X + dx, c.Y + 40, c.Z + dz), true, $"{who} built {n} ({dx}, {dz}), {was} pending");
            await Change(made, new WorldPosition(c.X + dx, c.Y - 60, c.Z + dz), false, $"{who} dug {n} ({dx}, {dz}), {was} pending");
            n++;
        }
    }

    private async Task First()
    {
        await Until(() => Players.All.Any(), 300, "a player");
        await Ticks(200);
        var home = Build.Bases.FirstOrDefault();
        Say($"start: {Build.Bases.Count} base(s) of the world's own, pending {_pending}");
        Begin();
        await Ticks(200);
        Report("nothing happens", Stopwatch.GetTimestamp());

        var spots = new Queue<(double, double)>();
        for (var row = 0; row < 8; row++)
        for (var col = 0; col < 8; col++)
            spots.Enqueue((2500 + col * 190, 900 + row * 190));
        if (home is not null) spots = new(spots.Where(s => Math.Abs(s.Item1 - home.Center.X) > 170 || Math.Abs(s.Item2 - home.Center.Z) > 170));
        var altars = new List<EntityId>();
        var own = Build.Bases.Count;
        await Place(altars, 5 - own, spots);
        Say($"{Build.Bases.Count} altars");
        await Upgrade("5 altars, altar 4", altars[^2]);
        await Upgrade("5 altars, altar 5", altars[^1]);

        await Place(altars, 33 - own, spots);
        Say($"{Build.Bases.Count} altars");
        await Upgrade("33 altars, altar 32", altars[^2]);
        await Upgrade("33 altars, altar 33", altars[^1]);

        // nine altars side by side, one merged base with the rest: the one in the middle grows over all of them
        var group = new List<EntityId>();
        await Place(group, 9, new(from i in Enumerable.Range(0, 30) select (2000.0 + i % 3 * 38, 1200.0 + i / 3 * 38)));
        await Upgrade($"{Build.Bases.Count} altars, one in a group", group[4]);

        // terrain changed while the pieces are on the way
        var made = new List<Pillar>();
        Begin();
        var from = await Raise(altars[^6], 4);
        await ChangeMeanwhile(made, altars[^6], "meanwhile");
        await Until(() => _pending == 0, 200, "the snapshot");
        await Ticks(20);
        Report("33 altars, altar 28 level 1 to 4 with changes meanwhile", from);
        await CheckPillars(made, "after the upgrade");

        // two upgrades and one more on top of each other, and a removal in the middle
        Begin();
        from = await Raise(altars[^7], 4);
        await Raise(altars[^8], 4);
        await Raise(altars[^7], 3);
        await Raise(altars[^9], 4);
        await Until(() => _pending == 0, 300, "the snapshots of four changes");
        await Ticks(20);
        Report("33 altars, four changes at once", from);

        // a grown world: every altar at level 4 (their terrain is all in the store the save writes), then the next altar
        foreach (var altar in altars.Take(22).ToArray()) if (Zone(altar)!.Half.X < 79) await Raise(altar, 4);
        await Until(() => _pending == 0, 300, "the snapshots of all altars");
        await Ticks(60);
        Begin();
        await Ticks(2100);
        Report($"nothing happens for 35 s, {Build.Bases.Count(b => b.Half.X > 79)} altars at level 4", Stopwatch.GetTimestamp());
        var next = new List<EntityId>();
        await Place(next, 1, spots);
        await Upgrade($"{Build.Bases.Count} altars, {Build.Bases.Count(b => b.Half.X > 79)} at level 4, the newest", next[0]);

        // the server stops with this one on its way (the driver stops it at the DONE line)
        await Raise(altars[^10], 4);
        await ChangeMeanwhile(made, altars[^10], "before the stop");
        await Raise(altars[^11], 4);
        await Change(made, Zone(altars[^11])!.Center with { X = Zone(altars[^11])!.Center.X + 74, Y = Zone(altars[^11])!.Center.Y + 74 }, true, "right before the stop");
        Directory.CreateDirectory(Path.GetDirectoryName(StatePath)!);
        File.WriteAllText(StatePath, JsonSerializer.Serialize(new State(made,
            [.. Build.Bases.Select(b => new double[] { b.Center.X, b.Center.Y, b.Center.Z, b.Half.X })])));
        Say($"DONE first, {_pending} pending");
    }

    private async Task Second()
    {
        // from the first step on: how long the start's own snapshots take, and how long the last altar waits for its slot
        var state = JsonSerializer.Deserialize<State>(File.ReadAllText(StatePath))!;
        await Until(() => Build.Bases.Count >= state.Altars.Count, 120, "the world's altars");
        Say($"loaded: {Build.Bases.Count} altars {F(MsOf(Stopwatch.GetTimestamp() - _firstTick))} ms after the first step");
        await Until(() => _pending == 0 && _firstPending != 0, 400, "the start's snapshots");
        await Ticks(40);
        Report("start with the saved world", _firstPending);
        var same = state.Altars.Count(a => Build.Bases.Any(b => Math.Abs(b.Center.X - a[0]) < 0.1 && Math.Abs(b.Center.Z - a[2]) < 0.1 && Math.Abs(b.Half.X - a[3]) < 0.1));
        Say($"ALTARS {same} of {state.Altars.Count} with the size they had");
        await CheckPillars(state.Pillars, "after the restart");
        Say("DONE second");
    }
}
