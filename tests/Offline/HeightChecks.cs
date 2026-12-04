// SPDX-License-Identifier: MIT
// The pinned altar's height and facing (0.5.7). HadToRegister: an altar placed from the view from above stood on top of
// the ground, and once it was turned 45 degrees, its build area a diamond. Checked here: the default height as the game's
// own cursor sets it (half a metre under the aimed ground), the height control's steps and travel, the four facings along
// the world grid (never a diagonal) and the rotations handed to the game, the words, the pin's state, and the probe's
// height on the wire (after everything a 0.5.6 server reads).
using System.Collections.Concurrent;
using System.Numerics;
using System.Reflection;
using Kiln;
using MoreFlameAltars;

internal static class HeightChecks
{
    public static int Run()
    {
        var n = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("height: " + name);
            n++;
        }
        void Reject(Action decode, string name)
        {
            try { decode(); }
            catch (NetFormatException) { n++; return; }
            throw new Exception("height: " + name);
        }
        static bool Near(double a, double b) => Math.Abs(a - b) < 1e-9;
        static double Step(double sink, int steps) => PreviewGeometry.StepSink(sink, steps);

        // ---- the default: as deep as the game's own cursor puts a Flame Altar
        Check(Near(PreviewGeometry.HandSink, 0.5), "the default height is the item's pivot: half a metre under the aimed ground");
        var fresh = new MoreFlameAltars.Settings();
        Check(Near(fresh.PlaceDepth, PreviewGeometry.HandSink) && fresh.PlaceFacing == AltarFacing.You,
            "a new player's settings: as deep as by hand, facing them");
        var ground = new WorldPosition(3800, 832.25, 1434);
        Check(PreviewGeometry.Sunk(ground, 0.5) == new WorldPosition(3800, 831.75, 1434), "half a metre down: only the height changes");
        Check(PreviewGeometry.Sunk(ground, 0) == ground, "on the ground: the ground itself (what 0.5.0 to 0.5.6 placed)");
        Check(PreviewGeometry.Sunk(ground, -1) == ground with { Y = 833.25 }, "a negative height lifts it above the ground");
        Check(PreviewGeometry.Sunk(ground, double.NaN) == ground with { Y = 831.75 }, "a height that is not a number: as by hand");
        Check(PreviewGeometry.SinkPresets.SequenceEqual([0, 0.5, 1]), "the control's marks: on the ground, as by hand, 1 m down");

        // ---- the steps
        Check(Near(Step(0.5, 1), 0.75) && Near(Step(0.5, -2), 0) && Near(Step(0, -1), -0.25), "a step is a quarter metre, down for positive");
        Check(Near(Step(-1, -1), -1) && Near(Step(2, 1), 2), "the keys stop at 1 m up and 2 m down");
        Check(Near(Step(-0.75, -5), -1) && Near(Step(1.5, 9), 2), "several presses in one tick stop there too");
        Check(Near(Step(3, 1), 3) && Near(Step(3, -1), 2.75) && Near(Step(-2.5, -1), -2.5) && Near(Step(-2.5, 1), -2.25),
            "a height set past the keys' travel in the config stays, and steps back from there");
        Check(Near(Step(0.3, 1), 0.5) && Near(Step(0.3, -1), 0) && Near(Step(0.3, 0), 0.3),
            "an odd height from the config goes on the quarter grid at its first step; no step keeps it");
        Check(Near(Step(double.NaN, 0), 0.5) && Near(Step(double.PositiveInfinity, 1), 0.75), "not a number: steps from the default");
        Check(Step(0.25, -1) == 0 && !double.IsNegative(Step(0.25, -1)), "back on the ground is 0, not -0");
        var sink = PreviewGeometry.HandSink;
        var down = 0;
        while (Step(sink, 1) != sink) { sink = Step(sink, 1); down++; }
        var up = 0;
        while (Step(sink, -1) != sink) { sink = Step(sink, -1); up++; }
        Check(down == 6 && up == 12 && Near(sink, -1), "from the default: six steps down to 2 m, twelve up to 1 m above the ground");

        // ---- the facing: whole quarters along the world grid
        Check(PreviewGeometry.QuarterTowards(0, 1) == 0 && PreviewGeometry.QuarterTowards(1, 0) == 1 &&
              PreviewGeometry.QuarterTowards(0, -1) == 2 && PreviewGeometry.QuarterTowards(-1, 0) == 3, "due north, east, south, west");
        Check(PreviewGeometry.QuarterTowards(0.4, 1) == 0 && PreviewGeometry.QuarterTowards(1, 0.4) == 1 &&
              PreviewGeometry.QuarterTowards(-0.4, -1) == 2 && PreviewGeometry.QuarterTowards(-1, 0.3) == 3, "off the axis: the nearest quarter");
        Check(PreviewGeometry.QuarterTowards(0, 0) == 0 && PreviewGeometry.QuarterTowards(double.NaN, 1) == 0, "no direction: north");
        var square = true;
        for (var deg = 0; deg < 360; deg++)
        {
            var a = deg * Math.PI / 180;
            var dir = Vector3.Transform(Vector3.UnitZ, PreviewGeometry.QuarterRotation(PreviewGeometry.QuarterTowards(Math.Sin(a), Math.Cos(a))));
            square &= Math.Abs(dir.X * dir.Z) < 1e-6 && Math.Abs(dir.Y) < 1e-6;
        }
        Check(square, "a character anywhere around the altar: it faces one of the four directions, never a diagonal");
        (double X, double Z)[] ways = [(0, 1), (1, 0), (0, -1), (-1, 0)];
        for (var q = 0; q < 4; q++)
        {
            var r = PreviewGeometry.QuarterRotation(q);
            var dir = Vector3.Transform(Vector3.UnitZ, r);
            Check(Math.Abs(r.Length() - 1) < 1e-6 && Math.Abs(dir.X - ways[q].X) < 1e-6 && Math.Abs(dir.Z - ways[q].Z) < 1e-6 &&
                  Math.Abs(dir.Y) < 1e-6 && r.X == 0 && r.Z == 0, $"quarter {q}: a unit turn about the vertical, its front to {PreviewGeometry.QuarterName(q)}");
            var same = Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)(q * Math.PI / 2));
            Check(Math.Abs(Math.Abs(Quaternion.Dot(r, same)) - 1) < 1e-6, $"quarter {q}: the turn 0.5.6 gave a character due {PreviewGeometry.QuarterName(q)}");
        }
        Check(PreviewGeometry.QuarterRotation(5) == PreviewGeometry.QuarterRotation(1) && PreviewGeometry.QuarterRotation(-1) == PreviewGeometry.QuarterRotation(3),
            "quarters wrap around");

        // HadToRegister's diamond: 0.5.6 faced the altar freely toward where the player stood
        var altar = new WorldPosition(100, 10, 100);
        var diagonal = new WorldPosition(110, 12, 110);
        var old = Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY,
            (float)Math.Atan2(diagonal.X - altar.X, diagonal.Z - altar.Z)));
        Check(Math.Abs(old.X) > 0.7 && Math.Abs(old.Z) > 0.7, "0.5.6 turned the altar 45 degrees for a character standing diagonally to it");
        var now = Vector3.Transform(Vector3.UnitZ, PreviewGeometry.QuarterRotation(PreviewGeometry.Quarter(AltarFacing.You, altar, diagonal)));
        Check(Math.Abs(now.X * now.Z) < 1e-6, "0.5.7 turns it to the nearest of the four directions: its build area stays a square");

        var south = new WorldPosition(100, 10, 80);
        Check(PreviewGeometry.Quarter(AltarFacing.You, altar, south) == 2, "facing you, the character south of it: south");
        Check(PreviewGeometry.Quarter(AltarFacing.North, altar, south) == 0 && PreviewGeometry.Quarter(AltarFacing.East, altar, south) == 1 &&
              PreviewGeometry.Quarter(AltarFacing.South, altar, diagonal) == 2 && PreviewGeometry.Quarter(AltarFacing.West, altar, diagonal) == 3,
            "a set direction is that direction wherever the character stands");
        Check(PreviewGeometry.Quarter((AltarFacing)9, altar, south) == 2, "an unknown facing: toward the character");
        var f = AltarFacing.You;
        var order = new List<AltarFacing>();
        for (var i = 0; i < 4; i++) order.Add(f = PreviewGeometry.Turn(f, 1, altar, south));
        Check(order.SequenceEqual([AltarFacing.West, AltarFacing.North, AltarFacing.East, AltarFacing.You]),
            "turning right from facing you (south): west, north, east, then facing you again");
        Check(PreviewGeometry.Turn(AltarFacing.You, -1, altar, south) == AltarFacing.East, "turning left from south: east");
        Check(PreviewGeometry.Turn(AltarFacing.North, 0, altar, south) == AltarFacing.North &&
              PreviewGeometry.Turn(AltarFacing.North, 4, altar, south) == AltarFacing.North, "no turn, or a whole one: the same way");
        Check(PreviewGeometry.Turn(AltarFacing.North, -5, altar, south) == AltarFacing.West, "five quarters left from north: west");
        Check(PreviewGeometry.Turn((AltarFacing)9, 1, altar, south) == AltarFacing.West, "an unknown facing turns from facing you");

        // ---- the words
        Check(PreviewGeometry.SinkWords(0) == "On the ground" && PreviewGeometry.SinkWords(0.5) == "Half a metre down (as by hand)" &&
              PreviewGeometry.SinkWords(1) == "1 m down" && PreviewGeometry.SinkWords(0.75) == "0.75 m down" &&
              PreviewGeometry.SinkWords(-0.5) == "0.5 m up" && PreviewGeometry.SinkWords(double.NaN) == "Half a metre down (as by hand)",
            "the height in words");
        Check(PreviewGeometry.FacingWords(AltarFacing.You, 2) == "Facing you (south)" && PreviewGeometry.FacingWords(AltarFacing.East, 1) == "Facing east",
            "the facing in words");
        Check(PreviewGeometry.QuarterName(-1) == "west" && PreviewGeometry.QuarterName(5) == "east", "quarter names wrap around");

        // ---- the pin
        var view = new PinView(ground, PreviewGeometry.GameSizes);
        Check(Near(view.Sink, 0.5) && view.Facing == AltarFacing.You && view.PlaceAt == ground with { Y = ground.Y - 0.5 },
            "a new pin: half a metre down, facing you");
        var rev = view.AimRevision;
        view.SetAim(0, AltarFacing.North);
        Check(view.Sink == 0 && view.Facing == AltarFacing.North && view.AimRevision == rev + 1 && view.PlaceAt == ground,
            "the player's last choice: on the ground, north");
        view.SetAim(0, AltarFacing.North);
        Check(view.AimRevision == rev + 1, "the same choice again changes nothing");
        view.SetAim(double.NaN, (AltarFacing)9);
        Check(Near(view.Sink, 0.5) && view.Facing == AltarFacing.You, "a choice the pin can't use: as by hand, facing you");
        var moves = view.MoveRevision;
        Check(view.StepSink(2) && Near(view.Sink, 1) && Near(view.PlaceAt.Y, ground.Y - 1) && view.AimRevision == rev + 3,
            "two steps down: 1 m under the ground, and the server is asked again");
        Check(!view.StepSink(0), "no step: no change");
        while (view.StepSink(1)) { }
        Check(Near(view.Sink, 2) && !view.StepSink(1), "at the end of the travel a step changes nothing");
        Check(view.MoveRevision == moves && view.Pin == ground && view.HeightKnown, "the height never moves the pin nor makes its ground unknown");
        var southOfPin = new WorldPosition(ground.X, ground.Y, ground.Z - 10);
        Check(view.Quarter(southOfPin) == 2, "facing you, the character south: south");
        Check(view.Turn(1, southOfPin) && view.Facing == AltarFacing.West && view.Quarter(southOfPin) == 3, "turned right from south: west");
        Check(view.Turn(-1, southOfPin) && view.Facing == AltarFacing.You, "turned back: facing you again");
        Check(!view.Turn(0, southOfPin) && !view.Turn(4, southOfPin), "no turn, or a whole one: no change");
        Check(view.Move(1, 0, 3), "the pin moves 3 m east");
        view.SetGround(new WorldPosition(ground.X + 3, 840, ground.Z));
        Check(Near(view.PlaceAt.Y, 838), "on the moved pin's new ground the altar goes as deep under it");
        view.Turn(1, southOfPin);
        view.Reset();
        Check(Near(view.Sink, 2) && view.Facing == AltarFacing.West && view.PlaceAt == ground with { Y = ground.Y - 2 },
            "the reset puts it back where it was pinned and keeps the height and facing chosen");

        // ---- the probe's height on the wire
        T Round<T>(T m) where T : INetMessage<T>
        {
            var w = new NetWriter();
            m.Encode(w);
            var r = new NetReader(w.WrittenSpan);
            return T.Decode(ref r);
        }
        byte[] Bytes(PreviewAsk m)
        {
            var w = new NetWriter();
            m.Encode(w);
            return w.WrittenSpan.ToArray();
        }
        var at = new WorldPosition(3000.5, 850.25, 1500);
        var ask = Round(new PreviewAsk(PreviewAskKind.Probe, 7, at, 0.5f));
        Check(ask.Kind == PreviewAskKind.Probe && ask.Seq == 7 && ask.Point == at && ask.Sink == 0.5f, "a probe with its height round trips");
        var plain = Bytes(new PreviewAsk(PreviewAskKind.Probe, 7, at));
        var deep = Bytes(new PreviewAsk(PreviewAskKind.Probe, 7, at, 0.75f));
        Check(plain.Length == 1 + 4 + 24, "a probe on the ground is the 0.5.6 ask, byte for byte");
        Check(deep.Length == plain.Length + 4 && deep.AsSpan(0, plain.Length).SequenceEqual(plain),
            "the height comes after everything a 0.5.6 server reads (it reads the rest as before)");
        Check(Bytes(new PreviewAsk(PreviewAskKind.Zones, 1, at, 0.5f)).Length == 29 && Round(new PreviewAsk(PreviewAskKind.Zones, 1, at, 0.5f)).Sink == 0,
            "a zones ask carries no height");
        Check(Round(new PreviewAsk(PreviewAskKind.Probe, 7, at)).Sink == 0, "a probe from a client before 0.5.7: at the ground, where it placed");
        // kiln.net pads the whole frame to 4 bytes (8-byte data header): a 29-byte ask has three zero bytes after it.
        // Zones never carry a height; neither do 0.5.6 probes or a 0.5.7 probe set to ground level.
        foreach (var kind in new[] { PreviewAskKind.Zones, PreviewAskKind.Probe })
        foreach (var depth in new[] { 0f, 0.5f, -1f, 40f })
        {
            var message = new PreviewAsk(kind, 7, at, depth);
            var bytes = Bytes(message);
            Array.Resize(ref bytes, (bytes.Length + 3) & ~3);
            var reader = new NetReader(bytes);
            var decoded = PreviewAsk.Decode(ref reader);
            Check(decoded == message with { Sink = kind == PreviewAskKind.Probe ? depth : 0 },
                $"a game-transport-padded {kind} ask at depth {depth} decodes");
        }
        foreach (var length in new[] { 1, 2, 3 })
        {
            var truncated = plain.Concat(Enumerable.Repeat((byte)1, length)).ToArray();
            Reject(() =>
            {
                var reader = new NetReader(truncated);
                PreviewAsk.Decode(ref reader);
            }, "nonzero truncated height bytes are not transport padding");
        }
        // The published 0.5.6 decoder reads only the original fields, leaving the appended height alone.
        var oldReader = new NetReader(deep);
        Check(oldReader.Byte() == (byte)PreviewAskKind.Probe && oldReader.UInt32() == 7 && oldReader.Position3() == at &&
              oldReader.Remaining == sizeof(float), "a 0.5.6 server reads the original ask and ignores the new height");
        Check(Round(new PreviewAsk(PreviewAskKind.Probe, 7, at, -1f)).Sink == -1f && Round(new PreviewAsk(PreviewAskKind.Probe, 7, at, 40f)).Sink == 40f,
            "any height that keeps the altar in the world goes through: the game's server judges the spot");
        Reject(() => Round(new PreviewAsk(PreviewAskKind.Probe, 7, at, float.NaN)), "a height that is not a number");
        Reject(() => Round(new PreviewAsk(PreviewAskKind.Probe, 7, at, float.PositiveInfinity)), "an infinite height");
        Reject(() => Round(new PreviewAsk(PreviewAskKind.Probe, 7, at with { Y = 9990 }, -20f)), "a height that lifts the altar out of the world");
        Reject(() => Round(new PreviewAsk(PreviewAskKind.Probe, 7, at with { Y = -4990 }, 20f)), "a depth that sinks it out of the world");
        Check(PreviewGeometry.SinkValid(2, at) && !PreviewGeometry.SinkValid(double.NaN, at) && !PreviewGeometry.SinkValid(1e6, at),
            "a valid height: a number that keeps the altar in the world");

        // the server's reach is to where the altar goes: 7.4 m to the ground can be past 7.5 m to an altar 2 m under it
        var me = new WorldPosition(0, 10, 0);
        var spot = new WorldPosition(0, 10, 7.4);
        Check(PreviewGeometry.Judge(true, me.DistanceTo(spot), -1, -1, 8) == ProbeVerdict.Valid &&
              PreviewGeometry.Judge(true, me.DistanceTo(PreviewGeometry.Sunk(spot, 2)), -1, -1, 8) == ProbeVerdict.TooFar,
            "the reach is judged to the altar, under the ground");
        // ---- changing the height invalidates the previous reach verdict, including an answer already on the way
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(MoreFlameAltarsMod);
        var mod = new MoreFlameAltarsMod();
        void Set(string name, object value) => type.GetField(name, hidden)!.SetValue(mod, value);
        object? Get(string name) => type.GetField(name, hidden)!.GetValue(mod);
        var keysType = type.GetNestedType("PvKeys", BindingFlags.NonPublic)!;
        var keys = Activator.CreateInstance(keysType, true)!;
        var keyCtor = typeof(KeyBinding).GetConstructors(hidden).Single();
        foreach (var field in keysType.GetFields(BindingFlags.Public | BindingFlags.Instance))
            field.SetValue(keys, keyCtor.Invoke(["height." + field.Name, KeyChord.None, null, field.Name, "height", null]));
        var raise = (KeyBinding)keysType.GetField("Raise")!.GetValue(keys)!;
        typeof(KeyBinding).GetField("_presses", hidden)!.SetValue(raise, 6);
        var changing = new PinView(spot, PreviewGeometry.GameSizes);
        changing.SetAim(2, AltarFacing.You);
        Set("_pvKeys", keys);
        Set("_pvScreen", ScreenKind.InGame);
        Set("_pin", changing);
        Set("_pvCamFailed", true); // no camera service in this offline run
        Set("_pvProbeNext", long.MaxValue); // no new network ask until the test lets one through
        Set("_pvSeq", 8u);
        Set("_pvProbeSeq", 8u);
        var tooDeep = new PreviewProbe(7, true, spot, ProbeVerdict.TooFar, (float)me.DistanceTo(changing.PlaceAt), 8);
        Set("_pvProbe", tooDeep);
        ((ConcurrentQueue<PreviewProbe>)Get("_pvProbes")!).Enqueue(tooDeep with { Seq = 8 });
        type.GetMethod("PinnedStep", hidden)!.Invoke(mod, [100L, 0.0]);
        Check(changing.Sink == 0.5 && PreviewGeometry.Judge(true, me.DistanceTo(changing.PlaceAt), -1, -1, 8) == ProbeVerdict.Valid,
            "raising the altar puts the final spot back within reach");
        Check(Get("_pvProbe") is null, "the old too-far verdict and its late answer cannot block the newly reachable height");
        Set("_pvProbeSeq", 9u);
        ((ConcurrentQueue<PreviewProbe>)Get("_pvProbes")!).Enqueue(tooDeep with { Seq = 9, Verdict = ProbeVerdict.Valid,
            Distance = (float)me.DistanceTo(changing.PlaceAt) });
        type.GetMethod("PinnedStep", hidden)!.Invoke(mod, [200L, 0.0]);
        Check(Get("_pvProbe") is PreviewProbe { Seq: 9, Verdict: ProbeVerdict.Valid }, "a new height's answer is accepted");
        return n;
    }
}
