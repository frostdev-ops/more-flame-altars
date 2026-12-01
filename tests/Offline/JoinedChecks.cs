// SPDX-License-Identifier: MIT
// Joined games (0.5.3, AlphaNovaLight's friend saw 16 altars where he saw 33): the merge watch every player's game
// installs at its start registers a base system while the merge is off, so the server's merge rebuilds the bases the
// client world built already; the fallback text when the watch came too late; the window's and the log's split of the
// settings (the server decides, your game's own); the server's merged altar zones appended to AltarsState, read by a copy
// of 0.5.2's decoder (Old052 below) and from a 0.5.2 server's bytes, both ways round.
using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.InteropServices;
using Kiln;
using MoreFlameAltars;

internal static class JoinedChecks
{
    public static int Run()
    {
        var n = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("joined: " + name);
            n++;
        }
        void Reject(Action decode, string name)
        {
            try { decode(); }
            catch (NetFormatException) { n++; return; }
            throw new Exception("joined: " + name);
        }
        byte[] Bytes(AltarsState m)
        {
            var w = new NetWriter();
            m.Encode(w);
            return w.WrittenSpan.ToArray();
        }
        AltarsState Read(byte[] bytes)
        {
            var r = new NetReader(bytes);
            return AltarsState.Decode(ref r);
        }

        // ---- the settings split
        int[] running = [16, 0, 0, 0, 1, 1, 150, 32];
        var server = MoreFlameAltarsMod.ServerDecides(running, 32, 33);
        string Value(IReadOnlyList<(string Name, string Value)> rows, string name) => rows.Single(r => r.Name == name).Value;
        Check(Value(server, "More than 16 altars") == "on" && Value(server, "One base past 16 altar zones") == "on",
            "the server's block: its two switches");
        Check(Value(server, "Flame Altars") == "at least 16, up to 128" && Value(server, "Water sources") == "the game's own, up to 50",
            "the server's block: its altar and water rules with their caps");
        Check(Value(server, "Build area").StartsWith("150%") && Value(server, "Placing reach (what the server places)") == "32 m",
            "the server's block: its build area and the reach it places within");
        Check(Value(server, "Bases merged on the server") == "yes: 33 altar zones are one base", "the server's merge");
        Check(Value(MoreFlameAltarsMod.ServerDecides(running, 32, 0), "Bases merged on the server") == "no" &&
              Value(MoreFlameAltarsMod.ServerDecides(running, 32, -1), "Bases merged on the server").Contains("older than 0.5.3"),
            "no merge, and a server that does not say");
        Check(Value(MoreFlameAltarsMod.ServerDecides([16, 0, 0, 0, 0, 1, 100, 8], -1, -1), "One base past 16 altar zones") == "off",
            "mergeBases counts only with beyondSixteen");
        Check(Value(MoreFlameAltarsMod.ServerDecides([1, 2, 0, 0, 0, 1, 100, 8], -1, -1), "Flame Altars") == "the game's + 2, up to 16",
            "the game's progression with extra altars");
        Check(Value(MoreFlameAltarsMod.ServerDecides([16, 0, 0, 0, 0, 1, 100, 8], -1, -1), "Placing reach (what the server places)") == "8 m",
            "a server before 0.5.2 places within the game's 8 m");
        var mine = MoreFlameAltarsMod.YourGame([16, 0, 0, 0, 0, 1, 100, 24], preview: true, outlines: false, ownReach: 24, mergedHere: 0);
        Check(Value(mine, "Placement preview") == "on" && Value(mine, "Preview outlines") == "off", "your game's preview switches");
        Check(Value(mine, "Your cursor's placing reach").StartsWith("24 m") && Value(mine, "Build area in your game's table").StartsWith("100%"),
            "your game's own boot-time reach and build-area table");
        Check(Value(mine, "Bases merged in your game") == "no", "your game's merge state");
        Check(server.All(r => !mine.Any(m => m.Name == r.Name)), "no setting is in both blocks");
        var line = MoreFlameAltarsMod.JoinLine(server, mine);
        Check(line.StartsWith("More Flame Altars: joined a server.") && line.Contains("The server decides: Flame Altars at least 16") &&
              line.Contains("Your game's own: Placement preview on") && line.Contains("only count in worlds you host") && !line.Contains('\n'),
            "the log line on joining: one line, both blocks with their values");
        Check(MoreFlameAltarsMod.ServerDecidesNote.Contains("only count in worlds you host"), "the window says whose settings count");

        // ---- the late-hook fallback
        var rejoin = MoreFlameAltarsMod.RejoinNote(serverMerges: true, mergeOn: true, knownSystems: 0, watchLate: true);
        Check(rejoin is not null && rejoin.StartsWith("Rejoin to see the server's merged bases"), "the watch came late and saw no base system: rejoin");
        Check(MoreFlameAltarsMod.RejoinNote(true, true, 1, true) is null, "a rebuild seen since: it merges, nothing to say");
        Check(MoreFlameAltarsMod.RejoinNote(true, true, 0, false) is null, "the watch was in from the start: the first rebuild merges");
        Check(MoreFlameAltarsMod.RejoinNote(false, false, 0, true) is null, "a server that does not merge");
        Check(MoreFlameAltarsMod.WatchLate(lateSession: 3, session: 3), "the watch came late in this world: its bases were built unseen");
        Check(!MoreFlameAltarsMod.WatchLate(3, 4) && !MoreFlameAltarsMod.WatchLate(0, 1) && !MoreFlameAltarsMod.WatchLate(0, 0),
            "a later world (the next server joined) is built with the watch in, and a watch in from the start is never late");
        Check(MoreFlameAltarsMod.MergeMismatch(33, 0, rejoin, canFollow: true) == rejoin, "server merged, this game not, too late: the rejoin note");
        Check(MoreFlameAltarsMod.MergeMismatch(33, 0, null, true) is { } soon && soon.Contains("next rebuild"), "server merged, this game not yet: it follows");
        Check(MoreFlameAltarsMod.MergeMismatch(33, 0, null, canFollow: false) is { } cannot && cannot.Contains("could not") &&
              !cannot.Contains("next rebuild") && MoreFlameAltarsMod.MergeMismatch(33, 0, rejoin, false) == cannot,
            "server merged, this game's merge hooks could not go in: it never follows, and rejoining would not help");
        Check(MoreFlameAltarsMod.MergeMismatch(0, 33, null, true) is { } stale && stale.Contains("no longer"), "this game still merged, the server not");
        Check(MoreFlameAltarsMod.MergeMismatch(33, 33, null, true) is null && MoreFlameAltarsMod.MergeMismatch(-1, 0, null, false) is null &&
              MoreFlameAltarsMod.MergeMismatch(0, 0, null, false) is null, "agreeing, or a server that does not say: nothing");

        // ---- the watch: every player's game, never a dedicated server
        Check(MoreFlameAltarsMod.WantsMergeWatch(ModSide.Client) && !MoreFlameAltarsMod.WantsMergeWatch(ModSide.Server),
            "every player's game watches its base rebuilds; a dedicated server merges by its own settings");
        var hook = typeof(MoreFlameAltarsMod).Assembly.GetType("MoreFlameAltars.BaseMergeHook")!;
        const BindingFlags statics = BindingFlags.Static | BindingFlags.NonPublic;
        var watched = (string[])hook.GetField("Watched", statics)!.GetValue(null)!;
        Check(watched.SequenceEqual(new[] { "BasesRebuild", "resize" }),
            "the watch is the rebuild and the zone list's resize only: no query, add or mid hook on a game that never merges");

        // ---- a disabled rebuild registers the base system, and switching the merge on rebuilds it
        var before = hook.GetMethod("BeforeRebuild", statics)!;
        var decide = hook.GetMethod("Decide", statics)!;
        var zonesKind = hook.GetField("BaseZones", statics)!.GetValue(null)!;
        var setEnabled = hook.GetMethod("SetEnabled", BindingFlags.Static | BindingFlags.Public)!;
        var known = hook.GetProperty("KnownSystems", BindingFlags.Static | BindingFlags.Public)!;
        var zoneLists = (ConcurrentDictionary<nuint, byte>)hook.GetField("_zoneLists", statics)!.GetValue(null)!;
        const int size = 0x2070, zoneList = 0x1330, version = 0x20;
        var pb = (nuint)Marshal.AllocHGlobal(size);
        try
        {
            Marshal.Copy(new byte[size], 0, (nint)pb, size);
            var vec = pb + zoneList;
            Marshal.WriteInt64((nint)vec, (long)(vec + 0x30));   // the game's own 16 inline boxes, 16 zones in them
            Marshal.WriteInt64((nint)(vec + 8), 16);
            Marshal.WriteInt64((nint)(vec + 0x10), 16);
            Marshal.WriteInt32((nint)(pb + version), 7);
            var image = new byte[size];
            Marshal.Copy((nint)pb, image, 0, size);
            setEnabled.Invoke(null, [false]);
            var count = (int)known.GetValue(null)!;
            // the world pointer is not read while the merge is off (a made-up one that would fault if it were)
            Check(!(bool)before.Invoke(null, [pb, (nuint)0x10])!, "the merge off: the game's rebuild runs alone");
            var after = new byte[size];
            Marshal.Copy((nint)pb, after, 0, size);
            Check(zoneLists.ContainsKey(vec) && (int)known.GetValue(null)! == count + 1 && after.SequenceEqual(image),
                "the merge off: the rebuild registers the base system and writes nothing into it");
            Check(!(bool)decide.Invoke(null, [vec, 20UL, zonesKind])! && Marshal.ReadInt64((nint)(vec + 0x10)) == 16,
                "the merge off: the zone list's resize is the game's own (its 16, no storage of the mod's)");
            setEnabled.Invoke(null, [true]);
            Check(Marshal.ReadInt32((nint)(pb + version)) == 6, "the server's merge arrives: the registered system is asked for a rebuild");
            setEnabled.Invoke(null, [false]);
            Check(Marshal.ReadInt32((nint)(pb + version)) == 5, "leaving the server: asked again, the game's 16 bases come back");
            Check(!(bool)decide.Invoke(null, [vec, 0UL, zonesKind])! && !zoneLists.ContainsKey(vec),
                "the base system's destructor (its zone list's resize to 0): forgotten, the game's own resize runs");
            setEnabled.Invoke(null, [true]);
            Check(Marshal.ReadInt32((nint)(pb + version)) == 5, "a forgotten system is never written again");
        }
        finally
        {
            setEnabled.Invoke(null, [false]);
            zoneLists.TryRemove(pb + zoneList, out _);
            Marshal.FreeHGlobal((nint)pb);
        }

        // ---- the resize is on a hot path (the game's resize for eight kinds of list, temporaries that every call of their
        // function resizes to 0 among them): with the merge off it allocates nothing and takes no lock, also with a base
        // system registered (a removal from the table locks a part of it, its lookup does not)
        var vecArg = Expression.Parameter(typeof(nuint));
        var capArg = Expression.Parameter(typeof(ulong));
        var resize = Expression.Lambda<Func<nuint, ulong, bool>>(
            Expression.Call(decide, vecArg, capArg, Expression.Constant(zonesKind, zonesKind.GetType())), vecArg, capArg).Compile();
        var system = (nuint)Marshal.AllocHGlobal(size);
        try
        {
            Marshal.Copy(new byte[size], 0, (nint)system, size);
            var vec = system + zoneList;
            Marshal.WriteInt64((nint)vec, (long)(vec + 0x30));
            Marshal.WriteInt64((nint)(vec + 8), 16);
            Marshal.WriteInt64((nint)(vec + 0x10), 16);
            setEnabled.Invoke(null, [false]);
            before.Invoke(null, [system, (nuint)0x10]);
            Check(zoneLists.ContainsKey(vec), "a base system is registered for the hot-path checks");
            // other lists' addresses: never read while the merge is off (none of them is the mod's)
            const ulong others = 0x7000_0000_0000;
            for (var i = 0; i < 64; i++) { resize((nuint)(others + (ulong)i * 32), 0); resize((nuint)(others + (ulong)i * 32), 20); }
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            var gameOwn = true;
            for (var i = 0; i < 100_000; i++) gameOwn &= !resize((nuint)(others + (ulong)(i % 4096) * 32), (ulong)(i & 1) * 20);
            Check(gameOwn && GC.GetAllocatedBytesForCurrentThread() == allocated,
                "the merge off: the resize allocates nothing per call and leaves every other list to the game");
            var tables = typeof(ConcurrentDictionary<nuint, byte>).GetField("_tables", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(zoneLists)!;
            var locks = (object[])tables.GetType().GetField("_locks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tables)!;
            var worker = new Thread(() =>
            {
                for (var i = 0; i < 4096; i++) { resize((nuint)(others + (ulong)i * 32), 0); resize((nuint)(others + (ulong)i * 32), 20); }
            });
            bool ran;
            foreach (var l in locks) Monitor.Enter(l);
            try
            {
                worker.Start();
                ran = worker.Join(5000);
            }
            finally
            {
                foreach (var l in locks) Monitor.Exit(l);
            }
            worker.Join();
            Check(ran, "the merge off: other lists' resizes (to 0 too) run while every lock of the registered systems' table is held");
            Check(!resize(vec, 0) && !zoneLists.ContainsKey(vec), "the base system's own resize to 0 still forgets it");
        }
        finally
        {
            setEnabled.Invoke(null, [false]);
            zoneLists.TryRemove(system + zoneList, out _);
            Marshal.FreeHGlobal((nint)system);
        }

        // ---- the server's merged altar zones on the wire
        AltarsState State(float reach, int merged) => new(false, true, false, true, "", 1, 20, 33, 128, 0, 1,
            [16, 0, 0, 0, 1, 1, 100, 32], [16, 0, 0, 0, 1, 1, 100, 32], [16, 16], [1, 1], [40, 80, 120, 160, 160], reach, merged);
        var now = State(32, 33);
        Check(Read(Bytes(now)).MergedZones == 33 && Read(Bytes(State(32, 0))).MergedZones == 0, "0.5.3 to 0.5.3: the merged zones round trip");
        var as052 = Bytes(State(32, -1));   // what a 0.5.2 server sends: the reach, nothing after it
        Check(Bytes(now).Length == as052.Length + 4 && Bytes(now).AsSpan(0, as052.Length).SequenceEqual(as052),
            "on the wire a 0.5.3 state is a 0.5.2 one's bytes and 4 more at the end");
        Check(Read(as052).MergedZones == -1 && Read(as052).Reach == 32, "a 0.5.2 server's state: the merge not said, the reach as before");
        var old = Old052.State(Bytes(now));
        Check(old.Reach == 32 && old.Running.SequenceEqual(new[] { 16, 0, 0, 0, 1, 1, 100, 32 }) && old.Area.Length == 5,
            "a 0.5.2 game reads a 0.5.3 state as its own and stops before the merged zones");
        Check(Bytes(State(-1, 33)).SequenceEqual(Bytes(State(-1, -1))),
            "without the reach nothing is appended (a 0.5.2 game would read the merged zones as placeReach)");
        Check(Read(Bytes(State(32, 100_000))).MergedZones == AltarsState.MaxMergedZones, "the merged zones are capped when sent");
        Reject(() => Read([.. as052, .. BitConverter.GetBytes(-2)]), "negative merged zones");
        Reject(() => Read([.. as052, .. BitConverter.GetBytes(AltarsState.MaxMergedZones + 1)]), "more merged zones than a world holds");
        return n;
    }

    /// <summary>0.5.2's decoder of AltarsState (be9c674), as shipped: it reads the reach when bytes follow the build area and
    /// never checks that it read every byte.</summary>
    private static class Old052
    {
        public static (int[] Running, int[] Area, float Reach) State(byte[] bytes)
        {
            var r = new NetReader(bytes);
            r.Bool(); r.Bool(); r.Bool(); r.Bool();
            r.String(1024);
            for (var i = 0; i < 6; i++) r.Int32();
            var running = new int[8];
            for (var i = 0; i < 7; i++) running[i] = r.Int32();
            for (var i = 0; i < 7; i++) r.Int32();
            r.Bytes(64);
            r.Bytes(64);
            var area = new int[r.Byte()];
            for (var i = 0; i < area.Length; i++) area[i] = r.Int32();
            var reach = -1f;
            running[7] = 8;
            if (!r.End)
            {
                running[7] = r.Int32();
                r.Int32();
                reach = r.Single();
            }
            return (running, area, reach);
        }
    }
}
