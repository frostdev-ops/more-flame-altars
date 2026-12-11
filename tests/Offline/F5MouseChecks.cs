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
        Check(combat is not null && combat.Contains("combat"), "near an altar in combat: says why");
        Check(PreviewGeometry.PinHint(3, "your character is not idle (InCombat)", true, "RS") is null,
            "the controller's right-stick click in combat is the game's lock-on: no hint");
        Check(PreviewGeometry.PinHint(3, null, true, "RS") is { } padAim && padAim.Contains("RS"), "a controller press names its key");
        Check(PreviewGeometry.PinHint(3, null, false, "") is { } noKey && !noKey.Contains("press  again"), "no key name: no empty words");

        // ---------------------------------------------------------------- 2. the mouse and the keys in the view from above
        Check(PreviewGeometry.TopViewUp(new Vector3(0, -1, 0), 90) is var down && Math.Abs(down.X - 1) < 1e-6 && Math.Abs(down.Z) < 1e-6,
            "looking straight down: the heading says the way");
        Check(PreviewGeometry.TopViewUp(new Vector3(float.NaN, 0, 0), double.NaN) == Vector3.UnitZ, "nothing known: north up");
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
            view.SetUp(PreviewGeometry.TopViewUp(forward, heading));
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

        if (failures.Count > 0) throw new Exception(string.Join("; ", failures));
        return n;

        static bool Left(Vector2 d) => d.X < 0 && Math.Abs(d.X) > 3 * Math.Abs(d.Y);
        static bool Up(Vector2 d) => d.Y < 0 && Math.Abs(d.Y) > 3 * Math.Abs(d.X);
        static CameraVisualSnapshot Snapshot(WorldPosition camera, WorldPosition target, Vector3 up) =>
            new(CameraPose.LookAt(camera, target, up), 60, 16 / 9f, 0.1f, 5000, 1, 0, 1, TimeSpan.Zero);
    }
}
