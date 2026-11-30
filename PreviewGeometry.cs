// SPDX-License-Identifier: MIT
// The placement preview's arithmetic, apart from the game: build-zone boxes, which bases a new altar's zone would touch
// (now and at each upgrade), how the game groups touching zones into bases, the inspection camera's height, the pinned
// altar's moves, dashed outlines and the hint texts. Pure functions, checked offline (tests/Offline/PreviewChecks.cs).
// Our own design; the idea of a placement preview with an inspection view is from "Flame Altar Placement Preview"
// (Nexus 414), whose files we never opened.
using System.Numerics;
using System.Runtime.CompilerServices;
using Kiln;

[assembly: InternalsVisibleTo("Offline")]

namespace MoreFlameAltars;

/// <summary>An altar's build zone: an axis-aligned box, centre and half sizes in metres (x east, y up, z north).</summary>
internal readonly record struct ZoneBox(double CX, double CY, double CZ, double HX, double HY, double HZ)
{
    public double MinX => CX - HX;
    public double MaxX => CX + HX;
    public double MinY => CY - HY;
    public double MaxY => CY + HY;
    public double MinZ => CZ - HZ;
    public double MaxZ => CZ + HZ;

    public WorldPosition Centre => new(CX, CY, CZ);

    /// <summary>A zone of full size <paramref name="full"/> centred on <paramref name="centre"/>.</summary>
    public static ZoneBox Around(WorldPosition centre, Vector3 full) =>
        new(centre.X, centre.Y, centre.Z, full.X / 2.0, full.Y / 2.0, full.Z / 2.0);

    /// <summary>How far apart the two boxes are: the largest gap along one axis. 0 or less when they touch or overlap
    /// (the game counts zones that touch as one base: touching is inclusive).</summary>
    public double Gap(ZoneBox o) => Math.Max(Math.Max(Axis(MinX, MaxX, o.MinX, o.MaxX), Axis(MinY, MaxY, o.MinY, o.MaxY)),
        Axis(MinZ, MaxZ, o.MinZ, o.MaxZ));

    /// <summary>The boxes touch or overlap (faces on each other count).</summary>
    public bool Touches(ZoneBox o) => Gap(o) <= 0;

    /// <summary>The point lies in the box (its faces included).</summary>
    public bool Contains(WorldPosition p) =>
        p.X >= MinX && p.X <= MaxX && p.Y >= MinY && p.Y <= MaxY && p.Z >= MinZ && p.Z <= MaxZ;

    private static double Axis(double aMin, double aMax, double bMin, double bMax) => Math.Max(bMin - aMax, aMin - bMax);
}

/// <summary>One altar's zone as the server sends it: its altar (this session's entity id, a client-world id too), its
/// box, whether the game marks it abandoned, the base it belongs to (a key the message chooses), and the altar's own
/// position and level.</summary>
internal sealed record PreviewZone(uint Altar, ZoneBox Box, bool Abandoned, int Base, WorldPosition AltarAt, int Level);

/// <summary>What placing the altar would do to the bases around it.</summary>
internal enum MergeKind : byte
{
    /// <summary>No zone of another base is near: a base of its own.</summary>
    Separate,
    /// <summary>Within <see cref="PreviewGeometry.EdgeMargin"/> of a zone but not touching it: the exact spot the game snaps
    /// to decides.</summary>
    Edge,
    /// <summary>Touches the zones of one base: it becomes part of that base.</summary>
    Merge,
    /// <summary>Touches the zones of two or more bases: they all become one base.</summary>
    Joins,
    /// <summary>mergeBases has made every altar one base (more than 16 zones): this one joins it wherever it stands.</summary>
    MergedWorld,
}

/// <summary>The prediction for one spot.</summary>
/// <param name="Kind">What happens at the altar's first level.</param>
/// <param name="Bases">The bases its first-level zone touches (base keys, ascending).</param>
/// <param name="Nearest">The base whose zone is nearest (-1 when none), and <paramref name="NearestGap"/> metres to it.</param>
/// <param name="UpgradeLevel">The first upgrade level (2 to 5) at which the zone would touch a base it does not touch at
/// level 1, or 0 when none.</param>
/// <param name="UpgradeBases">The bases it would touch then, that it does not touch at level 1.</param>
internal sealed record MergeVerdict(MergeKind Kind, IReadOnlyList<int> Bases, int Nearest, double NearestGap, int UpgradeLevel,
    IReadOnlyList<int> UpgradeBases);

/// <summary>What the first ground ray under a pin says (<see cref="PreviewGeometry.ReadLowRay"/>).</summary>
internal enum GroundRead : byte
{
    Found,
    None,
    Higher,
    Unknown,
}

/// <summary>Whether the pinned spot can take an altar, as far as the mod can tell; the game decides at placing.</summary>
public enum ProbeVerdict : byte
{
    /// <summary>Ground found, within reach, an altar to spare.</summary>
    Valid = 0,
    /// <summary>No ground within reach below or above the pinned spot (water, a cliff, a hole).</summary>
    NoGround = 1,
    /// <summary>Farther from the player than the game places (about 31 m).</summary>
    TooFar = 2,
    /// <summary>The world has as many Flame Altars as its Flame level allows.</summary>
    Limit = 3,
    /// <summary>Not answered yet, or the server could not look (no world, no ground query on this build).</summary>
    Unknown = 4,
}

/// <summary>How many preview asks the server takes from each player per second, by kind: a few zone lists (the client asks
/// every few seconds, and an answer can be some 25 KB) and the probes of a moving pin (one ground ray each).</summary>
internal sealed class PreviewRate
{
    internal const int ZonesPerSecond = 3, ProbesPerSecond = 15;

    private readonly Dictionary<(uint Player, PreviewAskKind Kind), (long Second, int Count)> _seen = [];

    /// <summary>Counts an ask of <paramref name="player"/> at <paramref name="nowMs"/>; false past this second's budget.</summary>
    public bool Allow(uint player, PreviewAskKind kind, long nowMs)
    {
        var second = nowMs / 1000;
        if (_seen.Count > 1024) _seen.Clear();  // players come and go; an entry is one second's count
        var key = (player, kind);
        var (at, count) = _seen.GetValueOrDefault(key, (-1, 0));
        count = at == second ? count + 1 : 1;
        _seen[key] = (second, count);
        return count <= (kind == PreviewAskKind.Zones ? ZonesPerSecond : ProbesPerSecond);
    }
}

internal static class PreviewGeometry
{
    /// <summary>The Flame Altar the player places (game data: Prop_Building_T0_FlameAltar_Small_Build_Base, "Flame
    /// Altar").</summary>
    internal const uint FlameAltarItem = 3954785428;

    /// <summary>The game's altar levels.</summary>
    internal const int Levels = 5;

    /// <summary>Within this many metres of a zone (not touching), the spot the game snaps to decides: "may merge".</summary>
    internal const double EdgeMargin = 1.5;

    /// <summary>The game's longest reach for the item in hand (its crosshair trace is clamped to 7 to 31 m): farther
    /// from the player than this, the game does not place.</summary>
    internal const double ReachMetres = 31;

    /// <summary>How far the pinned altar may be moved from where it was pinned.</summary>
    internal const double MoveRadius = 16;

    /// <summary>Zones farther than this from the asked point (horizontally) are not sent.</summary>
    internal const double ZoneRadius = 600;

    /// <summary>Altar zones a message holds at most (the nearest).</summary>
    internal const int MaxZones = 128;

    /// <summary>The server rays the ground only this far (horizontally) from the asking player's character: a pin is at
    /// most the crosshair's reach plus <see cref="MoveRadius"/> from it, with room for the camera behind the character.</summary>
    internal const double ProbeRadius = 64;

    /// <summary>The server answers zones asked around a point at most this far (horizontally) from the asking player's
    /// character: the preview asks around its crosshair or its pin, never across the world.</summary>
    internal const double ZonesAskRadius = 300;

    /// <summary>The pin goes when the server says the character is farther than this from it (respawned, travelled).</summary>
    internal const double PinLeaveMetres = 100;

    /// <summary>A moving pin asks for the ground at most this often; a still one every <see cref="ProbeRefreshMs"/>, so the
    /// reach and the altar count it shows stay current.</summary>
    internal const int ProbeEveryMs = 100, ProbeRefreshMs = 1000;

    /// <summary>The server's answer to a probe it does not ray the ground for: unknown where it can't say where the asking
    /// player's character is, too far past <see cref="ProbeRadius"/>; null when it rays.</summary>
    internal static PreviewProbe? ProbeRefusal(uint seq, WorldPosition point, WorldPosition? player)
    {
        if (player is not { } p) return new PreviewProbe(seq, false, point, ProbeVerdict.Unknown, -1);
        if (Horizontal(p, point) > ProbeRadius) return new PreviewProbe(seq, false, point, ProbeVerdict.TooFar, (float)p.DistanceTo(point));
        return null;
    }

    /// <summary>The ground ray under a pin starts <see cref="GroundLow"/> above its last ground, so a floor under a roof stays
    /// the floor and a slope is followed from one probe to the next; where that start is inside the ground (a rise steeper
    /// than a step), a second ray starts <see cref="GroundHigh"/> above. Both reach <see cref="GroundReach"/> down.</summary>
    internal const double GroundLow = 2.2, GroundHigh = 30, GroundReach = 60;

    /// <summary>The farthest a pin moves between two probes: its speed over a probe's interval (one client tick of up to
    /// 100 ms more).</summary>
    internal const double ProbeStepMetres = PinSpeed * (ProbeEveryMs + 100) / 1000.0;

    /// <summary>Metres a second the pinned altar moves while a move key is held.</summary>
    internal const double PinSpeed = 6;

    /// <summary>What the first ground ray says: a surface, none within reach, started inside the ground (ask again from
    /// higher), or not known this step (the server's shared ray budget, an area not loaded).</summary>
    internal static GroundRead ReadLowRay(bool ok, double? hitDistance) =>
        !ok ? GroundRead.Unknown : hitDistance is not { } d ? GroundRead.None : d <= 0.05 ? GroundRead.Higher : GroundRead.Found;

    /// <summary>A pinned altar asks for the ground now: it <paramref name="moved"/> since the last ask, or the last ask is
    /// <see cref="ProbeRefreshMs"/> old; never before <paramref name="next"/> (<see cref="ProbeEveryMs"/> after the last).</summary>
    internal static bool ProbeDue(bool moved, long sinceAskMs, long now, long next) =>
        now >= next && (moved || sinceAskMs >= ProbeRefreshMs);

    /// <summary>The server's probe says the player's character is far from the pin (a respawn, a fast travel): it ends.</summary>
    internal static bool PinLeft(PreviewProbe p) => p.Distance > PinLeaveMetres;

    /// <summary>Whether the server answers zones asked around <paramref name="point"/>: within <see cref="ZonesAskRadius"/>
    /// of the asking player's character, or anywhere while its position is unknown (the zones are what the game shows).</summary>
    internal static bool ZonesAllowed(WorldPosition? player, WorldPosition point) =>
        player is not { } p || Horizontal(p, point) <= ZonesAskRadius;

    /// <summary>The game's full build-zone sizes at altar levels 1 to 5 (game data 1287369), before any setting.</summary>
    internal static readonly Vector3[] GameSizes =
        [new(40, 40, 40), new(80, 80, 80), new(120, 120, 120), new(160, 160, 160), new(160, 160, 160)];

    /// <summary>The prediction for an altar whose zone centre would be <paramref name="centre"/>, with full sizes
    /// <paramref name="sizes"/> at altar levels 1 to 5.</summary>
    internal static MergeVerdict Predict(WorldPosition centre, IReadOnlyList<Vector3> sizes, IReadOnlyList<PreviewZone> zones,
        bool mergedWorld)
    {
        if (sizes.Count == 0) sizes = GameSizes;
        var first = ZoneBox.Around(centre, sizes[0]);
        var touched = new SortedSet<int>();
        var nearest = -1;
        var nearestGap = double.PositiveInfinity;
        foreach (var z in zones)
        {
            if (z.Abandoned) continue;
            var gap = first.Gap(z.Box);
            if (gap <= 0) touched.Add(z.Base);
            if (gap < nearestGap) (nearestGap, nearest) = (gap, z.Base);
        }
        var anyActive = zones.Any(z => !z.Abandoned);
        var kind = mergedWorld && anyActive ? MergeKind.MergedWorld
            : touched.Count > 1 ? MergeKind.Joins
            : touched.Count == 1 ? MergeKind.Merge
            : nearest >= 0 && nearestGap <= EdgeMargin ? MergeKind.Edge
            : MergeKind.Separate;
        var upgradeLevel = 0;
        IReadOnlyList<int> upgradeBases = [];
        if (kind != MergeKind.MergedWorld)
            for (var level = 2; level <= Math.Min(Levels, sizes.Count); level++)
            {
                var box = ZoneBox.Around(centre, sizes[level - 1]);
                var more = zones.Where(z => !z.Abandoned && !touched.Contains(z.Base) && box.Touches(z.Box))
                    .Select(z => z.Base).Distinct().Order().ToArray();
                if (more.Length == 0) continue;
                upgradeLevel = level;
                upgradeBases = more;
                break;
            }
        return new MergeVerdict(kind, touched.ToArray(), nearest, nearest < 0 ? double.PositiveInfinity : nearestGap,
            upgradeLevel, upgradeBases);
    }

    /// <summary>The game's grouping of zones into bases when the server has no base list of its own: zones that touch
    /// are one base, through any chain of touching zones. Abandoned zones are bases of their own. Returns each zone's base
    /// key: the lowest index of its group.</summary>
    internal static int[] GroupByTouch(IReadOnlyList<ZoneBox> boxes, IReadOnlyList<bool>? abandoned = null)
    {
        var parent = Enumerable.Range(0, boxes.Count).ToArray();
        int Find(int i)
        {
            while (parent[i] != i) i = parent[i] = parent[parent[i]];
            return i;
        }
        for (var i = 0; i < boxes.Count; i++)
        {
            if (abandoned is not null && abandoned[i]) continue;
            for (var j = i + 1; j < boxes.Count; j++)
            {
                if (abandoned is not null && abandoned[j]) continue;
                if (!boxes[i].Touches(boxes[j])) continue;
                int a = Find(i), b = Find(j);
                if (a != b) parent[Math.Max(a, b)] = Math.Min(a, b);
            }
        }
        return Enumerable.Range(0, boxes.Count).Select(Find).ToArray();
    }

    /// <summary>Where a zone's centre lies relative to its altar, per axis the median over the altars given (0 when none;
    /// held within 20 m): a new altar's zone is centred there too.</summary>
    internal static Vector3 MedianOffset(IEnumerable<(WorldPosition Altar, WorldPosition Centre)> pairs)
    {
        var list = pairs.ToList();
        if (list.Count == 0) return Vector3.Zero;
        static float Median(IEnumerable<double> v)
        {
            var s = v.Order().ToArray();
            var m = s.Length % 2 == 1 ? s[s.Length / 2] : (s[s.Length / 2 - 1] + s[s.Length / 2]) / 2;
            return (float)Math.Clamp(m, -20, 20);
        }
        return new Vector3(Median(list.Select(p => p.Centre.X - p.Altar.X)), Median(list.Select(p => p.Centre.Y - p.Altar.Y)),
            Median(list.Select(p => p.Centre.Z - p.Altar.Z)));
    }

    /// <summary>An altar's level from its zone's full side: the level whose size is nearest within 1 m, else 0.</summary>
    internal static int LevelOf(double side, IReadOnlyList<Vector3> sizes)
    {
        var best = 0;
        var bestDiff = 1.0;
        for (var level = 1; level <= Math.Min(Levels, sizes.Count); level++)
        {
            var diff = Math.Abs(sizes[level - 1].X - side);
            if (diff <= bestDiff && (best == 0 || diff < bestDiff)) (best, bestDiff) = (level, diff);
        }
        return best;
    }

    /// <summary>What the server says of a pinned spot (the rules it can check; the game checks the rest at placing).</summary>
    internal static ProbeVerdict Judge(bool ground, double distanceToPlayer, int altars, int allowed)
    {
        if (!ground) return ProbeVerdict.NoGround;
        if (altars >= 0 && allowed > 0 && altars >= allowed) return ProbeVerdict.Limit;
        if (distanceToPlayer > ReachMetres) return ProbeVerdict.TooFar;
        return ProbeVerdict.Valid;
    }

    // ------------------------------------------------------------------------------------------- the inspection view

    /// <summary>How high above its target the top-down camera sits so a square of <paramref name="side"/> metres, with a
    /// margin around it, fills the view (<paramref name="fovDegrees"/> vertical, <paramref name="aspect"/> width over
    /// height).</summary>
    internal static double FitHeight(double side, double fovDegrees, double aspect)
    {
        var half = side / 2 * 1.12 + 4;  // the boundary and a small margin around it
        var tanV = Math.Tan(Math.Clamp(fovDegrees, 10, 120) * Math.PI / 360);
        var tanH = tanV * Math.Clamp(aspect, 0.25, 4);
        return Math.Clamp(half / Math.Min(tanV, tanH), MinHeight, MaxHeight);
    }

    /// <summary>The camera's lowest and highest height above its target.</summary>
    internal const double MinHeight = 12, MaxHeight = 600;

    /// <summary>A wheel notch zooms by this much (in: the height times it; out: divided).</summary>
    internal const double WheelStep = 0.87;

    /// <summary><paramref name="to"/> moved back to within <paramref name="radius"/> metres (horizontally) of
    /// <paramref name="origin"/>.</summary>
    internal static (double X, double Z) Clamp(double originX, double originZ, double x, double z, double radius)
    {
        double dx = x - originX, dz = z - originZ;
        var d = Math.Sqrt(dx * dx + dz * dz);
        if (d <= radius || d == 0) return (x, z);
        var k = radius / d;
        return (originX + dx * k, originZ + dz * k);
    }

    /// <summary>The world direction (x east, z north, unit length) that moves a point by <paramref name="want"/> on the
    /// screen, from where a metre east (<paramref name="east"/>) and a metre north (<paramref name="north"/>) of it land on
    /// the screen. North-up (screen up = north, right = east) when the two say nothing.</summary>
    internal static (double X, double Z) ScreenToWorld(Vector2 east, Vector2 north, Vector2 want)
    {
        if (want == Vector2.Zero) return (0, 0);
        double det = east.X * north.Y - north.X * east.Y;
        double x, z;
        if (Math.Abs(det) < 1e-6 || !double.IsFinite(det))
            (x, z) = (want.X, -want.Y);  // screen y grows downwards
        else
        {
            x = (want.X * north.Y - north.X * want.Y) / det;
            z = (east.X * want.Y - want.X * east.Y) / det;
        }
        var len = Math.Sqrt(x * x + z * z);
        return len < 1e-9 ? (0, 0) : (x / len, z / len);
    }

    /// <summary>The dashes of a dashed line from 0 to 1 along its length: <paramref name="dash"/> metres on, as many off,
    /// shifted by <paramref name="phase"/> (0 to 1 of a period, for the crawl), at most <paramref name="maxDashes"/>
    /// (longer dashes then). Each dash is (start, end) as a share of the length.</summary>
    internal static int Dashes(double length, double dash, int maxDashes, double phase, Span<(float A, float B)> into)
    {
        if (length <= 0 || maxDashes <= 0 || into.Length == 0) return 0;
        var period = Math.Max(dash * 2, length / maxDashes);
        var on = period / 2;
        var n = 0;
        var start = -(phase - Math.Floor(phase)) * period;
        for (var s = start; s < length && n < Math.Min(into.Length, maxDashes + 1); s += period)
        {
            var a = Math.Max(0, s);
            var b = Math.Min(length, s + on);
            if (b > a) into[n++] = ((float)(a / length), (float)(b / length));
        }
        return n;
    }

    /// <summary>The four corners of a zone's outline on the ground at <paramref name="y"/>, held within the zone's own
    /// height: south-west, south-east, north-east, north-west.</summary>
    internal static WorldPosition[] Footprint(ZoneBox box, double y)
    {
        var at = Math.Clamp(y, box.MinY, box.MaxY);
        return [new(box.MinX, at, box.MinZ), new(box.MaxX, at, box.MinZ), new(box.MaxX, at, box.MaxZ), new(box.MinX, at, box.MaxZ)];
    }

    /// <summary>"north-east" and the like, for where a base lies from a point (x east, z north).</summary>
    internal static string Compass(double dx, double dz)
    {
        if (Math.Abs(dx) < 1e-9 && Math.Abs(dz) < 1e-9) return "here";
        var deg = (Math.Atan2(dx, dz) * 180 / Math.PI + 360) % 360;  // 0 north, 90 east
        string[] names = ["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"];
        return names[(int)Math.Round(deg / 45) % 8];
    }

    // ------------------------------------------------------------------------------------------- the words

    /// <summary>A base's name for the hint: the name a player gave its altar, else where it lies from
    /// <paramref name="from"/>.</summary>
    internal static string BaseName(int key, IReadOnlyDictionary<int, string> names, IReadOnlyList<PreviewZone> zones, WorldPosition from)
    {
        if (names.TryGetValue(key, out var n) && !string.IsNullOrWhiteSpace(n)) return n.Trim();
        var z = zones.Where(z => z.Base == key).MinBy(z => Horizontal(z.AltarAt, from));
        if (z is null) return "a base nearby";
        var d = Horizontal(z.AltarAt, from);
        return $"the base {d:0} m {Compass(z.AltarAt.X - from.X, z.AltarAt.Z - from.Z)}";
    }

    internal static double Horizontal(WorldPosition a, WorldPosition b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    /// <summary>The hint's first line: what placing here does to the bases.</summary>
    internal static string Headline(MergeVerdict v, Func<int, string> name) => v.Kind switch
    {
        MergeKind.MergedWorld => "Joins the merged base (mergeBases: every altar is one base)",
        MergeKind.Joins => $"Would join {List(v.Bases.Select(name))} into one base",
        MergeKind.Merge => $"Would merge with {name(v.Bases[0])} into one base",
        MergeKind.Edge => $"At the edge of {name(v.Nearest)}: may merge (within {v.NearestGap:0.0} m)",
        _ => "Separate base",
    };

    /// <summary>The hint's second line: what an upgrade would do, or how far the nearest base is; empty when nothing.</summary>
    internal static string Upgrade(MergeVerdict v, Func<int, string> name)
    {
        if (v.Kind == MergeKind.MergedWorld) return "";
        if (v.UpgradeLevel > 0)
            return $"Upgraded to altar level {v.UpgradeLevel}, it would also merge with {List(v.UpgradeBases.Select(name))}";
        if (v.Kind == MergeKind.Separate && v.Nearest >= 0 && double.IsFinite(v.NearestGap))
            return $"Nearest: {name(v.Nearest)}, {v.NearestGap:0} m away; no upgrade reaches it";
        return "";
    }

    private static string List(IEnumerable<string> items)
    {
        var a = items.ToArray();
        return a.Length switch
        {
            0 => "a base",
            1 => a[0],
            2 => $"{a[0]} and {a[1]}",
            _ => string.Join(", ", a[..^1]) + " and " + a[^1],
        };
    }

    /// <summary>The probe's verdict in words; empty for <see cref="ProbeVerdict.Valid"/>.</summary>
    internal static string Words(ProbeVerdict v, int altars, int allowed) => v switch
    {
        ProbeVerdict.NoGround => "No ground here",
        ProbeVerdict.TooFar => $"Too far from you: the game places within about {ReachMetres:0} m",
        ProbeVerdict.Limit => $"Altar limit reached ({altars} of {allowed})",
        ProbeVerdict.Unknown => "Checking the spot...",
        _ => "",
    };
}
