// SPDX-License-Identifier: MIT
// 0.5.10, HadToRegister's two reports on 0.5.9 (12-10):
// 1. F5 at a placed altar never opened its build area in a world he hosts: the crosshair lands on the altar's part
//    (object 41239), not on the altar's own id (41238), and a host took only the altar's own id.
// 2. In the view from above, the mouse moved the altar the opposite way: the view had north up, while the mouse turns
//    the character's own camera (and the game's altar under its aim). The view now keeps the way the player looked up.
// The projection is Kiln's own (CameraPose.LookAt and CameraVisualSnapshot.Project), the one the drawing uses.
using System.Numerics;
using Kiln;
using MoreFlameAltars;

internal static class F5MouseChecks
{
    public static int Run()
    {
        var failures = new List<string>();
        var n = 0;
        void Check(bool ok, string what) { if (ok) n++; else failures.Add(what); }

        // ---------------------------------------------------------------- 1. the gate at a placed altar, in a hosted world
        var foot = new WorldPosition(5376.33, 846.61, 3163.58);
        var altar = new PreviewZone(41238, ZoneBox.Around(foot, PreviewGeometry.GameSizes[0]), false, 0, foot, 1);
        var part = new CrosshairHit { IsHit = true, Position = new WorldPosition(foot.X + 0.3, foot.Y + 1.2, foot.Z), Entity = new EntityId(41239),
            Distance = 6, Sequence = 1 };
        Check(PreviewGeometry.InspectTarget([altar], part, hosting: true) == altar,
            "a host's hit on the altar's part (41239 beside 41238) is the altar (0.5.6-0.5.9 refused it)");
        Check(PreviewGeometry.InspectMiss([altar], false, part, true).Contains("on a Flame Altar now"),
            "the refusal reason no longer blames the altar's part");
        Check(PreviewGeometry.PickEntity([altar], part, true) == 0, "an id no altar has: the place decides");
        Check(PreviewGeometry.PickEntity([altar], part with { Entity = new EntityId(41238) }, true) == 41238, "the altar's own id is kept");
        Check(PreviewGeometry.PickEntity([altar], part with { Entity = new EntityId(41238) }, false) == 0, "a joined game never uses ids");
        Check(PreviewGeometry.InspectTarget([altar], part with { Entity = new EntityId(41238) }, true) == altar, "the altar's own id still works");
        var far = altar with { Altar = 50000, AltarAt = new WorldPosition(foot.X + 60, foot.Y, foot.Z) };
        Check(PreviewGeometry.InspectTarget([altar, far], part with { Entity = new EntityId(50000) }, true) is null,
            "a host's hit naming another altar's own id must be at that altar");
        Check(PreviewGeometry.InspectTarget([altar], part with { Position = new WorldPosition(foot.X + 3.2, foot.Y + 1, foot.Z) }, true) is null,
            "a host's hit on another object 3.2 m away is not the altar");
        Check(PreviewGeometry.InspectTarget([altar], part with { Entity = default }, true) is null, "the ground beside it is not the altar");
        var away = PreviewGeometry.InspectMiss([altar, far], false, part with { Entity = new EntityId(50000) }, true);
        Check(away.Contains("Flame Altar 50000") && away.Contains("59.7 m from that altar's foot") && away.Contains("0.3 m from Flame Altar 41238"),
            "kiln.log names the altar the id says, how far its foot is, and the altar the point is at");
        // another player's altar: the server's zones are every altar near, whoever placed it; a host now opens it as a
        // joined game always did (by place), and its own id works too
        var theirs = altar with { Altar = 61000, AltarAt = new WorldPosition(foot.X + 200, foot.Y, foot.Z) };
        var theirPart = part with { Position = new WorldPosition(theirs.AltarAt.X - 0.4, foot.Y + 1, foot.Z), Entity = new EntityId(61001) };
        Check(PreviewGeometry.InspectTarget([altar, theirs], theirPart, true) == theirs &&
              PreviewGeometry.InspectTarget([altar, theirs], theirPart, false) == theirs &&
              PreviewGeometry.InspectTarget([altar, theirs], theirPart with { Entity = new EntityId(61000) }, true) == theirs,
            "another player's altar opens the same way on a host as joined");
        // exactly between two altars: a part's id names neither, so the place cannot pick (host and joined alike); an
        // altar's own id still can
        var mid = part with { Position = new WorldPosition(foot.X + 0.3, foot.Y + 1, foot.Z) };
        var twinAt = altar with { Altar = 41300, AltarAt = new WorldPosition(foot.X + 0.6, foot.Y, foot.Z) };
        Check(PreviewGeometry.InspectTarget([altar, twinAt], mid, false) is null, "a joined game's hit exactly between two altars is ambiguous");
        Check(PreviewGeometry.InspectTarget([altar, twinAt], mid with { Entity = new EntityId(41300) }, true) == twinAt,
            "a host's hit on one of two equidistant altars' own ids picks that one");
        Check(PreviewGeometry.InspectMiss([altar, twinAt], false, mid, true).Contains("two Flame Altars are as near"),
            "kiln.log says why a tie opens nothing");
        var twin = altar with { Altar = 41300, AltarAt = new WorldPosition(foot.X + 0.6, foot.Y, foot.Z) };
        Check(PreviewGeometry.InspectTarget([altar, twin], part, true) is null, "a host's part between two equidistant altars is ambiguous");
        // the whole gate, as the tick reads it: in play, idle, nothing open, and now an altar under the crosshair
        var look = PreviewGeometry.InspectTarget([altar], part, true);
        var live = MoreFlameAltarsMod.InspectKeysLive(ScreenKind.InGame, false, true) && look is not null;
        Check(live, "the pin key is live at HadToRegister's altar in a world he hosts");

        // the hint on the screen when a press opens nothing near an altar
        Check(PreviewGeometry.NearestAltar(null, foot) is null && PreviewGeometry.NearestAltar([], foot) is null, "no altars known: no distance");
        Check(Math.Abs(PreviewGeometry.NearestAltar([altar, far], new WorldPosition(foot.X + 4, foot.Y, foot.Z))!.Value - 4) < 1e-9,
            "the nearest altar's horizontal distance");
        Check(PreviewGeometry.PinHint(null, null, false, "F5") is null, "no altar near: nothing on the screen");
        Check(PreviewGeometry.PinHint(PreviewGeometry.PinHintMetres + 0.1, null, false, "F5") is null, "too far from any altar: nothing on the screen");
        var aim = PreviewGeometry.PinHint(3, null, false, "F5");
        Check(aim is not null && aim.Contains("Flame Altar itself") && aim.Contains("F5"), "near an altar, missed: aim at the altar");
        var combat = PreviewGeometry.PinHint(3, "your character is not idle (InCombat)", false, "F5");
        Check(combat is not null && combat.Contains("combat") && !combat.Contains("standing still"),
            "near an altar in combat: says why (moving is fine: the gate is combat's states only)");
        Check(PreviewGeometry.PinHint(3, "your character is not idle (InCombat)", true, "RS") is null,
            "the controller's right-stick click in combat is the game's lock-on: no hint");
        Check(PreviewGeometry.PinHint(3, null, true, "RS") is { } padAim && padAim.Contains("RS"), "a controller press names its key");
        Check(PreviewGeometry.PinHint(3, null, false, "") is { } noKey && !noKey.Contains("press  again"), "no key name: no empty words");

        // the hint is rate-limited past its own time on the screen: pressing again and again never stacks toasts
        long hintAt = 0;
        Check(MoreFlameAltarsMod.PinHintDue(ref hintAt, 10_000) && !MoreFlameAltarsMod.PinHintDue(ref hintAt, 10_500) &&
              !MoreFlameAltarsMod.PinHintDue(ref hintAt, 10_000 + MoreFlameAltarsMod.PinHintMs - 1) &&
              MoreFlameAltarsMod.PinHintDue(ref hintAt, 10_000 + MoreFlameAltarsMod.PinHintMs),
            "one hint in 8 s");
        Check(MoreFlameAltarsMod.PinHintMs > MoreFlameAltarsMod.PinHintToastSeconds * 1000L, "a hint is gone before the next may come");
        Check(MoreFlameAltarsMod.InspectBusy(_ => true)!.StartsWith(MoreFlameAltarsMod.NotIdle, StringComparison.Ordinal) &&
              MoreFlameAltarsMod.InspectBusy(_ => null)!.StartsWith(MoreFlameAltarsMod.NotIdle, StringComparison.Ordinal),
            "a reading of the character's state (known or unknown states) is what the combat hint answers");

        // ---------------------------------------------------------------- 2. the mouse and the keys in the view from above
        var face = TopViewWay.FaceUp;
        Check(PreviewGeometry.TopViewUp(face, new Vector3(0, -1, 0), Vector3.UnitX) is var down && Math.Abs(down.X - 1) < 1e-6 && Math.Abs(down.Z) < 1e-6,
            "looking straight down: the camera's own way up says the way ahead");
        Check(PreviewGeometry.TopViewUp(face, new Vector3(0, 1, 0), Vector3.UnitX) is var up && Math.Abs(up.X + 1) < 1e-6,
            "looking straight up: the camera's way down is ahead");
        Check(PreviewGeometry.TopViewUp(face, new Vector3(float.NaN, 0, 0), new Vector3(float.NaN, 0, 0)) == Vector3.UnitZ, "nothing known: north up");
        Check(PreviewGeometry.TopViewUp(TopViewWay.NorthUp, -Vector3.UnitZ, Vector3.UnitY) == Vector3.UnitZ, "the topView setting NorthUp: north up, as 0.5.9");
        // a camera already looking straight down (the view from above, still blending out) keeps its way up
        var downPose = CameraPose.LookAt(new WorldPosition(0, 100, 0), new WorldPosition(0, 0, 0), -Vector3.UnitX);
        var downCam = new RenderCamera(downPose.Position, downPose.Rotation, 1);
        Check(Vector3.Distance(PreviewGeometry.TopViewUp(face, downCam.Forward, downCam.Up), -Vector3.UnitX) < 1e-3f,
            "a camera looking straight down gives its own way up, not a heading of noise");
        Check(Math.Abs(PreviewGeometry.TurnSpread(Vector3.UnitZ) - 1) < 1e-9 && Math.Abs(PreviewGeometry.TurnSpread(Vector3.UnitX) - 1) < 1e-9,
            "a quarter turn: a square stays as wide");
        Check(Math.Abs(PreviewGeometry.TurnSpread(Vector3.Normalize(new Vector3(1, 0, 1))) - Math.Sqrt(2)) < 1e-6, "45 degrees: a square's diagonal");

        var origin = new WorldPosition(1000, 50, -2000);
        var size = new Vector2(1920, 1080);
        foreach (var heading in new[] { 0.0, 90, 180, 270, 33, 213.5, 359 })
        {
            var h = heading * Math.PI / 180;
            var flat = new Vector3((float)Math.Sin(h), 0, (float)Math.Cos(h));
            var forward = Vector3.Normalize(flat + new Vector3(0, -0.35f, 0));  // the game's camera looks a little down
            var view = new PinView(origin, PreviewGeometry.GameSizes);
            var camUp = Vector3.Normalize(Vector3.Cross(Vector3.Cross(forward, Vector3.UnitY), forward));
            if (camUp.Y < 0) camUp = -camUp;
            view.SetUp(PreviewGeometry.TopViewUp(face, forward, camUp));
            Check(Vector3.Distance(view.Up, flat) < 1e-4f, $"{heading}: the view's way up is the way the player looked");
            var snap = Snapshot(view.Camera, view.Target, view.Up);
            Vector2 Px(WorldPosition p) => snap.Project(p, Vector2.Zero, size).Pixel ?? new Vector2(float.NaN);
            // the character stands 10 m behind the spot; its camera's aim is on the ground ahead of it
            var me = new WorldPosition(origin.X - 10 * flat.X, origin.Y, origin.Z - 10 * flat.Z);
            WorldPosition Aim(double yawDegrees, double metres)
            {
                var a = (heading + yawDegrees) * Math.PI / 180;  // a heading grows clockwise seen from above: east of north
                return new WorldPosition(me.X + metres * Math.Sin(a), me.Y, me.Z + metres * Math.Cos(a));
            }
            var at = Px(Aim(0, 10));
            Check(Vector2.Distance(at, size / 2) < 1, $"{heading}: the aim starts in the middle of the view");
            var mouseLeft = Px(Aim(-3, 10)) - at;    // the mouse to the left turns the camera left
            var mouseRight = Px(Aim(3, 10)) - at;
            var mouseUp = Px(Aim(0, 11)) - at;       // the mouse forward lifts the camera: its aim lands farther ahead
            Check(Left(mouseLeft) && Left(-mouseRight), $"{heading}: the mouse to the left moves the altar left on the screen, right right");
            Check(Up(mouseUp), $"{heading}: the mouse forward moves the altar up the screen");

            // the move and pan keys: from where a metre east and north land, as the drawing measures them
            var o = Px(origin);
            var east = Px(new WorldPosition(origin.X + 1, origin.Y, origin.Z)) - o;
            var north = Px(new WorldPosition(origin.X, origin.Y, origin.Z + 1)) - o;
            var (fallE, fallN) = PreviewGeometry.ScreenAxes(view.Up);
            Check(Vector2.Dot(Vector2.Normalize(east), fallE) > 0.999f && Vector2.Dot(Vector2.Normalize(north), fallN) > 0.999f,
                $"{heading}: the keys' directions before the first frame match the view");
            Vector2 Key(Vector2 want)
            {
                var (dx, dz) = PreviewGeometry.ScreenToWorld(east, north, want);
                return Px(new WorldPosition(origin.X + dx, origin.Y, origin.Z + dz)) - o;
            }
            Check(Left(Key(new Vector2(-1, 0))) && Up(Key(new Vector2(0, -1))), $"{heading}: the Left and Up keys move left and up");
            Check(Vector2.Dot(Vector2.Normalize(Key(new Vector2(-1, 0))), Vector2.Normalize(mouseLeft)) > 0.95f,
                $"{heading}: the mouse to the left and the Left key move the same way");
            Check(Vector2.Dot(Vector2.Normalize(Key(new Vector2(0, -1))), Vector2.Normalize(mouseUp)) > 0.99f,
                $"{heading}: the mouse forward and the Up key move the same way");
            // what 0.5.9 did (north up): the mouse matched only for a player looking north
            if (heading == 180)
            {
                var old = Snapshot(view.Camera, view.Target, Vector3.UnitZ);
                var oldAt = old.Project(Aim(0, 10), Vector2.Zero, size).Pixel!.Value;
                var oldLeft = old.Project(Aim(-3, 10), Vector2.Zero, size).Pixel!.Value - oldAt;
                var oldUp = old.Project(Aim(0, 11), Vector2.Zero, size).Pixel!.Value - oldAt;
                Check(Left(-oldLeft) && Up(-oldUp), "0.5.9's north-up view, looking south: the mouse moved it the opposite way (the report)");
            }
        }

        // the zoom fits a level's area turned 45 degrees (its corners reach out)
        var straight = new PinView(origin, PreviewGeometry.GameSizes);
        var turned = new PinView(origin, PreviewGeometry.GameSizes);
        var revision = turned.CameraRevision;
        turned.SetUp(Vector3.Normalize(new Vector3(1, 0, 1)));
        Check(turned.CameraRevision != revision, "a new way up asks for a new camera");
        Check(turned.Height > straight.Height * 1.3 && turned.ZoomLevel == 1, "turned 45 degrees, the first level's area still fits");
        var quarter = new PinView(origin, PreviewGeometry.GameSizes);
        quarter.SetUp(-Vector3.UnitX);
        Check(Math.Abs(quarter.Height - straight.Height) < 1e-9, "a quarter turn keeps the zoom");
        var wheeled = new PinView(origin, PreviewGeometry.GameSizes);
        wheeled.Wheel(-2);
        var wheeledHeight = wheeled.Height;
        wheeled.SetUp(Vector3.Normalize(new Vector3(1, 0, 1)));
        Check(wheeled.ZoomLevel == 0 && Math.Abs(wheeled.Height - wheeledHeight) < 1e-9, "a wheel zoom is kept when the way up changes");
        var same = new PinView(origin, PreviewGeometry.GameSizes);
        var sameRev = same.CameraRevision;
        same.SetUp(new Vector3(0, 5, 2));
        Check(same.CameraRevision == sameRev && same.Up == Vector3.UnitZ, "north again (any length, y ignored) changes nothing");
        // each level's area is fitted turned: the top level fits too, and the wheel's farthest still shows it
        var top = new PinView(origin, PreviewGeometry.GameSizes);
        top.SetUp(Vector3.Normalize(new Vector3(1, 0, 1)));
        top.Step(PreviewGeometry.Levels, absolute: true);
        var topStraight = new PinView(origin, PreviewGeometry.GameSizes);
        topStraight.Step(PreviewGeometry.Levels, absolute: true);
        Check(top.Height > topStraight.Height * 1.3 && top.Height < PreviewGeometry.MaxHeight,
            "turned 45 degrees, the top level's area fits with its corners in");

        // the level labels: the corner at the screen's top right, a turned square's top corner when two tie
        Check(PreviewGeometry.TopRightCorner([new(100, 100), new(300, 100), new(300, 300), new(100, 300)], out var tr) && tr == new Vector2(300, 100),
            "north up: the north-east corner, as 0.5.9");
        Check(PreviewGeometry.TopRightCorner([new(200, 59), new(341, 200.3f), new(200, 341), new(59, 200)], out var tie) && tie == new Vector2(200, 59),
            "turned 45 degrees: the top corner, not a jump between two");
        Check(!PreviewGeometry.TopRightCorner([], out _) && !PreviewGeometry.TopRightCorner([new(float.NaN, 1)], out _), "no corner on the screen: no label");

        if (failures.Count > 0) throw new Exception(string.Join("; ", failures));
        return n;

        static bool Left(Vector2 d) => d.X < 0 && Math.Abs(d.X) > 3 * Math.Abs(d.Y);
        static bool Up(Vector2 d) => d.Y < 0 && Math.Abs(d.Y) > 3 * Math.Abs(d.X);
        static CameraVisualSnapshot Snapshot(WorldPosition camera, WorldPosition target, Vector3 up) =>
            new(CameraPose.LookAt(camera, target, up), 60, 16 / 9f, 0.1f, 5000, 1, 0, 1, TimeSpan.Zero);
    }
}
