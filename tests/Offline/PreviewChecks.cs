// SPDX-License-Identifier: MIT
// The placement preview's offline checks: the merge prediction (touching counts, the edge margin, two bases joined, the
// first upgrade that merges, abandoned zones, mergeBases), the game's grouping of touching zones, the zone offset, the
// inspection view (zoom steps, wheel, moves held within the bound, pan, reset), dashes, the screen-to-world direction, the
// server's verdicts, the hint texts and the preview channel's messages (round trips and refusals). 0.5.2: the Flame Altar's
// 8 m reach, the character's own aim, what a place request came to, and switch keys on the same key as a working key.
using System.Numerics;
using Kiln;
using MoreFlameAltars;

internal static class PreviewChecks
{
    public static int Run()
    {
        var n = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("preview: " + name);
            n++;
        }
        void Reject(Action decode, string name)
        {
            try { decode(); }
            catch (NetFormatException) { n++; return; }
            throw new Exception("preview: " + name);
        }

        var sizes = PreviewGeometry.GameSizes;  // 40, 80, 120, 160, 160 m
        PreviewZone Zone(int key, double x, double z, double side = 40, bool abandoned = false, uint altar = 1, double y = 0) =>
            new(altar, ZoneBox.Around(new WorldPosition(x, y, z), new Vector3((float)side)), abandoned, key, new WorldPosition(x, y, z), 1);

        // ---- boxes: touching counts, a gap is the largest axis gap
        var a = ZoneBox.Around(new WorldPosition(0, 0, 0), new Vector3(40));
        Check(a.Touches(ZoneBox.Around(new WorldPosition(40, 0, 0), new Vector3(40))), "faces on each other touch (the game's rule: touching zones are one base)");
        Check(!a.Touches(ZoneBox.Around(new WorldPosition(40.01, 0, 0), new Vector3(40))), "a centimetre apart does not touch");
        Check(Math.Abs(a.Gap(ZoneBox.Around(new WorldPosition(45, 0, 50), new Vector3(40))) - 10) < 1e-9, "the gap is the largest axis gap (z 10 m, x 5 m)");
        Check(!a.Touches(ZoneBox.Around(new WorldPosition(0, 50, 0), new Vector3(40))), "zones stacked 10 m apart in height do not touch");
        Check(a.Gap(ZoneBox.Around(new WorldPosition(10, 0, 10), new Vector3(40))) < 0, "overlapping zones have a negative gap");

        // ---- the prediction
        var lake = new[] { Zone(0, 60, 0), Zone(0, 100, 0, altar: 2) };  // one base of two altars, 60 and 100 m east
        var v = PreviewGeometry.Predict(new WorldPosition(0, 0, 0), sizes, lake, mergedWorld: false);
        Check(v.Kind == MergeKind.Separate && v.Nearest == 0 && Math.Abs(v.NearestGap - 20) < 1e-9, "20 m from the nearest zone: a separate base");
        Check(v.UpgradeLevel == 2 && v.UpgradeBases.SequenceEqual([0]), "at altar level 2 (80 m) it reaches the zone 60 m away: merges then");
        v = PreviewGeometry.Predict(new WorldPosition(20, 0, 0), sizes, lake, false);
        Check(v.Kind == MergeKind.Merge && v.Bases.SequenceEqual([0]) && v.UpgradeLevel == 0, "touching a zone of one base: merges with it, nothing more at upgrades");
        v = PreviewGeometry.Predict(new WorldPosition(19, 0, 0), sizes, lake, false);
        Check(v.Kind == MergeKind.Edge && v.Nearest == 0 && Math.Abs(v.NearestGap - 1) < 1e-9, "1 m short of touching: at the edge, may merge");
        v = PreviewGeometry.Predict(new WorldPosition(18, 0, 0), sizes, lake, false);
        Check(v.Kind == MergeKind.Separate, "2 m short is past the 1.5 m edge margin: separate");
        var two = new[] { Zone(0, -40, 0), Zone(1, 40, 0, altar: 2) };
        v = PreviewGeometry.Predict(new WorldPosition(0, 0, 0), sizes, two, false);
        Check(v.Kind == MergeKind.Joins && v.Bases.SequenceEqual([0, 1]), "touching two bases: joins them into one");
        v = PreviewGeometry.Predict(new WorldPosition(0, 0, 0), sizes, [Zone(0, 40, 0, abandoned: true)], false);
        Check(v.Kind == MergeKind.Separate && v.Nearest == -1, "an abandoned altar's zone neither merges nor counts as nearest");
        v = PreviewGeometry.Predict(new WorldPosition(5000, 0, 5000), sizes, lake, mergedWorld: true);
        Check(v.Kind == MergeKind.MergedWorld && v.UpgradeLevel == 0, "with mergeBases' one base, every new altar joins it, wherever it stands");
        v = PreviewGeometry.Predict(new WorldPosition(0, 0, 0), sizes, [], true);
        Check(v.Kind == MergeKind.Separate, "a merged world with no zone near: separate (nothing to join here)");
        v = PreviewGeometry.Predict(new WorldPosition(0, 0, 0), [], lake, false);
        Check(v.Kind == MergeKind.Separate && v.UpgradeLevel == 2, "no sizes from the server: the game's own sizes");
        var big = new[] { new Vector3(80), new Vector3(160), new Vector3(239), new Vector3(239), new Vector3(239) };
        v = PreviewGeometry.Predict(new WorldPosition(0, 0, 0), big, lake, false);
        Check(v.Kind == MergeKind.Merge, "buildArea 200: the first level's 80 m zone already reaches the zone 60 m away");
        var far = new[] { Zone(3, 0, 300) };
        v = PreviewGeometry.Predict(new WorldPosition(0, 0, 0), sizes, far, false);
        Check(v.Kind == MergeKind.Separate && v.UpgradeLevel == 0, "a base 300 m away: no upgrade reaches it");

        // ---- the words
        var names = new Dictionary<int, string> { [0] = "LakeShire", [1] = "  Hollow " };
        string Name(int k) => PreviewGeometry.BaseName(k, names, two, new WorldPosition(0, 0, 0));
        Check(Name(0) == "LakeShire" && Name(1) == "Hollow", "a base's name is the name a player gave its altar, trimmed");
        Check(PreviewGeometry.BaseName(7, names, [Zone(7, 0, 85)], new WorldPosition(0, 0, 0)) == "the base 85 m north",
            "an unnamed base is named by where it lies");
        Check(PreviewGeometry.BaseName(7, names, [Zone(7, 60, 60)], new WorldPosition(0, 0, 0)) == "the base 85 m north-east",
            "north-east, rounded");
        Check(PreviewGeometry.Headline(PreviewGeometry.Predict(new WorldPosition(0, 0, 0), sizes, two, false), Name)
              == "Would join LakeShire and Hollow into one base", "the headline names both bases");
        var sep = PreviewGeometry.Predict(new WorldPosition(0, 0, 0), sizes, lake, false);
        Check(PreviewGeometry.Headline(sep, Name) == "Separate base", "separate: the headline");
        Check(PreviewGeometry.Upgrade(sep, Name) == "Upgraded to altar level 2, it would also merge with LakeShire", "the upgrade line names the level and the base");
        Check(PreviewGeometry.Upgrade(PreviewGeometry.Predict(new WorldPosition(0, 0, 0), sizes, far, false),
                  k => "Far") == "Nearest: Far, 260 m away; no upgrade reaches it", "no upgrade merges: the nearest base and its distance");
        Check(PreviewGeometry.Headline(PreviewGeometry.Predict(new WorldPosition(19, 0, 0), sizes, lake, false), Name)
              == "At the edge of LakeShire: may merge (within 1.0 m)", "the edge headline");
        Check(PreviewGeometry.Words(ProbeVerdict.Limit, 16, 16) == "Altar limit reached (16 of 16)" &&
              PreviewGeometry.Words(ProbeVerdict.Valid, 1, 2) == "", "the verdict words");

        // ---- the game's grouping without the server's base list
        var boxes = new[]
        {
            ZoneBox.Around(new WorldPosition(0, 0, 0), new Vector3(40)), ZoneBox.Around(new WorldPosition(500, 0, 0), new Vector3(40)),
            ZoneBox.Around(new WorldPosition(40, 0, 0), new Vector3(40)), ZoneBox.Around(new WorldPosition(80, 0, 0), new Vector3(40)),
            ZoneBox.Around(new WorldPosition(520, 0, 0), new Vector3(40)),
        };
        var g = PreviewGeometry.GroupByTouch(boxes);
        Check(g.SequenceEqual([0, 1, 0, 0, 1]), "a chain of touching zones is one base; the key is its lowest index");
        g = PreviewGeometry.GroupByTouch(boxes, [false, false, true, false, false]);
        Check(g[2] == 2 && g[3] == 3 && g[0] == 0, "an abandoned zone breaks the chain and stands alone");

        // ---- where a zone's centre lies relative to its altar
        var off = PreviewGeometry.MedianOffset([
            (new WorldPosition(0, 10, 0), new WorldPosition(0, 12, 0)), (new WorldPosition(5, 5, 5), new WorldPosition(5, 7, 5)),
            (new WorldPosition(9, 9, 9), new WorldPosition(9, 70, 9))]);
        Check(off == new Vector3(0, 2, 0), "the median offset ignores one odd altar");
        Check(PreviewGeometry.MedianOffset([]) == Vector3.Zero, "no altar: the zone is centred on the altar");
        Check(PreviewGeometry.MedianOffset([(new WorldPosition(0, 0, 0), new WorldPosition(0, 90, 0))]).Y == 20, "held within 20 m");
        Check(PreviewGeometry.LevelOf(80, sizes) == 2 && PreviewGeometry.LevelOf(160, sizes) == 4 && PreviewGeometry.LevelOf(100, sizes) == 0,
            "an altar's level from its zone (levels 4 and 5 share 160 m: the lower)");

        // ---- the server's verdict
        Check(PreviewGeometry.Judge(false, 5, 1, 16) == ProbeVerdict.NoGround, "no ground");
        Check(PreviewGeometry.Judge(true, 5, 16, 16) == ProbeVerdict.Limit, "the limit");
        Check(PreviewGeometry.Judge(true, 40, 2, 16) == ProbeVerdict.TooFar, "out of reach");
        Check(PreviewGeometry.Judge(true, 7, 2, 16) == ProbeVerdict.Valid && PreviewGeometry.Judge(true, 3, -1, -1) == ProbeVerdict.Valid,
            "within reach and below the limit (or the limit unknown)");

        // ---- 0.5.2: the Flame Altar's own reach (game data: restrictDistance, maxDistance 8 m from the character to the
        // centre of its placement box, 0.35 m off its spot), not the crosshair's 31 m
        Check(PreviewGeometry.AltarReachMetres == 8 && PreviewGeometry.Placeable(8) <= 8 - Math.Sqrt(0.25 * 0.25 * 2) - 0.1,
            "the pinned spot counts as in reach only where the box's centre surely is within the game's 8 m");
        Check(PreviewGeometry.Judge(true, 30, 2, 16) == ProbeVerdict.TooFar, "30 m from the character: 0.5.1 said placeable, the game refuses");
        Check(PreviewGeometry.Judge(true, 7.4, 2, 16) == ProbeVerdict.Valid && PreviewGeometry.Judge(true, 7.6, 2, 16) == ProbeVerdict.TooFar &&
              PreviewGeometry.Judge(true, 9.3, 2, 16) == ProbeVerdict.TooFar, "7.4 m placeable; 7.6 m and 9.3 m too far");
        Check(PreviewGeometry.Judge(false, 20, 2, 16) == ProbeVerdict.NoGround && PreviewGeometry.Judge(true, 20, 16, 16) == ProbeVerdict.Limit,
            "no ground and the limit are said before the reach");
        Check(PreviewGeometry.Reread(ProbeVerdict.Valid, 20) == ProbeVerdict.TooFar && PreviewGeometry.Reread(ProbeVerdict.Valid, 5) == ProbeVerdict.Valid &&
              PreviewGeometry.Reread(ProbeVerdict.NoGround, 20) == ProbeVerdict.NoGround && PreviewGeometry.Reread(ProbeVerdict.Unknown, -1) == ProbeVerdict.Unknown &&
              PreviewGeometry.Reread(ProbeVerdict.Valid, -1) == ProbeVerdict.Valid,
            "a 0.5.0/0.5.1 server's 'valid' at 20 m is too far in a 0.5.2 game; other verdicts and an unknown distance stay");
        var tooFar = PreviewGeometry.Words(ProbeVerdict.TooFar, 3, 16, 9.34);
        Check(tooFar.Contains("(9.3 m)") && tooFar.Contains("within 7.5 m of your character") && tooFar.Contains("the game's 8 m") &&
              !tooFar.Contains("31"), "too far: the distance, the 7.5 m that turns it red and the game's 8 m, never 31 m");
        Check(PreviewGeometry.Words(ProbeVerdict.TooFar, 3, 16) ==
              "Too far from you: pin a Flame Altar within 7.5 m of your character (the game's 8 m, less a margin)",
            "too far with the distance unknown");
        // 7.6 to 8 m is red: its words never say a reach it is within (0.5.2's first text: "(7.8 m): ... within 8 m")
        var red = PreviewGeometry.Words(ProbeVerdict.TooFar, 3, 16, 7.8);
        Check(PreviewGeometry.Judge(true, 7.8, 2, 16) == ProbeVerdict.TooFar && red.Contains("(7.8 m)") && !red.Contains("within 8 m"),
            "7.8 m is too far, and its words name the 7.5 m it is past, not the 8 m it is within");

        // ---- 0.5.2: the character's own aim while pinned (the game's server takes four checks from it)
        var pinAt = new WorldPosition(100, 50, 100);
        Check(PreviewGeometry.Aim(false, true, pinAt, pinAt).Read == AimRead.Unknown, "no crosshair sample: unknown");
        Check(PreviewGeometry.Aim(true, false, null, pinAt) == new AimState(AimRead.None, -1), "the aim on nothing");
        Check(PreviewGeometry.Aim(true, true, null, pinAt).Read == AimRead.None, "a hit without a point is no spot");
        Check(PreviewGeometry.Aim(true, true, new WorldPosition(double.NaN, 0, 0), pinAt).Read == AimRead.None, "a NaN point is no spot");
        Check(PreviewGeometry.Aim(true, true, new WorldPosition(101.5, 49, 101.5), pinAt) is { Read: AimRead.OnPin } on && Math.Abs(on.Off - Math.Sqrt(4.5)) < 1e-9,
            "2.1 m from the pin: on it");
        Check(PreviewGeometry.Aim(true, true, new WorldPosition(106, 50, 100), pinAt) is { Read: AimRead.Off, Off: 6 }, "6 m from the pin: off it");

        // ---- 0.5.2: what a place request came to
        PlaceOutcome O(BuildingInputState s, long sinceSubmit, long sinceDispatch = -1, bool noServer = false, bool zone = false) =>
            PreviewGeometry.Outcome(s, sinceSubmit, sinceDispatch, noServer, zone);
        Check(O(BuildingInputState.Queued, 100) == PlaceOutcome.Wait && O(BuildingInputState.Pressed, 4000) == PlaceOutcome.Wait,
            "queued or pressed: wait for Kiln");
        Check(O(BuildingInputState.Pressed, 13_000) == PlaceOutcome.Lost, "pressed past Kiln's own 10 s end: lost");
        Check(O(BuildingInputState.TimedOut, 5100) == PlaceOutcome.TimedOut && O(BuildingInputState.Cancelled, 30) == PlaceOutcome.Cancelled,
            "Kiln's timeout and cancel are said as such");
        Check(O(BuildingInputState.Dispatched, 200, 100) == PlaceOutcome.Wait && O(BuildingInputState.Dispatched, 4400, 4300) == PlaceOutcome.Wait,
            "dispatched: wait for the zones");
        Check(O(BuildingInputState.Dispatched, 4700, 4500) == PlaceOutcome.NotPlaced, "4.5 s after the game took it, no altar: not placed");
        Check(O(BuildingInputState.Dispatched, 60_000, 30_000, zone: true) == PlaceOutcome.Placed && O(BuildingInputState.Unknown, 900, zone: true) == PlaceOutcome.Placed,
            "a new zone at the spot is placed, whatever Kiln says");
        Check(O(BuildingInputState.Dispatched, 300, 200, noServer: true) == PlaceOutcome.Unconfirmed, "no zones from this server: sent, not confirmed");
        Check(O(BuildingInputState.Unknown, 5000) == PlaceOutcome.Wait && O(BuildingInputState.Unknown, 7000) == PlaceOutcome.Wait &&
              O(BuildingInputState.Unknown, 10_600) == PlaceOutcome.Lost && O(BuildingInputState.Unknown, 6100, noServer: true) == PlaceOutcome.Lost,
            "Kiln can't say: the zones get their time, then it is lost");
        var notPlaced = PreviewGeometry.NotPlacedWords(5.24, new AimState(AimRead.OnPin, 0.4));
        Check(notPlaced.Contains("5.2 of 7.5 m") && notPlaced.Contains("enemies nearby") && notPlaced.Contains("no-build area"),
            "not placed with the aim on the pin: the reach it had (of the hint's 7.5 m), then the game's other checks");
        var aimOff = PreviewGeometry.NotPlacedWords(-1, new AimState(AimRead.Off, 6));
        Check(aimOff.Contains("6 m from the pin") && aimOff.Contains("pin again") && !aimOff.Contains(" m)"),
            "not placed with the aim elsewhere: says so, the reach left out when unknown");
        Check(PreviewGeometry.NotPlacedWords(3, new AimState(AimRead.None, -1)).Contains("was on nothing"), "not placed with the aim on nothing");

        // ---- 0.5.2: a switch on the same key as a working key rests; Kiln matches modifiers exactly (HadToRegister)
        var shiftA = KeyChord.Parse("Shift+A");
        Check(!PreviewGeometry.Shadowed(shiftA, [KeyChord.Parse("A"), KeyChord.Parse("W")]), "Shift+A is not the pinned altar's A");
        Check(PreviewGeometry.Shadowed(KeyChord.Parse("A"), [KeyChord.Parse("A")]), "A on the switch and on 'move left': the move wins while pinned");
        Check(!PreviewGeometry.Shadowed(KeyChord.Parse("Ctrl+F5"), [KeyChord.Parse("F5"), KeyChord.Parse("Pad:RS")]) &&
              PreviewGeometry.Shadowed(KeyChord.Parse("F5"), [KeyChord.Parse("F5")]), "Ctrl+F5 is not the pin's F5; F5 on both would be");
        Check(!PreviewGeometry.Shadowed(KeyChord.None, [KeyChord.None]), "a switch with no key is never shadowed");

        // ---- the server's bounds: asks per second by kind, and answers only around the asking player's character
        var rate = new PreviewRate();
        var zonesOk = Enumerable.Range(0, 10).Count(_ => rate.Allow(7, PreviewAskKind.Zones, 5_000));
        var probesOk = Enumerable.Range(0, 40).Count(_ => rate.Allow(7, PreviewAskKind.Probe, 5_000));
        Check(zonesOk == PreviewRate.ZonesPerSecond && probesOk == PreviewRate.ProbesPerSecond,
            "a player gets a few zone lists and the probes of a moving pin per second, each kind its own budget");
        Check(rate.Allow(8, PreviewAskKind.Zones, 5_000) && rate.Allow(7, PreviewAskKind.Zones, 6_000),
            "another player has a budget of its own, and the next second a new one");
        Check(1000 / PreviewGeometry.ProbeEveryMs + 1 <= PreviewRate.ProbesPerSecond, "the client's own pace (a moving pin and the refresh) fits the budget");
        var me = new WorldPosition(1000, 50, 1000);
        Check(PreviewGeometry.ProbeRefusal(1, new WorldPosition(1040, 80, 1030), me) is null, "a pin 50 m from the character: the server rays the ground");
        var refused = PreviewGeometry.ProbeRefusal(2, new WorldPosition(1100, 50, 1000), me);
        Check(refused is { Ground: false, Verdict: ProbeVerdict.TooFar, Seq: 2 } && Math.Abs(refused.Distance - 100) < 1e-3,
            "100 m from the character: too far, and no ground ray (no probing of other bases from afar)");
        Check(PreviewGeometry.ProbeRefusal(3, me, null) is { Ground: false, Verdict: ProbeVerdict.Unknown, Distance: -1 },
            "where the server can't say where the character is: no ground ray");
        Check(PreviewGeometry.ZonesAllowed(me, new WorldPosition(1250, 0, 1100)) && !PreviewGeometry.ZonesAllowed(me, new WorldPosition(1400, 0, 1000)) &&
              !PreviewGeometry.ZonesAllowed(null, new WorldPosition(9000, 0, 9000)), "zones only around a known character position (300 m)");
        Check(PreviewGeometry.ProbeRadius >= PreviewGeometry.ReachMetres + PreviewGeometry.MoveRadius + 8 &&
              PreviewGeometry.PinLeaveMetres > PreviewGeometry.ProbeRadius, "the bound holds every pin the game could place, and the pin goes only past it");
        Check(RefusedRoundTrip(), "a refused probe passes the client's decoder");
        bool RefusedRoundTrip()
        {
            var w = new NetWriter();
            refused!.Encode(w);
            var r = new NetReader(w.WrittenSpan);
            return PreviewProbe.Decode(ref r).Verdict == ProbeVerdict.TooFar;
        }

        // ---- the inspection view
        var view = new PinView(new WorldPosition(100, 50, 200), sizes);
        view.SetLens(60, 16 / 9.0);
        var h1 = view.Height;
        Check(view.ZoomLevel == 1 && Math.Abs(h1 - (20 * 1.12 + 4) / Math.Tan(Math.PI / 6)) < 1e-6, "pinned: fitted to the first level's 40 m area");
        view.Step(1);
        Check(view.ZoomLevel == 2 && view.Height > h1, "a zoom step out: the second level's area");
        view.Step(10);
        Check(view.ZoomLevel == 5, "zoom steps stop at level 5");
        view.Step(-10);
        Check(view.ZoomLevel == 1 && Math.Abs(view.Height - h1) < 1e-9, "and at level 1");
        view.Wheel(3);
        Check(view.ZoomLevel == 0 && view.Height < h1, "the wheel zooms in between the steps");
        view.Wheel(-200);
        Check(view.Height <= PreviewGeometry.FitHeight(160, 60, 16 / 9.0) * 1.6 + 1e-9, "the wheel stops a little past the largest area");
        view.Wheel(500);
        Check(view.Height == PreviewGeometry.MinHeight, "and at the lowest height");
        view.Step(1);
        Check(view.ZoomLevel == 2, "a step after the wheel goes from the nearest level");
        var rev = view.MoveRevision;
        Check(view.Move(1, 0, 10) && Math.Abs(view.Pin.X - 110) < 1e-9 && view.MoveRevision == rev + 1, "a move east");
        Check(view.Move(1, 0, 50) && Math.Abs(view.Moved - PreviewGeometry.MoveRadius) < 1e-9, "held within the move bound");
        Check(!view.Move(1, 0, 5), "at the bound, a move outward does nothing");
        Check(view.Move(-1, 0, 5) && Math.Abs(view.Moved - (PreviewGeometry.MoveRadius - 5)) < 1e-9, "a move back inward works");
        view.SetGround(view.Pin with { Y = double.NaN });
        Check(view.Pin.Y == 50, "a NaN ground is ignored");
        view.SetGround(view.Pin with { Y = 47.5 });
        Check(view.Pin.Y == 47.5, "the ground answer snaps the pin to it");
        Check(view.Camera.Y == view.Target.Y + view.Height && view.Camera.X == view.Target.X, "the camera is straight above its target");
        var camRev = view.CameraRevision;
        var cam = view.Camera;
        view.Move(0, 1, 3);
        Check(view.Camera == cam && view.CameraRevision == camRev, "moving the pinned altar leaves the camera where it is");
        view.Pan(500, 0);
        Check(Math.Abs(view.PanX - 80) < 1e-9 && view.Target.X == view.Origin.X + 80 && view.CameraRevision == camRev + 1,
            "the pan stays within the largest area around where it was pinned");
        view.Reset();
        Check(view.Pin.X == 100 && view.Pin.Z == 200 && view.PanX == 0 && view.ZoomLevel == 1, "reset: back where it was pinned, first level");
        Check(!new PinView(new WorldPosition(0, 0, 0), sizes).Move(double.NaN, 0, 1), "a NaN move is refused");

        // ---- placing from the pin: never at a guessed height
        var pv = new PinView(new WorldPosition(0, 10, 0), sizes);
        Check(pv.HeightKnown, "where it was pinned, the height is the crosshair's own hit");
        pv.Move(1, 0, 5);
        Check(!pv.HeightKnown && pv.Pin.Y == 10, "moved: the height is a guess until the server's ground answer for that spot");
        pv.SetGround(new WorldPosition(4.5, 12, 0));
        Check(pv.Pin.Y == 12 && !pv.HeightKnown, "an answer for a spot 50 cm short sets the height, but it is not this spot's");
        pv.SetGround(new WorldPosition(5, 12.5, 0));
        Check(pv.HeightKnown && pv.Pin.Y == 12.5, "the spot's own answer: it may be placed");
        pv.Move(0, 1, 1);
        Check(!pv.HeightKnown, "moved again: a guess again");
        pv.Reset();
        Check(pv.HeightKnown && pv.Pin == new WorldPosition(0, 10, 0), "back where it was pinned: at the crosshair's own height, not the last spot's");

        // ---- the ground ray: from just above the pin's last ground, higher only where that starts inside the ground
        Check(PreviewGeometry.ReadLowRay(true, 2.4) == GroundRead.Found, "a floor 2.4 m under the ray's start: the floor (a roof above is never reached)");
        Check(PreviewGeometry.ReadLowRay(true, 0) == GroundRead.Higher && PreviewGeometry.ReadLowRay(true, 0.01) == GroundRead.Higher,
            "a ray starting inside the ground (a rise steeper than a step): asked again from 30 m up");
        Check(PreviewGeometry.ReadLowRay(true, null) == GroundRead.None, "nothing within 60 m down: no ground");
        Check(PreviewGeometry.ReadLowRay(false, null) == GroundRead.Unknown,
            "a ray the server could not run (its shared ray budget, an area not loaded): unknown, not 'no ground'");
        Check(PreviewGeometry.GroundLow < 2.5 && PreviewGeometry.GroundLow >= PreviewGeometry.ProbeStepMetres * Math.Tan(Math.PI / 3),
            "the low start stays under a room's ceiling and still follows a 60 degree slope from one probe to the next");

        // ---- the pin's probes: while it moves at most every 100 ms, while it stands once a second; far from it, it goes
        Check(PreviewGeometry.ProbeDue(moved: true, sinceAskMs: 100, now: 1000, next: 1000) &&
              !PreviewGeometry.ProbeDue(moved: true, sinceAskMs: 50, now: 1000, next: 1050), "a moving pin asks at most every 100 ms");
        Check(!PreviewGeometry.ProbeDue(moved: false, sinceAskMs: 500, now: 1000, next: 0) &&
              PreviewGeometry.ProbeDue(moved: false, sinceAskMs: 1000, now: 1000, next: 0),
            "a pin standing still asks again once a second (the reach and the altar count stay current)");
        Check(PreviewGeometry.PinLeft(new PreviewProbe(1, false, me, ProbeVerdict.TooFar, 150)) &&
              !PreviewGeometry.PinLeft(new PreviewProbe(1, true, me, ProbeVerdict.TooFar, 40)) &&
              !PreviewGeometry.PinLeft(new PreviewProbe(1, false, me, ProbeVerdict.Unknown, -1)),
            "the server saying the character is 150 m from the pin (respawned, travelled) ends it; out of reach or unknown does not");

        // ---- the pinned keys: only in play; the game's text chat keeps the pin but has its keys (Escape, Backspace, arrows)
        Check(MoreFlameAltarsMod.PinKeysLive(ScreenKind.InGame) && MoreFlameAltarsMod.PinKeysLive(ScreenKind.Other) &&
              MoreFlameAltarsMod.PinKeysLive(ScreenKind.None), "in play the pinned keys work");
        Check(!MoreFlameAltarsMod.PinKeysLive(ScreenKind.Chat) && MoreFlameAltarsMod.PinKept(ScreenKind.Chat),
            "while typing in the game's chat the pin stays, and Escape, Backspace and the arrows are the chat's");
        Check(new[] { ScreenKind.Inventory, ScreenKind.Map, ScreenKind.PauseMenu, ScreenKind.Storage, ScreenKind.Dialog, ScreenKind.Crafting }
                  .All(k => !MoreFlameAltarsMod.PinKeysLive(k) && !MoreFlameAltarsMod.PinKept(k)),
            "a game menu takes the keys at once and ends the pin");

        // ---- the view from above's lease: what to let go of after an answer, so the game's own view always comes back
        var held = new CameraLease(11, CameraEndpoint.Local, new EntityId(5), 1);
        var other = new CameraLease(12, CameraEndpoint.Local, new EntityId(5), 1);
        CameraResult Answer(bool ok, CameraLease lease, CameraReason why = CameraReason.None, bool may = false) =>
            new(ok, ok ? null : "no", why, lease, 1, ok ? CameraCommitScope.ClientFrame : CameraCommitScope.None, may);
        Check(MoreFlameAltarsMod.LeaseToEnd(held, Answer(true, held)) is null && MoreFlameAltarsMod.LeaseToEnd(null, Answer(true, held)) is null,
            "an applied request or update: nothing to let go of");
        Check(MoreFlameAltarsMod.LeaseToEnd(held, Answer(false, held, CameraReason.FrameFault)) == held,
            "a refused update leaves the lease showing its last view: it is ended (else the view stays from above until the lease runs out)");
        Check(MoreFlameAltarsMod.LeaseToEnd(held, null) == held, "an update whose task faulted: the lease is ended too");
        Check(MoreFlameAltarsMod.LeaseToEnd(null, Answer(false, other, CameraReason.TransportTimeout, may: true)) == other,
            "a refused first request that may have shown: its lease is ended");
        Check(MoreFlameAltarsMod.LeaseToEnd(null, Answer(false, default, CameraReason.Busy)) is null, "a refused first request that never showed: nothing to end");
        Check(MoreFlameAltarsMod.CameraRetries(CameraReason.RateLimit) && MoreFlameAltarsMod.CameraRetries(CameraReason.SnapshotBusy) &&
              !MoreFlameAltarsMod.CameraRetries(CameraReason.Busy) && !MoreFlameAltarsMod.CameraRetries(CameraReason.FrameFault),
            "only a full queue or a snapshot being written is asked again; any other refusal falls back to the normal view");
        Check(new[] { CameraReason.Busy, CameraReason.FrameFault, CameraReason.SnapshotStale, CameraReason.Bounds }
                  .All(r => MoreFlameAltarsMod.CameraWords(r) is { Length: > 0 } w && !w.Contains(r.ToString())) &&
              Enum.GetValues<CameraEndReason>().All(r => !MoreFlameAltarsMod.CameraEndWords(r).Contains(r.ToString())),
            "why the view from above stopped, in words (no raw names on screen)");

        // ---- dashes and directions
        Span<(float A, float B)> dashes = stackalloc (float, float)[64];
        var count = PreviewGeometry.Dashes(10, 1, 32, 0, dashes);
        Check(count == 5 && dashes[0] == (0f, 0.1f) && Math.Abs(dashes[4].B - 0.9f) < 1e-6, "1 m dashes on 10 m: five dashes");
        count = PreviewGeometry.Dashes(1000, 1, 16, 0, dashes);
        Check(count <= 17 && count >= 16, "a long edge gets at most the asked number of (longer) dashes");
        count = PreviewGeometry.Dashes(10, 1, 32, 0.25, dashes);
        Check(count == 6 && dashes[0] == (0f, 0.05f) && dashes[5].B == 1f, "a shifted pattern (the crawl) starts and ends with part dashes");
        Check(PreviewGeometry.Dashes(0, 1, 8, 0, dashes) == 0, "no length, no dashes");
        var (dx, dz) = PreviewGeometry.ScreenToWorld(new Vector2(10, 0), new Vector2(0, -10), new Vector2(0, -1));
        Check(Math.Abs(dx) < 1e-9 && Math.Abs(dz - 1) < 1e-9, "north-up view: screen up is north");
        (dx, dz) = PreviewGeometry.ScreenToWorld(new Vector2(-10, 0), new Vector2(0, -10), new Vector2(1, 0));
        Check(Math.Abs(dx + 1) < 1e-9 && Math.Abs(dz) < 1e-9, "a mirrored view: screen right is west");
        (dx, dz) = PreviewGeometry.ScreenToWorld(Vector2.Zero, Vector2.Zero, new Vector2(1, 0));
        Check(Math.Abs(dx - 1) < 1e-9 && Math.Abs(dz) < 1e-9, "no projection: north-up");
        var fp = PreviewGeometry.Footprint(ZoneBox.Around(new WorldPosition(0, 100, 0), new Vector3(40)), 0);
        Check(fp.Length == 4 && fp.All(p => p.Y == 80) && fp[0] == new WorldPosition(-20, 80, -20), "a footprint is held within the zone's own height");
        Check(PreviewGeometry.Compass(1, 0) == "east" && PreviewGeometry.Compass(0, -1) == "south" && PreviewGeometry.Compass(-1, 1) == "north-west",
            "compass words");

        // ---- the messages
        T Round<T>(T m) where T : INetMessage<T>
        {
            var w = new NetWriter();
            m.Encode(w);
            var r = new NetReader(w.WrittenSpan);
            return T.Decode(ref r);
        }
        var ask = Round(new PreviewAsk(PreviewAskKind.Probe, 7, new WorldPosition(3000.5, 850.25, 1500)));
        Check(ask.Kind == PreviewAskKind.Probe && ask.Seq == 7 && ask.Point == new WorldPosition(3000.5, 850.25, 1500), "an ask round trip");
        Reject(() => Round(new PreviewAsk((PreviewAskKind)9, 1, new WorldPosition(0, 0, 0))), "an unknown ask kind");
        Reject(() => Round(new PreviewAsk(PreviewAskKind.Zones, 1, new WorldPosition(double.NaN, 0, 0))), "a NaN point");
        Reject(() => Round(new PreviewAsk(PreviewAskKind.Zones, 1, new WorldPosition(1e9, 0, 0))), "a point far outside the world");
        var zoneWire = new PreviewZoneWire(1025, new WorldPosition(3800, 832.5, 1434), new Vector3(60), false, 3, new WorldPosition(3800, 832.5, 1434));
        var zones = new PreviewZones(9, new WorldPosition(3790, 830, 1430), false, 5, 16, new Vector3(0, 0.5f, 0), sizes.ToArray(),
            [zoneWire], ["", "", "", "LakeShire"]);
        var back = Round(zones);
        Check(back.Seq == 9 && back.Altars == 5 && back.AltarsAllowed == 16 && back.Zones.Single() == zoneWire && back.BaseNames[3] == "LakeShire" &&
              back.Sizes.SequenceEqual(sizes) && back.Offset == new Vector3(0, 0.5f, 0), "a zones round trip");
        Reject(() => Round(zones with { Sizes = sizes[..4] }), "four sizes: the game has five altar levels");
        Reject(() => Round(zones with { Sizes = [new(40), new(80), new(120), new(160), new(0)] }), "a size of 0");
        Reject(() => Round(zones with { Sizes = [new(40), new(80), new(120), new(160), new(float.PositiveInfinity)] }), "an infinite size");
        Reject(() => Round(zones with { Zones = [zoneWire with { Half = new Vector3(-1) }] }), "a negative zone");
        Reject(() => Round(zones with { Zones = [zoneWire with { Base = 500 }] }), "a base key past the zone count");
        Reject(() => Round(zones with { Zones = Enumerable.Repeat(zoneWire, 129).ToArray() }), "more zones than the server sends");
        Reject(() => Round(zones with { Offset = new Vector3(0, 50, 0) }), "an offset past 20 m");
        Reject(() => Round(zones with { Altars = -5 }), "a negative altar count");
        Check(Round(zones with { Altars = -1, AltarsAllowed = -1 }).Altars == -1, "an unknown count is -1");
        var probe = Round(new PreviewProbe(4, true, new WorldPosition(1, 2, 3), ProbeVerdict.TooFar, 33.5f));
        Check(probe.Seq == 4 && probe.Ground && probe.Verdict == ProbeVerdict.TooFar && probe.Distance == 33.5f, "a probe round trip");
        Reject(() => Round(probe with { Verdict = (ProbeVerdict)9 }), "an unknown verdict");
        Reject(() => Round(probe with { Distance = float.NaN }), "a NaN distance");
        Check(Round(new PreviewHolding(true)).Holding && !Round(new PreviewHolding(false)).Holding, "holding round trips");
        Check(PreviewWire.Cut(" Lake\nShire ") == "Lake Shire" && PreviewWire.Cut(null) == "", "a name on one line, trimmed");
        var longName = new string('é', 100);
        Check(System.Text.Encoding.UTF8.GetByteCount(PreviewWire.Cut(longName)) <= PreviewWire.NameBytes, "a long name is cut to fit");
        var cut = PreviewWire.Cut(string.Concat(Enumerable.Repeat("\U0001F600", 40)));
        Check(cut.Length % 2 == 0 && !char.IsHighSurrogate(cut[^1]) && System.Text.Encoding.UTF8.GetByteCount(cut) == 128,
            "cutting never splits a character in two");

        // ---- the preview's settings: each player's own, never on the window's wire
        var settings = new MoreFlameAltars.Settings();
        Check(settings.PlacementPreview && settings.PreviewOutlines, "the preview and its outlines are on by default");
        Check(settings.TopView == TopViewWay.FaceUp, "the view from above faces the player's way by default (0.5.10)");
        Check(SettingIndex.WireCount == 7 && SettingIndex.Count == 8 && SettingIndex.Paths[SettingIndex.PlaceReach] == "placeReach" &&
              !SettingIndex.Paths.Contains("placementPreview") && !SettingIndex.Paths.Contains("previewOutlines"),
            "the /altars window's messages carry the seven settings of 0.4.x in place, placeReach after them, never the preview's");
        Check(MoreFlameAltarsMod.OnlyPreviewSettings(["placementPreview"]) && MoreFlameAltarsMod.OnlyPreviewSettings(["previewOutlines", "PlacementPreview"]),
            "a change of the preview's switches alone applies nothing of the world's numbers");
        Check(!MoreFlameAltarsMod.OnlyPreviewSettings(["previewOutlines", "altars"]) && !MoreFlameAltarsMod.OnlyPreviewSettings([]),
            "a change with another setting in it (or an empty one) applies as before");
        return n;
    }
}
