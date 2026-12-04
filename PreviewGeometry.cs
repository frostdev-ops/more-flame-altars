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
    /// <summary>Farther from the player's character than the server's game places a Flame Altar (its reach: the game's
    /// 8 m, or placeReach since 0.5.2).</summary>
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

    /// <summary>The game's longest crosshair trace for any item in hand: the held item's maxDistance held within 7 to 31 m
    /// (client 26430625, 0x28cdd0..0x28cdf5; the 31.0 is a constant of the exe). The bound of how far a pin can be from the
    /// character (<see cref="ProbeRadius"/>), and of the game's own cursor whatever placeReach says. Not the Flame Altar's
    /// reach: <see cref="AltarReachMetres"/>, placeReach.</summary>
    internal const double ReachMetres = 31;

    /// <summary>How far from the character the game itself places a Flame Altar. Game data (1287369) for
    /// Prop_Building_T0_FlameAltar_Small_Build_Base: equipment.restrictDistance on, maxDistance 8 m (directionalDistances
    /// off). Both cursor programs test it (client 26430625: 0x292790, called from the cursor checks at 0x29b454; the hosted
    /// world's server cursor too; the dedicated server 26430253 inlines it at 0x9ef2b): the straight-line distance from the
    /// character's position to the centre of the altar's placement box, 0.35 m off the altar's own spot. Past it the game
    /// sets CursorTooFarAway and does not place, and a mod's building input is judged the same way. 0.5.0 and 0.5.1 took the
    /// crosshair's 31 m for the altar's reach. Since 0.5.2 placeReach raises the item's maxDistance at boot: the reach of a
    /// session is what the server says (<see cref="SessionReach"/>), this one where it says nothing.</summary>
    internal const double AltarReachMetres = 8;

    /// <summary>A reach this large or more is no limit: the item's restrictDistance is off (another mod's doing).</summary>
    internal const double UnlimitedReach = 1000;

    /// <summary>A pinned altar counts as within reach up to the reach less this many metres: the placement box's 0.35 m
    /// offset and a margin for the character's sway between the server's answer and the press.</summary>
    internal const double ReachMargin = 0.5;

    /// <summary>How far from the character a pinned altar counts as placeable with <paramref name="reach"/>: 7.5 m with the
    /// game's 8 m, 31.5 m with placeReach 32; no bound when the item's distance check is off.</summary>
    internal static double Placeable(double reach) =>
        reach >= UnlimitedReach ? double.PositiveInfinity : SessionReach(reach) - ReachMargin;

    /// <summary>The reach that applies in this session: what the server said (its zones, its probes), the game's own 8 m
    /// when it said nothing (a server before 0.5.2, or one without the mod).</summary>
    internal static double SessionReach(double said) =>
        double.IsFinite(said) && said > 0 ? Math.Min(said, UnlimitedReach) : AltarReachMetres;

    /// <summary>The hint's distance part while pinned: " · 20.3 of 31.5 m from you" (the number that turns it red), empty
    /// while the distance is unknown.</summary>
    internal static string ReachHint(double distance, double reach)
    {
        if (distance < 0) return "";
        var of = PlaceableWords(reach);
        return $" · {distance:0.0}{(of.Length > 0 ? $" of {of}" : "")} m from you";
    }

    /// <summary>The reach in the hint's words: "7.5" (the number that turns the pin red), or empty when there is none.</summary>
    internal static string PlaceableWords(double reach) => reach >= UnlimitedReach ? "" : $"{Placeable(reach):0.#}";

    /// <summary>Within this many metres (horizontally) of the pin, the character's own aim is on the pin.</summary>
    internal const double AimNearMetres = 2.5;

    /// <summary>A crosshair hit within this many metres (horizontally) of a placed altar's position is on that altar (its
    /// pedestal and flame are about 3 m across), from <see cref="AltarPickBelow"/> below its foot to
    /// <see cref="AltarPickAbove"/> above it.</summary>
    internal const double AltarPickMetres = 2.5, AltarPickBelow = 1, AltarPickAbove = 5;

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

    /// <summary>A controller's left stick pushed past this walks the character while pinned (Kiln can't hold it): the pin
    /// then asks as often as a moving one, so the distance it shows follows the character.</summary>
    internal const float WalkStick = 0.15f;

    /// <summary>The server's answer to a probe it does not ray the ground for: unknown where it can't say where the asking
    /// player's character is, too far past <see cref="ProbeRadius"/>; null when it rays.</summary>
    internal static PreviewProbe? ProbeRefusal(uint seq, WorldPosition point, WorldPosition? player, float reach = -1)
    {
        if (player is not { } p) return new PreviewProbe(seq, false, point, ProbeVerdict.Unknown, -1, reach);
        if (Horizontal(p, point) > ProbeRadius)
            return new PreviewProbe(seq, false, point, ProbeVerdict.TooFar, (float)p.DistanceTo(point), reach);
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
    /// of the asking player's character. No scan while that position is unknown.</summary>
    internal static bool ZonesAllowed(WorldPosition? player, WorldPosition point) =>
        player is { } p && Horizontal(p, point) <= ZonesAskRadius;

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

    /// <summary>What the server says of a pinned spot (the rules it can check; the game checks the rest at placing).
    /// <paramref name="distanceToPlayer"/>: straight-line metres from the character to the spot; <paramref name="reach"/>:
    /// the reach the server's game places a Flame Altar within (its item data).</summary>
    internal static ProbeVerdict Judge(bool ground, double distanceToPlayer, int altars, int allowed, double reach = AltarReachMetres)
    {
        if (!ground) return ProbeVerdict.NoGround;
        if (altars >= 0 && allowed > 0 && altars >= allowed) return ProbeVerdict.Limit;
        if (distanceToPlayer > Placeable(reach)) return ProbeVerdict.TooFar;
        return ProbeVerdict.Valid;
    }

    /// <summary>A probe's verdict as this game reads it, with the session's <paramref name="reach"/>: a 0.5.0 or 0.5.1
    /// server judged the reach by the crosshair's 31 m and says no reach, so its "valid" spot farther than the game's own
    /// reach is too far here as well. A 0.5.2 server's verdict and reach agree, and stay as they are.</summary>
    internal static ProbeVerdict Reread(ProbeVerdict v, double distanceToPlayer, double reach = AltarReachMetres) =>
        v == ProbeVerdict.Valid && distanceToPlayer > Placeable(reach) ? ProbeVerdict.TooFar : v;

    // ------------------------------------------------------------------------------------------- placing from the pin

    /// <summary>Where the character's own aim is while an altar is pinned. The view from above is the picture only: the
    /// game's own camera, aim and cursor stay the character's, and the mouse still turns them. The game's server takes four
    /// of its checks from the player's own cursor (client 26430625, the hosted world's server cursor at 0x298a68: an
    /// invalid cursor, the area occupied, a bad surface normal, the cursor off), and Kiln's building input keeps those
    /// (it writes the position only), so they are the checks of the spot under the character's aim, not of the pin.</summary>
    internal static AimState Aim(bool known, bool hit, WorldPosition? at, WorldPosition pin)
    {
        if (!known) return new AimState(AimRead.Unknown, -1);
        if (!hit || at is not { } p || !PreviewWire.Finite(p)) return new AimState(AimRead.None, -1);
        var off = Horizontal(p, pin);
        return new AimState(off <= AimNearMetres ? AimRead.OnPin : AimRead.Off, off);
    }

    /// <summary>Milliseconds after its dispatch with no new altar zone at the spot: the game did not place it.</summary>
    internal const long ConfirmMs = 4500;

    /// <summary>A request whose state Kiln no longer knows (another mod's request replaced it): this long after the submit
    /// it counts as dispatched, for the zones to say.</summary>
    internal const long UnknownGraceMs = 6000;

    /// <summary>Kiln ends a queued or pressed request by 10 s after its press; past this it is lost.</summary>
    internal const long LostAfterMs = 12000;

    /// <summary>What a placing request has come to (the client tick asks each step). <paramref name="sinceDispatchMs"/>: -1
    /// before it was seen dispatched; <paramref name="zoneSeen"/>: an answer newer than the dispatch has a new altar's zone
    /// at the spot.</summary>
    internal static PlaceOutcome Outcome(BuildingInputState state, long sinceSubmitMs, long sinceDispatchMs, bool noServer, bool zoneSeen)
    {
        if (zoneSeen) return PlaceOutcome.Placed;
        switch (state)
        {
            case BuildingInputState.TimedOut: return PlaceOutcome.TimedOut;
            case BuildingInputState.Cancelled: return PlaceOutcome.Cancelled;
            case BuildingInputState.Queued or BuildingInputState.Pressed:
                return sinceSubmitMs >= LostAfterMs ? PlaceOutcome.Lost : PlaceOutcome.Wait;
            case BuildingInputState.Dispatched:
                if (noServer) return PlaceOutcome.Unconfirmed;
                return sinceDispatchMs >= ConfirmMs ? PlaceOutcome.NotPlaced : PlaceOutcome.Wait;
            default:  // Unknown: Kiln can't say; the zones still can
                if (sinceSubmitMs < UnknownGraceMs) return PlaceOutcome.Wait;
                if (noServer) return PlaceOutcome.Lost;
                return sinceSubmitMs >= UnknownGraceMs + ConfirmMs ? PlaceOutcome.Lost : PlaceOutcome.Wait;
        }
    }

    /// <summary>The toast when the game did not place a dispatched altar: what the mod knows (the distance at the last
    /// check before the press, the character's own aim), then the game's other checks, which it does not report to mods.
    /// <paramref name="distance"/>: the server's metres from the character at its last probe (up to 1 s before the press,
    /// so a character that walked since may be farther: never called "within your reach"), -1 unknown.</summary>
    internal static string NotPlacedWords(double distance, AimState aim, double reach = AltarReachMetres)
    {
        var of = PlaceableWords(reach);
        var lead = "The game did not place the altar there" +
                   (distance >= 0 ? $" ({distance:0.0}{(of.Length > 0 ? $" of {of}" : "")} m from you at the last check before the press)" : "");
        return aim.Read switch
        {
            AimRead.Off => $"{lead}. Your character's own aim (hidden under the view from above) was {aim.Off:0} m from the pin, " +
                           "and the game also judges the ground under it: unpin, aim at the spot and pin again.",
            AimRead.None => $"{lead}. Your character's own aim (hidden under the view from above) was on nothing: unpin, aim at " +
                            "the spot and pin again.",
            _ => $"{lead}. Its other checks (not told to mods): enemies nearby, a no-build area (villagers, beds, camps), " +
                 "something in the way, steep ground.",
        };
    }

    /// <summary>A switch key (the preview on or off, its outlines) that is the same key as one that works now (the pinned
    /// altar's keys, the pin key): that key wins and the switch rests. Kiln matches modifiers exactly, so Shift+A is not
    /// A.</summary>
    internal static bool Shadowed(KeyChord chord, IEnumerable<KeyChord> live) => !chord.IsNone && live.Any(c => c == chord);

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

    /// <summary>Whose reach it is: the game's own 8 m, or this world's placeReach.</summary>
    private static string ReachOrigin(double reach) => Math.Abs(SessionReach(reach) - AltarReachMetres) < 0.01 ? "the game's" : "this world's";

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

    // ------------------------------------------------------------------------------------------- a placed altar's area

    /// <summary>The placed altar at the nearest hit surface. A host also requires the hit entity to be that altar:
    /// Crosshair's entity can be its second hit, so even an exact id must agree with the surface position. A joined
    /// game's ids differ; there the nearest altar position decides, but not an ambiguous tie.</summary>
    internal static PreviewZone? AltarUnder(IReadOnlyList<PreviewZone> zones, WorldPosition hit, uint entity)
    {
        var near = zones.Where(z => (entity == 0 || z.Altar == entity) && Horizontal(z.AltarAt, hit) <= AltarPickMetres &&
                                   hit.Y >= z.AltarAt.Y - AltarPickBelow && hit.Y <= z.AltarAt.Y + AltarPickAbove)
            .OrderBy(z => Horizontal(z.AltarAt, hit)).Take(2).ToArray();
        if (near.Length == 0 || (near.Length == 2 && Math.Abs(Horizontal(near[0].AltarAt, hit) - Horizontal(near[1].AltarAt, hit)) < 0.01)) return null;
        return near[0];
    }

    /// <summary>Only a fresh entity hit within the game's trace reach, never ground beside an altar. The game's trace
    /// supplies the nearest surface, but joined games still match by position, so another nearby prop can qualify.
    /// Server ids are used only on a host.</summary>
    internal static PreviewZone? InspectTarget(IReadOnlyList<PreviewZone> zones, CrosshairHit hit, bool hosting) =>
        hit.IsFresh && hit.IsHit && hit.HasEntity && hit.Distance is >= 0 and <= 31 && hit.Position is { } at
            ? AltarUnder(zones, at, hosting ? hit.Entity.Value : 0) : null;

    /// <summary>A placed altar's areas to draw: its area now (the server's box) and the larger ones of its next levels around
    /// the same centre, as level 1 to 5 boxes, and the first one to draw (its level now). An area of no known level is
    /// drawn alone.</summary>
    internal static (ZoneBox[] Levels, int From) PlacedLevels(PreviewZone altar, IReadOnlyList<Vector3> sizes)
    {
        if (altar.Level is < 1 or > Levels || sizes.Count < Levels) return ([altar.Box], 1);
        var boxes = new ZoneBox[Levels];
        for (var level = 1; level <= Levels; level++)
            boxes[level - 1] = level == altar.Level ? altar.Box : ZoneBox.Around(altar.Box.Centre, sizes[level - 1]);
        return (boxes, altar.Level);
    }

    /// <summary>The first line of a placed altar's view: its name, level and area, e.g. "LakeShire · level 3 · 120 m build
    /// area".</summary>
    internal static string PlacedHeadline(string name, PreviewZone altar)
    {
        var side = Math.Max(altar.Box.HX, altar.Box.HZ) * 2;
        return $"{name} · {(altar.Level > 0 ? $"level {altar.Level} · " : "")}{side:0} m build area{(altar.Abandoned ? " · abandoned" : "")}";
    }

    /// <summary>The second line: the altar's base, how many more altars are in it (drawn amber), or the nearest other base.</summary>
    internal static string PlacedBase(PreviewZone altar, IReadOnlyList<PreviewZone> zones, bool mergedWorld, Func<int, string> name)
    {
        if (altar.Abandoned) return "Abandoned: it is part of no base";
        if (mergedWorld) return "Part of the merged base (mergeBases: every altar is one base)";
        var more = zones.Count(z => z.Altar != altar.Altar && z.Base == altar.Base && !z.Abandoned);
        if (more > 0) return $"One base with {more} more {(more == 1 ? "altar" : "altars")} (amber)";
        var nearest = zones.Where(z => z.Base != altar.Base && !z.Abandoned).Select(z => (z.Base, Gap: Math.Max(0, altar.Box.Gap(z.Box))))
            .OrderBy(t => t.Gap).FirstOrDefault((Base: -1, Gap: double.NaN));
        return nearest.Base < 0 ? "A base of its own" : $"A base of its own · nearest other base: {name(nearest.Base)}, {nearest.Gap:0} m away";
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

    /// <summary>The probe's verdict in words; empty for <see cref="ProbeVerdict.Valid"/>. <paramref name="distance"/>: the
    /// server's metres from the character, -1 unknown; <paramref name="reach"/>: the session's reach.</summary>
    internal static string Words(ProbeVerdict v, int altars, int allowed, double distance = -1, double reach = AltarReachMetres) => v switch
    {
        ProbeVerdict.NoGround => "No ground here",
        // the number that turns it red (Placeable), so 7.8 m is never "too far" from a reach that reads 8 m
        ProbeVerdict.TooFar when reach >= UnlimitedReach =>
            $"Too far from you{(distance >= 0 ? $" ({distance:0.0} m)" : "")}: the server looks only within {ProbeRadius:0} m of your character",
        ProbeVerdict.TooFar => $"Too far from you{(distance >= 0 ? $" ({distance:0.0} m)" : "")}: pin a Flame Altar within " +
                               $"{PlaceableWords(reach)} m of your character ({ReachOrigin(reach)} {SessionReach(reach):0.#} m, less a margin)",
        ProbeVerdict.Limit => $"Altar limit reached ({altars} of {allowed})",
        ProbeVerdict.Unknown => "Checking the spot...",
        _ => "",
    };
}

/// <summary>Where the character's own aim is, as <see cref="PreviewGeometry.Aim"/> reads it.</summary>
internal enum AimRead : byte
{
    /// <summary>Kiln's crosshair can't say (off on this build, no fresh sample).</summary>
    Unknown,
    /// <summary>The aim is on nothing within the held altar's reach.</summary>
    None,
    /// <summary>The aim is on the ground within <see cref="PreviewGeometry.AimNearMetres"/> of the pin.</summary>
    OnPin,
    /// <summary>The aim is on something farther from the pin.</summary>
    Off,
}

/// <summary>The character's own aim and how far (horizontally) it is from the pin, -1 when it has no point.</summary>
internal readonly record struct AimState(AimRead Read, double Off);

/// <summary>What a placing request came to.</summary>
internal enum PlaceOutcome : byte
{
    /// <summary>Not decided yet.</summary>
    Wait,
    /// <summary>The server's zones have a new altar at the spot.</summary>
    Placed,
    /// <summary>Dispatched, and no new altar at the spot by <see cref="PreviewGeometry.ConfirmMs"/>: the game refused it.</summary>
    NotPlaced,
    /// <summary>Dispatched; this server sends no zones, so it can't say.</summary>
    Unconfirmed,
    /// <summary>Kiln's building input timed out before the game took it.</summary>
    TimedOut,
    /// <summary>Kiln's building input cancelled it.</summary>
    Cancelled,
    /// <summary>Kiln lost track of it and no altar came.</summary>
    Lost,
}
