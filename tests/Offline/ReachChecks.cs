// SPDX-License-Identifier: MIT
// placeReach (0.5.2): the Flame Altar's reach as a setting. The boot patch of the altar's item data, the preview's maths at
// several reaches, the words, and the wire: every message that carries the reach, read by this version and by copies of
// the decoders 0.5.0 to 0.5.2-as-reviewed ship (Old below), both ways round.
using System.Numerics;
using Kiln;
using MoreFlameAltars;
using ModSettings = MoreFlameAltars.Settings;

internal static class ReachChecks
{
    public static int Run()
    {
        var n = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("reach: " + name);
            n++;
        }
        void Reject(Action decode, string name)
        {
            try { decode(); }
            catch (NetFormatException) { n++; return; }
            throw new Exception("reach: " + name);
        }
        byte[] Bytes<T>(T m) where T : INetMessage<T>
        {
            var w = new NetWriter();
            m.Encode(w);
            return w.WrittenSpan.ToArray();
        }
        T Round<T>(T m) where T : INetMessage<T>
        {
            var bytes = Bytes(m);
            var r = new NetReader(bytes);
            return T.Decode(ref r);
        }
        T Read<T>(byte[] bytes) where T : INetMessage<T>
        {
            var r = new NetReader(bytes);
            return T.Decode(ref r);
        }

        // ---- the setting
        var reachProp = typeof(ModSettings).GetProperty(nameof(ModSettings.PlaceReach))!;
        var range = (RangeAttribute)Attribute.GetCustomAttribute(reachProp, typeof(RangeAttribute))!;
        Check(new ModSettings().PlaceReach == 32, "placeReach is 32 m by default");
        Check(Convert.ToInt32(range.Min) == 8 && Convert.ToInt32(range.Max) == 64, "placeReach's range is 8 to 64 m");
        Check(Attribute.IsDefined(reachProp, typeof(RequiresRestartAttribute)), "placeReach applies at the next start (boot data)");
        var comment = ((CommentAttribute)Attribute.GetCustomAttribute(reachProp, typeof(CommentAttribute))!).Text;
        Check(comment.Contains("next start") && comment.Contains("31 m") && comment.Contains("8 is the game's own") &&
              comment.Contains("server's value decides"), "the setting's text says when it applies, the crosshair's 31 m and who decides");
        // the reach patch is boot content: Kiln's join check compares its fingerprint (another value: a warning, or a
        // refusal under modSync refuse), so the text says so (review of 0.5.2's reach)
        Check(comment.Contains("Kiln compares them when a player joins") && comment.Contains("refusal"),
            "the setting's text says Kiln compares it at the join (a warning, or a refusal)");
        var at = SettingIndex.PlaceReach;
        int[] With(int reach) => [16, 0, 0, 0, 0, 1, 100, reach];
        Check(SettingIndex.Validate(With(8), out _) && SettingIndex.Validate(With(64), out _) && SettingIndex.Validate(With(32), out _),
            "8, 32 and 64 m are valid");
        Check(!SettingIndex.Validate(With(7), out var low) && low.Contains("placeReach") && !SettingIndex.Validate(With(65), out _),
            "7 and 65 m are refused, by name");
        Check(SettingIndex.Of(new ModSettings())[at] == 32 && SettingIndex.From(With(40)).PlaceReach == 40, "placeReach in the settings' order");

        // ---- the boot patch: the altar's item data, maxDistance and maxHorizontalDistance, never below the game's
        Check(MoreFlameAltarsMod.ReachPatch(new ModSettings { PlaceReach = 8 }) is null, "8 m, the game's own: no patch");
        var patch = MoreFlameAltarsMod.ReachPatch(new ModSettings())!;
        Check(patch.Resource == Guid.Parse("85ad0843-7f32-4026-95d2-96c8e54e2899") && patch.Type == "keen::ItemInfo" && patch.Part == 0,
            "the patch names Prop_Building_T0_FlameAltar_Small_Build_Base's item data");
        Check(patch.Set.Count == 2 && patch.Set.Keys.Order().SequenceEqual(["equipment.maxDistance", "equipment.maxHorizontalDistance"]),
            "it sets maxDistance and maxHorizontalDistance and nothing else (restrictDistance stays on)");
        Check(patch.Set.Values.All(v => v.Min == 32 && v.RaiseOnly && v.Value is null && v.Mul is null && v.Add is null && v.Max is null),
            "at least 32 m, never below the game's own value");
        Check(MoreFlameAltarsMod.ReachPatch(new ModSettings { PlaceReach = 500 })!.Set.Values.All(v => v.Min == 64) &&
              MoreFlameAltarsMod.ReachPatch(new ModSettings { PlaceReach = 1 }) is null, "a file value past the range is held within it");
        Check(MoreFlameAltarsMod.Patch(new ModSettings { Altars = 1 }) is null && MoreFlameAltarsMod.ReachPatch(new ModSettings { Altars = 1 }) is not null,
            "the reach is a boot document of its own, apart from the balancing table's");
        double Apply(ResourceValue rule, double game) => Math.Max(game, Math.Max(game, rule.Min ?? game));
        foreach (var reach in new[] { 9, 16, 31, 32, 48, 64 })
            Check(MoreFlameAltarsMod.ReachPatch(new ModSettings { PlaceReach = reach })!.Set.Values.All(v => Apply(v, 8) == reach && Apply(v, 70) == 70),
                $"{reach} m: the game's 8 m becomes {reach} m; a game value above it would stay");
        Check(MoreFlameAltarsMod.Describe(new ModSettings { Altars = 1, PlaceReach = 40 }) == "Flame Altars placed up to 40 m from the character (the game's: 8 m)" &&
              !MoreFlameAltarsMod.Describe(new ModSettings { Altars = 1, PlaceReach = 8 }).Contains("placed"), "the reach in the settings' words");
        Check(MoreFlameAltarsMod.LaterWords(new ModSettings { PlaceReach = 40 }, new ModSettings()) == "The placing reach" &&
              MoreFlameAltarsMod.LaterWords(new ModSettings { WaterSources = 5, BuildArea = 150, PlaceReach = 40 }, new ModSettings()) ==
              "Water sources, the build area and the placing reach" && MoreFlameAltarsMod.LaterWords(new ModSettings(), new ModSettings()) == "",
            "a saved reach is named among what waits for the next start");

        // ---- the preview's maths at several reaches: placeable to the reach less 0.5 m (the box's 0.35 m and some sway)
        foreach (var reach in new[] { 8.0, 16, 31, 32, 48, 64 })
        {
            var edge = reach - PreviewGeometry.ReachMargin;
            Check(PreviewGeometry.Judge(true, edge - 0.1, 2, 16, reach) == ProbeVerdict.Valid &&
                  PreviewGeometry.Judge(true, edge + 0.1, 2, 16, reach) == ProbeVerdict.TooFar, $"{reach} m: placeable to {edge} m, not past it");
            Check(PreviewGeometry.Reread(ProbeVerdict.Valid, edge - 0.1, reach) == ProbeVerdict.Valid &&
                  PreviewGeometry.Reread(ProbeVerdict.Valid, edge + 0.1, reach) == ProbeVerdict.TooFar, $"{reach} m: this game reads the server's verdict alike");
            Check(PreviewGeometry.Placeable(reach) <= reach - Math.Sqrt(0.25 * 0.25 * 2) - 0.1, $"{reach} m: the box's centre is surely within the reach");
            Check(PreviewGeometry.Judge(false, 1, 2, 16, reach) == ProbeVerdict.NoGround && PreviewGeometry.Judge(true, 1, 16, 16, reach) == ProbeVerdict.Limit,
                $"{reach} m: no ground and the limit come first");
        }
        Check(PreviewGeometry.Judge(true, 7.4, 2, 16) == ProbeVerdict.Valid && PreviewGeometry.Judge(true, 7.6, 2, 16) == ProbeVerdict.TooFar,
            "no reach given: the game's own 8 m (7.5 m placeable), as 0.5.2 as reviewed");
        Check(PreviewGeometry.Judge(true, 31, 2, 16, 32) == ProbeVerdict.Valid && PreviewGeometry.Judge(true, 31, 2, 16, 8) == ProbeVerdict.TooFar,
            "31 m: placeable with 32, too far with the game's 8");
        Check(PreviewGeometry.Placeable(32) >= 15 + PreviewGeometry.MoveRadius && PreviewGeometry.Placeable(32) < 16 + PreviewGeometry.MoveRadius,
            "the default 32 m: a pin moved its full 16 m places from a spot up to 15 m away (not 16)");
        Check(PreviewGeometry.Placeable(32) > PreviewGeometry.ReachMetres, "the default 32 m covers the game's whole crosshair (31 m)");
        Check(PreviewGeometry.ReachMetres + PreviewGeometry.MoveRadius == 47 && PreviewGeometry.Placeable(48) > 47,
            "a pin is at most the crosshair's 31 m and its 16 m move from the character: a reach of 48 already covers it (the texts' 'about 48 m')");
        Check(PreviewGeometry.ProbeRadius >= MoreFlameAltarsMod.MaxReach, "the server rays the ground as far as the longest reach");
        Check(PreviewGeometry.SessionReach(-1) == 8 && PreviewGeometry.SessionReach(0) == 8 && PreviewGeometry.SessionReach(float.NaN) == 8 &&
              PreviewGeometry.SessionReach(32) == 32 && PreviewGeometry.SessionReach(5000) == PreviewGeometry.UnlimitedReach,
            "the session's reach: the server's word, else the game's own 8 m");
        Check(double.IsPositiveInfinity(PreviewGeometry.Placeable(PreviewGeometry.UnlimitedReach)) &&
              PreviewGeometry.Judge(true, 60, 2, 16, PreviewGeometry.UnlimitedReach) == ProbeVerdict.Valid,
            "the item's distance check off (another mod): no reach bound");
        // the server's word against the verdict of each older server: 0.5.0/0.5.1 judged by 31 m, 0.5.2 as reviewed by 7.5 m
        Check(PreviewGeometry.Reread(ProbeVerdict.Valid, 20, PreviewGeometry.SessionReach(-1)) == ProbeVerdict.TooFar,
            "a 0.5.0/0.5.1 server's 'valid' at 20 m (it says no reach): too far, the game's 8 m");
        Check(PreviewGeometry.Reread(ProbeVerdict.Valid, 7.2, PreviewGeometry.SessionReach(-1)) == ProbeVerdict.Valid &&
              PreviewGeometry.Reread(ProbeVerdict.TooFar, 7.6, PreviewGeometry.SessionReach(-1)) == ProbeVerdict.TooFar,
            "a 0.5.2-as-reviewed server's verdicts (7.5 m) stand");
        Check(PreviewGeometry.Reread(ProbeVerdict.Valid, 20, 32) == ProbeVerdict.Valid, "a 0.5.2 server with 32 m: 'valid' at 20 m stays valid");

        // ---- the words follow the reach
        Check(PreviewGeometry.ReachHint(20.34, 32) == " · 20.3 of 31.5 m from you" && PreviewGeometry.ReachHint(5.2, 8) == " · 5.2 of 7.5 m from you" &&
              PreviewGeometry.ReachHint(-1, 32) == "" && PreviewGeometry.ReachHint(40, PreviewGeometry.UnlimitedReach) == " · 40.0 m from you",
            "the hint: the distance of the number that turns it red");
        var far32 = PreviewGeometry.Words(ProbeVerdict.TooFar, 3, 16, 33.04, 32);
        Check(far32 == "Too far from you (33.0 m): pin a Flame Altar within 31.5 m of your character (this world's 32 m, less a margin)",
            $"too far with 32 m ({far32})");
        Check(PreviewGeometry.Words(ProbeVerdict.TooFar, 3, 16, 9.34, 8) ==
              "Too far from you (9.3 m): pin a Flame Altar within 7.5 m of your character (the game's 8 m, less a margin)",
            "too far with the game's 8 m: as 0.5.2 as reviewed");
        var red = PreviewGeometry.Words(ProbeVerdict.TooFar, 3, 16, 31.8, 32);
        Check(PreviewGeometry.Judge(true, 31.8, 2, 16, 32) == ProbeVerdict.TooFar && red.Contains("(31.8 m)") && !red.Contains("within 32 m"),
            "31.8 m with 32: too far, and the words name the 31.5 m it is past, not the 32 m it is within");
        Check(PreviewGeometry.Words(ProbeVerdict.TooFar, 3, 16, 70, PreviewGeometry.UnlimitedReach).Contains("within 64 m"),
            "no reach bound: too far only past the server's 64 m ground rays");
        var notPlaced = PreviewGeometry.NotPlacedWords(20.34, new AimState(AimRead.OnPin, 0.4), 32);
        Check(notPlaced.Contains("20.3 of 31.5 m from you at the last check") && !notPlaced.Contains("within your reach") &&
              notPlaced.Contains("enemies nearby"), "not placed: the distance at the last check (a walk since may have taken it farther)");
        Check(PreviewGeometry.NotPlacedWords(5.24, new AimState(AimRead.OnPin, 0.4)).Contains("5.2 of 7.5 m"), "not placed, no reach given: the game's 8 m");
        Check(MoreFlameAltarsMod.ReachWords(32) == "32 m" && MoreFlameAltarsMod.ReachWords(31.5) == "31.5 m" &&
              MoreFlameAltarsMod.ReachWords(PreviewGeometry.UnlimitedReach).StartsWith("any distance"), "a reach in words");
        Check(MoreFlameAltarsMod.ReachText(32).Contains("within 32 m") && MoreFlameAltarsMod.ReachText(32).Contains("the game's: 8 m") &&
              MoreFlameAltarsMod.ReachText(32).Contains("crosshair reaches 31 m"), "the window: 32 m, the game's 8, the crosshair's 31");
        Check(MoreFlameAltarsMod.ReachText(8).Contains("(the game's own)") && !MoreFlameAltarsMod.ReachText(8).Contains("crosshair"),
            "the window: 8 m is the game's own");
        Check(MoreFlameAltarsMod.ReachText(-1).Contains("8 m") && MoreFlameAltarsMod.ReachText(-1).Contains("older than 0.5.2"),
            "the window: a server before 0.5.2 runs the game's own 8 m");
        Check(MoreFlameAltarsMod.ReachMismatch(32, 32) is null && MoreFlameAltarsMod.ReachMismatch(8, -1) is null,
            "a joined game's own reach as the server's: nothing to say");
        Check(MoreFlameAltarsMod.ReachMismatch(32, -1) is { } old && old.Contains("32 m") && old.Contains("8 m") && old.Contains("older than 0.5.2"),
            "a 0.5.2 game on an older server: its own cursor reaches 32 m, the server places within 8");
        Check(MoreFlameAltarsMod.ReachMismatch(8, 32) is { } lower && lower.Contains("within 8 m") && lower.Contains("within 32 m") &&
              lower.Contains("server decides") && lower.Contains("placeReach"), "a game started with 8 m on a 32 m server: says how to match it");

        // ---- the window's state: a 0.5.2 server to a 0.5.2 game, to a 0.5.0/0.5.1/0.5.2-as-reviewed game, and back
        AltarsState State(int[] running, int[] saved, float reach) => new(false, true, false, true, "", 1, 20, 1, 16, 0, 1,
            running, saved, [16, 16], [1, 1], [40, 80, 120, 160, 160], reach);
        var mine = State(With(32), With(40), 32);
        var back = Round(mine);
        Check(back.Reach == 32 && back.ReachKnown && back.Running[at] == 32 && back.Saved[at] == 40 && back.Saved[6] == 100,
            "a 0.5.2 state: the reach it runs with, placeReach running and saved");
        var older = State([16, 0, 0, 0, 0, 1, 100], [16, 0, 0, 0, 0, 1, 100], -1);  // what 0.5.0/0.5.1 servers hold and send
        var olderBytes = Bytes(older);
        var mineBytes = Bytes(mine with { Saved = With(32) });
        Check(mineBytes.Length == olderBytes.Length + 12 && mineBytes.AsSpan(0, olderBytes.Length).SequenceEqual(olderBytes),
            "on the wire a 0.5.2 state is an older one's bytes and 12 more at the end");
        var oldRead = Old.State(Bytes(mine));
        Check(oldRead.Saved.SequenceEqual(With(40)[..7]) && oldRead.Running.SequenceEqual(With(32)[..7]) && oldRead.Area.Length == 5,
            "an older game reads a 0.5.2 state's seven settings and stops before the reach");
        var fromOld = Read<AltarsState>(olderBytes);
        Check(fromOld.Reach == -1 && !fromOld.ReachKnown && fromOld.Running[at] == 8 && fromOld.Saved[at] == 8,
            "a state from an older server: the game's 8 m, nothing to edit");
        Check(Bytes(mine with { Reach = float.NaN }).SequenceEqual(Bytes(mine with { Reach = -1 })), "a reach that is not a number is never sent");
        Reject(() => Read<AltarsState>([.. olderBytes, .. BitConverter.GetBytes(32), .. BitConverter.GetBytes(32), .. BitConverter.GetBytes(float.NaN)]),
            "a reach that is not a number");
        Reject(() => Read<AltarsState>([.. olderBytes, .. BitConverter.GetBytes(32), .. BitConverter.GetBytes(65), .. BitConverter.GetBytes(32f)]),
            "a saved placeReach past 64");
        Reject(() => Read<AltarsState>([.. olderBytes, .. BitConverter.GetBytes(32), .. BitConverter.GetBytes(32), .. BitConverter.GetBytes(0f)]),
            "a reach of 0 m");
        Reject(() => Read<AltarsState>([.. olderBytes, .. BitConverter.GetBytes(32)]), "a reach cut short");

        // ---- the window's request: a 0.5.2 window's eight settings, read by an older server and by a 0.5.2 one; an older
        // window's seven
        var save = new AltarsRequest(AltarsAction.SaveSettings, With(48), 0);
        var saveBytes = Bytes(save);
        var oldSave = new AltarsRequest(AltarsAction.SaveSettings, [16, 0, 0, 0, 0, 1, 100], 0);
        var oldSaveBytes = Bytes(oldSave);
        Check(saveBytes.Length == oldSaveBytes.Length + 4 && saveBytes.AsSpan(0, oldSaveBytes.Length).SequenceEqual(oldSaveBytes),
            "on the wire a 0.5.2 request is an older one's bytes and placeReach at the end");
        Check(Old.Request(saveBytes) is { Action: AltarsAction.SaveSettings } o && o.Settings.SequenceEqual(With(48)[..7]),
            "an older server reads a 0.5.2 window's seven settings it knows");
        Check(Read<AltarsRequest>(saveBytes).Settings[at] == 48, "a 0.5.2 server reads placeReach");
        var fromOldWindow = Read<AltarsRequest>(oldSaveBytes);
        Check(fromOldWindow.Settings[at] == SettingIndex.NotSent &&
              SettingIndex.Complete(fromOldWindow.Settings, With(24)).SequenceEqual([16, 0, 0, 0, 0, 1, 100, 24]) &&
              SettingIndex.Complete([12, 0, 0, 0, 0, 1, 100], With(24))[at] == 24,
            "an older window's request carries no reach: the saved one stays");
        Check(SettingIndex.Complete([12, 0, 0, 0, 0, 1], With(24)).Length == 6, "a 0.3.0 window's six are left as they are (and refused)");
        Check(Read<AltarsRequest>(Bytes(new AltarsRequest(AltarsAction.Refresh, new int[SettingIndex.Count], AltarsRequest.OpenWindow))).OpensWindow,
            "the ask for the window still reads as one");

        // ---- the preview's messages: the reach at the end of the zones and the probe
        var sizes = PreviewGeometry.GameSizes.ToArray();
        var zones = new PreviewZones(9, new WorldPosition(3790, 830, 1430), false, 5, 16, Vector3.Zero, sizes, [], [], 32);
        Check(Round(zones).Reach == 32 && Round(zones with { Reach = -1 }).Reach == -1, "zones: the reach round trips, and none from an older server");
        var zonesOld = Bytes(zones with { Reach = -1 });
        Check(Bytes(zones).Length == zonesOld.Length + 4 && Bytes(zones).AsSpan(0, zonesOld.Length).SequenceEqual(zonesOld),
            "zones: a 0.5.2 server's bytes are an older one's and the reach after them");
        Check(Old.Zones(Bytes(zones)) == 5, "an older game reads a 0.5.2 server's zones and stops before the reach");
        Reject(() => Read<PreviewZones>([.. zonesOld, .. BitConverter.GetBytes(float.PositiveInfinity)]), "zones: an infinite reach");
        Reject(() => Read<PreviewZones>([.. zonesOld, .. BitConverter.GetBytes(-5f)]), "zones: a negative reach");
        Reject(() => Read<PreviewZones>([.. zonesOld, .. BitConverter.GetBytes(5000f)]), "zones: a reach past any game's");
        var probe = new PreviewProbe(4, true, new WorldPosition(1, 2, 3), ProbeVerdict.Valid, 20.5f, 32);
        Check(Round(probe) == probe && Round(probe with { Reach = -1 }).Reach == -1, "a probe: the reach it was judged by round trips");
        var probeOld = Bytes(probe with { Reach = -1 });
        Check(Bytes(probe).Length == probeOld.Length + 4 && Bytes(probe).AsSpan(0, probeOld.Length).SequenceEqual(probeOld),
            "a probe: an older one's bytes and the reach after them");
        Check(Old.Probe(Bytes(probe)) is (ProbeVerdict.Valid, 20.5f), "an older game reads a 0.5.2 probe's verdict and distance");
        Reject(() => Read<PreviewProbe>([.. probeOld, .. BitConverter.GetBytes(float.NaN)]), "a probe: a reach that is not a number");
        Check(PreviewGeometry.ProbeRefusal(2, new WorldPosition(1100, 50, 1000), new WorldPosition(1000, 50, 1000), 32) is
                  { Verdict: ProbeVerdict.TooFar, Reach: 32 } && PreviewGeometry.ProbeRefusal(3, default, null, 32) is { Reach: 32 },
            "the server's refusals carry its reach too");
        return n;
    }

    /// <summary>The decoders of 0.5.0 to 0.5.2 as reviewed (Messages.cs, PreviewMessages.cs at 61e2b4e), as an older game or
    /// server reads a 0.5.2 peer's bytes: they read what they know and stop.</summary>
    private static class Old
    {
        public static (int[] Running, int[] Saved, int[] Area) State(byte[] bytes)
        {
            var r = new NetReader(bytes);
            r.Bool(); r.Bool(); r.Bool(); r.Bool();
            r.String(1024);
            for (var i = 0; i < 6; i++) r.Int32();
            var running = new int[7];
            for (var i = 0; i < 7; i++) running[i] = r.Int32();
            var saved = new int[7];
            for (var i = 0; i < 7; i++) saved[i] = r.Int32();
            r.Bytes(64);
            r.Bytes(64);
            var area = new int[r.Byte()];
            for (var i = 0; i < area.Length; i++) area[i] = r.Int32();
            return (running, saved, area);
        }

        public static (AltarsAction Action, int[] Settings) Request(byte[] bytes)
        {
            var r = new NetReader(bytes);
            var action = (AltarsAction)r.Byte();
            r.Int32();
            var settings = new int[7];
            for (var i = 0; i < 7; i++) settings[i] = r.Int32();
            return (action, settings);
        }

        public static int Zones(byte[] bytes)
        {
            var r = new NetReader(bytes);
            r.UInt32();
            r.Double(); r.Double(); r.Double();
            r.Bool();
            var altars = r.Int32();
            r.Int32();
            for (var i = 0; i < 3; i++) r.Single();
            var sizes = r.Byte();
            for (var i = 0; i < sizes * 3; i++) r.Single();
            var zones = r.Byte();
            for (var i = 0; i < zones; i++)
            {
                r.UInt32();
                r.Double(); r.Double(); r.Double();
                r.Single(); r.Single(); r.Single();
                r.Bool();
                r.UInt16();
                r.Double(); r.Double(); r.Double();
            }
            var names = r.Byte();
            for (var i = 0; i < names; i++) r.String(128);
            return altars;
        }

        public static (ProbeVerdict Verdict, float Distance) Probe(byte[] bytes)
        {
            var r = new NetReader(bytes);
            r.UInt32();
            r.Bool();
            r.Double(); r.Double(); r.Double();
            var verdict = (ProbeVerdict)r.Byte();
            return (verdict, r.Single());
        }
    }
}
