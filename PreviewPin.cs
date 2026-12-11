// SPDX-License-Identifier: MIT
// The pinned altar and the top-down inspection view, as numbers: where the proposed altar stands (moved within a bound of
// where it was pinned, its height from the server's ground answer), where the camera looks (over where it was pinned,
// panned within the largest upgrade's area: moving the altar never moves the camera) and how high it sits (zoom steps
// fitted to each altar level's area, or the wheel), and how deep and which way the altar goes. No game calls:
// PreviewClient.cs turns this into a camera request and drawing; tests/Offline/PreviewChecks.cs checks it.
using System.Numerics;
using Kiln;

namespace MoreFlameAltars;

internal sealed class PinView
{
    /// <summary>Where the altar was pinned (the ghost under the crosshair at the pin key's press).</summary>
    public WorldPosition Origin { get; }

    /// <summary>Full build-zone sizes at altar levels 1 to 5 (the server's table).</summary>
    public IReadOnlyList<Vector3> Sizes { get; }

    /// <summary>The proposed altar: x and z as moved, y the last ground the server found there.</summary>
    public WorldPosition Pin { get; private set; }

    /// <summary>Where the pin's height was found: where it was pinned (the crosshair's hit), else the server's last ground
    /// answer.</summary>
    public WorldPosition HeightFrom { get; private set; }

    /// <summary>The pin's height is its own spot's (within 25 cm): it may be placed there. Moved from where its height was
    /// found, the height is a guess until the server's ground answer for the new spot.</summary>
    public bool HeightKnown => PreviewGeometry.Horizontal(HeightFrom, Pin) <= 0.25;

    /// <summary>The camera's target offset from the pin, metres east and north.</summary>
    public double PanX { get; private set; }

    public double PanZ { get; private set; }

    /// <summary>The camera's height above its target.</summary>
    public double Height { get; private set; }

    /// <summary>The altar level whose area the zoom fits now (1 to 5), 0 after a wheel zoom.</summary>
    public int ZoomLevel { get; private set; }

    /// <summary>The way that is up on the screen (x east, z north): the game camera's way when the view opened
    /// (<see cref="PreviewGeometry.TopViewUp"/>), north until <see cref="SetUp"/> says.</summary>
    public Vector3 Up { get; private set; } = Vector3.UnitZ;

    /// <summary>Bumped at every change of the camera (pan, zoom, lens, the way up).</summary>
    public int CameraRevision { get; private set; }

    /// <summary>Bumped when the pin's x or z changed: the server is asked for the ground there.</summary>
    public int MoveRevision { get; private set; }

    /// <summary>How far under the ground the altar goes, metres (negative: above it). Starts as the player's last choice;
    /// <see cref="PreviewGeometry.HandSink"/> is where the game's own cursor puts it.</summary>
    public double Sink { get; private set; } = PreviewGeometry.HandSink;

    /// <summary>Which way the altar faces: toward the character along the grid, or a set direction.</summary>
    public AltarFacing Facing { get; private set; }

    /// <summary>Bumped when the height or the facing changed: the server is asked again (its reach is to the altar).</summary>
    public int AimRevision { get; private set; }

    private double _fov = 60, _aspect = 16 / 9.0;

    public PinView(WorldPosition origin, IReadOnlyList<Vector3> sizes)
    {
        Origin = origin;
        Pin = HeightFrom = origin;
        Sizes = sizes.Count >= PreviewGeometry.Levels ? sizes : PreviewGeometry.GameSizes;
        Step(1, absolute: true);
    }

    /// <summary>The lens the view is fitted for; a change keeps the zoom step and refits it.</summary>
    public void SetLens(double fovDegrees, double aspect)
    {
        if (!double.IsFinite(fovDegrees) || !double.IsFinite(aspect) || fovDegrees <= 1 || aspect <= 0) return;
        if (Math.Abs(fovDegrees - _fov) < 0.5 && Math.Abs(aspect - _aspect) < 0.01) return;
        (_fov, _aspect) = (fovDegrees, aspect);
        if (ZoomLevel > 0) Step(ZoomLevel, absolute: true);
    }

    public double Side(int level) => Math.Max(Sizes[Math.Clamp(level, 1, PreviewGeometry.Levels) - 1].X,
        Sizes[Math.Clamp(level, 1, PreviewGeometry.Levels) - 1].Z);

    /// <summary>The width a level's area takes on the screen turned to <see cref="Up"/>: what the zoom fits.</summary>
    private double FitSide(int level) => Side(level) * PreviewGeometry.TurnSpread(Up);

    /// <summary>The way up on the screen (y ignored; north when it has no length); a change keeps the zoom step and refits it.</summary>
    public void SetUp(Vector3 up)
    {
        var flat = new Vector2(up.X, up.Z);
        var u = float.IsFinite(flat.X) && float.IsFinite(flat.Y) && flat.Length() > 1e-4f ? Vector2.Normalize(flat) : Vector2.UnitY;
        var next = new Vector3(u.X, 0, u.Y);
        if (Vector3.DistanceSquared(next, Up) < 1e-10f) return;
        Up = next;
        if (ZoomLevel > 0) Step(ZoomLevel, absolute: true);
        else CameraRevision++;
    }

    /// <summary>Zoom to the next (<paramref name="delta"/> 1) or previous (-1) altar level's area; with
    /// <paramref name="absolute"/>, to that level.</summary>
    public void Step(int delta, bool absolute = false)
    {
        var from = ZoomLevel > 0 ? ZoomLevel : LevelForHeight();
        var level = Math.Clamp(absolute ? delta : from + delta, 1, PreviewGeometry.Levels);
        ZoomLevel = level;
        Height = PreviewGeometry.FitHeight(FitSide(level), _fov, _aspect);
        CameraRevision++;
    }

    /// <summary>The wheel: <paramref name="notches"/> in (positive) or out (negative).</summary>
    public void Wheel(int notches)
    {
        if (notches == 0) return;
        var h = Height * Math.Pow(PreviewGeometry.WheelStep, notches);
        var max = PreviewGeometry.FitHeight(FitSide(PreviewGeometry.Levels), _fov, _aspect) * 1.6;
        Height = Math.Clamp(h, PreviewGeometry.MinHeight, Math.Max(PreviewGeometry.MinHeight, max));
        ZoomLevel = 0;
        CameraRevision++;
    }

    /// <summary>Moves the proposed altar <paramref name="metres"/> along (dx, dz), held within
    /// <see cref="PreviewGeometry.MoveRadius"/> of <see cref="Origin"/>. False when it did not move.</summary>
    public bool Move(double dx, double dz, double metres)
    {
        if (metres <= 0 || (dx == 0 && dz == 0) || !double.IsFinite(dx) || !double.IsFinite(dz)) return false;
        var (x, z) = PreviewGeometry.Clamp(Origin.X, Origin.Z, Pin.X + dx * metres, Pin.Z + dz * metres, PreviewGeometry.MoveRadius);
        if (Math.Abs(x - Pin.X) < 1e-6 && Math.Abs(z - Pin.Z) < 1e-6) return false;
        Pin = new WorldPosition(x, Pin.Y, z);
        MoveRevision++;
        return true;
    }

    /// <summary>The ground the server found at <paramref name="at"/>, under the pin or close to it (the caller checks the
    /// answer is for about this spot): the pin's height from now on.</summary>
    public void SetGround(WorldPosition at)
    {
        if (!PreviewWire.Finite(at)) return;
        Pin = Pin with { Y = at.Y };
        HeightFrom = at;
    }

    /// <summary>The height and facing the pin starts with (the player's last choice).</summary>
    public void SetAim(double sink, AltarFacing facing)
    {
        var s = PreviewGeometry.SinkOrHand(sink);
        var f = Enum.IsDefined(facing) ? facing : AltarFacing.You;
        if (s == Sink && f == Facing) return;
        (Sink, Facing) = (s, f);
        AimRevision++;
    }

    /// <summary>The height control: <paramref name="steps"/> steps down (positive) or up (negative). False when it did not
    /// change (at the end of the keys' travel).</summary>
    public bool StepSink(int steps)
    {
        var s = PreviewGeometry.StepSink(Sink, steps);
        if (Math.Abs(s - Sink) < 1e-9) return false;
        Sink = s;
        AimRevision++;
        return true;
    }

    /// <summary>Turns the altar <paramref name="by"/> quarter turns, clockwise seen from above for positive, with the
    /// character at <paramref name="player"/>.</summary>
    public bool Turn(int by, WorldPosition player)
    {
        var f = PreviewGeometry.Turn(Facing, by, Pin, player);
        if (f == Facing) return false;
        Facing = f;
        AimRevision++;
        return true;
    }

    /// <summary>The quarter the altar faces with the character at <paramref name="player"/>: 0 north, 1 east, 2 south, 3 west.</summary>
    public int Quarter(WorldPosition player) => PreviewGeometry.Quarter(Facing, Pin, player);

    /// <summary>Where the altar's origin goes: the pin's ground, <see cref="Sink"/> down.</summary>
    public WorldPosition PlaceAt => PreviewGeometry.Sunk(Pin, Sink);

    /// <summary>Moves the camera's target, held within the largest upgrade's area around where the altar was pinned.</summary>
    public void Pan(double dx, double dz)
    {
        if ((dx == 0 && dz == 0) || !double.IsFinite(dx) || !double.IsFinite(dz)) return;
        var bound = Side(PreviewGeometry.Levels) / 2;
        var (x, z) = PreviewGeometry.Clamp(0, 0, PanX + dx, PanZ + dz, bound);
        if (Math.Abs(x - PanX) < 1e-6 && Math.Abs(z - PanZ) < 1e-6) return;
        (PanX, PanZ) = (x, z);
        CameraRevision++;
    }

    /// <summary>Back to where it was pinned, at the crosshair's height there, the camera over it at the first level's area.
    /// The height and facing stay as chosen.</summary>
    public void Reset()
    {
        if (Pin.X != Origin.X || Pin.Z != Origin.Z) MoveRevision++;
        Pin = HeightFrom = Origin;
        (PanX, PanZ) = (0, 0);
        Step(1, absolute: true);
    }

    /// <summary>What the camera looks at: where the altar was pinned, plus the pan.</summary>
    public WorldPosition Target => new(Origin.X + PanX, Origin.Y, Origin.Z + PanZ);

    /// <summary>Where the camera is: straight above its target.</summary>
    public WorldPosition Camera => new(Target.X, Target.Y + Height, Target.Z);

    /// <summary>How far the pin is from where it was pinned.</summary>
    public double Moved => PreviewGeometry.Horizontal(Pin, Origin);

    private int LevelForHeight()
    {
        for (var level = 1; level <= PreviewGeometry.Levels; level++)
            if (Height <= PreviewGeometry.FitHeight(FitSide(level), _fov, _aspect) + 0.01) return level;
        return PreviewGeometry.Levels;
    }
}
