// SPDX-License-Identifier: MIT
// The placement preview's messages (channel "more-flame-altars:preview", version 1; a channel of its own, so a 0.5.0
// server and a 0.4.x player, or the other way round, keep the /altars window's channel as it was). Registered in the same
// order on both sides: PreviewAsk 0, PreviewZones 1, PreviewProbe 2, PreviewHolding 3. Every decoder refuses what would
// make the client draw nonsense: numbers that are not finite, sizes outside the game's, more zones than the server sends.
// Since 0.5.2 the zones and the probe end with the reach the server's game places a Flame Altar within: after everything a
// 0.5.0 or 0.5.1 game reads (Kiln.Network never checks that a decoder read every byte), and absent from an older server,
// which a 0.5.2 game reads as the game's own 8 m.
using System.Numerics;
using Kiln;

namespace MoreFlameAltars;

public enum PreviewAskKind : byte
{
    /// <summary>The altar zones near a point, the new altar's sizes, the world's altar count and limit.</summary>
    Zones = 0,
    /// <summary>The ground under a pinned spot, and whether an altar may go there.</summary>
    Probe = 1,
}

/// <summary>Client to server: zones near <see cref="Point"/>, or the ground under it.</summary>
/// <param name="Seq">The client's number for the ask; the answer carries it.</param>
/// <param name="Sink">A probe's altar goes this many metres under the ground (negative: above it), 0.5.7: the server's
/// reach is to the altar there. Sent after everything a 0.5.6 server reads, only for a probe and when not 0; read as 0
/// when absent (a client before 0.5.7 placed at the ground).</param>
public sealed record PreviewAsk(PreviewAskKind Kind, uint Seq, WorldPosition Point, float Sink = 0) : INetMessage<PreviewAsk>
{
    public void Encode(NetWriter w)
    {
        w.Byte((byte)Kind).UInt32(Seq).Position(Point);
        if (Kind == PreviewAskKind.Probe && Sink != 0) w.Single(Sink);
    }

    public static PreviewAsk Decode(ref NetReader r)
    {
        var kind = r.Byte();
        var seq = r.UInt32();
        var p = new WorldPosition(r.Double(), r.Double(), r.Double());
        if (kind > (byte)PreviewAskKind.Probe || !PreviewWire.Finite(p) || !PreviewWire.InWorld(p))
            throw new NetFormatException("Invalid preview ask.");
        // kiln.net pads frames to 4 bytes: the 29-byte old ask (and every zones ask) can end with three zero
        // bytes, not a height. A complete appended float is the 0.5.7 probe's height; old servers ignore it.
        var sink = TransportPadding.AtEnd(ref r, "Invalid preview ask padding.") ? 0f : r.Single();
        TransportPadding.CheckTail(ref r, "Invalid preview ask padding.");
        // any depth or height the world holds: the game's server judges the spot at placing
        if (!PreviewGeometry.SinkValid(sink, p)) throw new NetFormatException("Invalid preview ask.");
        return new((PreviewAskKind)kind, seq, p, kind == (byte)PreviewAskKind.Probe ? sink : 0);
    }
}

/// <summary>One altar zone on the wire.</summary>
public readonly record struct PreviewZoneWire(uint Altar, WorldPosition Centre, Vector3 Half, bool Abandoned, ushort Base,
    WorldPosition AltarAt);

/// <summary>Server to client: the altar zones near the asked point.</summary>
/// <param name="Seq">The ask's number.</param>
/// <param name="Point">The asked point.</param>
/// <param name="MergedWorld">mergeBases has made every altar one base (more than 16 zones merged).</param>
/// <param name="Altars">Flame Altars in the world now (-1 unknown).</param>
/// <param name="AltarsAllowed">Flame Altars the world's Flame level allows (-1 unknown).</param>
/// <param name="Offset">A zone's centre relative to its altar (a new altar's zone is centred there).</param>
/// <param name="Sizes">Full zone sizes at altar levels 1 to 5, as the server's game runs with them.</param>
/// <param name="Zones">The nearest zones, at most <see cref="PreviewGeometry.MaxZones"/>.</param>
/// <param name="BaseNames">The names players gave the bases' altars, by base key (empty: no name).</param>
/// <param name="Reach">How far from the character the server's game places a Flame Altar, in metres (0.5.2); -1: not
/// said (a server before 0.5.2).</param>
public sealed record PreviewZones(uint Seq, WorldPosition Point, bool MergedWorld, int Altars, int AltarsAllowed, Vector3 Offset,
    Vector3[] Sizes, PreviewZoneWire[] Zones, string[] BaseNames, float Reach = -1) : INetMessage<PreviewZones>
{
    public void Encode(NetWriter w)
    {
        w.UInt32(Seq).Position(Point).Bool(MergedWorld).Int32(Altars).Int32(AltarsAllowed);
        PreviewWire.Vector(w, Offset);
        w.Byte((byte)Sizes.Length);
        foreach (var s in Sizes) PreviewWire.Vector(w, s);
        w.Byte((byte)Zones.Length);
        foreach (var z in Zones)
        {
            w.UInt32(z.Altar).Position(z.Centre);
            PreviewWire.Vector(w, z.Half);
            w.Bool(z.Abandoned).UInt16(z.Base).Position(z.AltarAt);
        }
        w.Byte((byte)BaseNames.Length);
        foreach (var n in BaseNames) w.String(n);
        if (Reach > 0) w.Single(Reach);  // 0.5.2: after everything an older game reads
    }

    public static PreviewZones Decode(ref NetReader r)
    {
        var seq = r.UInt32();
        var point = new WorldPosition(r.Double(), r.Double(), r.Double());
        var merged = r.Bool();
        int altars = r.Int32(), allowed = r.Int32();
        var offset = PreviewWire.Vector(ref r);
        var sizeCount = r.Byte();
        if (sizeCount != PreviewGeometry.Levels) throw new NetFormatException("Invalid preview zones.");
        var sizes = new Vector3[sizeCount];
        for (var i = 0; i < sizes.Length; i++) sizes[i] = PreviewWire.Vector(ref r);
        var zoneCount = r.Byte();
        if (zoneCount > PreviewGeometry.MaxZones) throw new NetFormatException("Invalid preview zones.");
        var zones = new PreviewZoneWire[zoneCount];
        for (var i = 0; i < zones.Length; i++)
        {
            var altar = r.UInt32();
            var centre = new WorldPosition(r.Double(), r.Double(), r.Double());
            var half = PreviewWire.Vector(ref r);
            var abandoned = r.Bool();
            var key = r.UInt16();
            var at = new WorldPosition(r.Double(), r.Double(), r.Double());
            if (!PreviewWire.Finite(centre) || !PreviewWire.Finite(at) || !PreviewWire.Size(half * 2) || key >= PreviewGeometry.MaxZones)
                throw new NetFormatException("Invalid preview zones.");
            zones[i] = new(altar, centre, half, abandoned, key, at);
        }
        var nameCount = r.Byte();
        if (nameCount > PreviewGeometry.MaxZones) throw new NetFormatException("Invalid preview zones.");
        var names = new string[nameCount];
        for (var i = 0; i < names.Length; i++) names[i] = r.String(PreviewWire.NameBytes);
        var reach = TransportPadding.AtEnd(ref r, "Invalid preview zones.") ? -1f : r.Single();
        TransportPadding.CheckTail(ref r, "Invalid preview zones.");
        if (!PreviewWire.Reach(reach) || !PreviewWire.Finite(point) || altars < -1 || allowed < -1 || altars > 100_000 || allowed > 100_000 ||
            !float.IsFinite(offset.X) || !float.IsFinite(offset.Y) || !float.IsFinite(offset.Z) ||
            Math.Abs(offset.X) > 20 || Math.Abs(offset.Y) > 20 || Math.Abs(offset.Z) > 20 || sizes.Any(s => !PreviewWire.Size(s)))
            throw new NetFormatException("Invalid preview zones.");
        return new(seq, point, merged, altars, allowed, offset, sizes, zones, names, reach);
    }
}

/// <summary>Server to client: the ground under a pinned spot and what the server can tell of it.</summary>
/// <param name="Seq">The ask's number.</param>
/// <param name="Ground">Ground was found; <paramref name="At"/> is on it (else the asked point).</param>
/// <param name="Verdict">What the server's checks say.</param>
/// <param name="Distance">Metres from the player's character to the spot (-1 unknown).</param>
/// <param name="Reach">The reach the verdict was judged by: how far from the character the server's game places a Flame
/// Altar, in metres (0.5.2); -1: not said (a server before 0.5.2).</param>
public sealed record PreviewProbe(uint Seq, bool Ground, WorldPosition At, ProbeVerdict Verdict, float Distance, float Reach = -1)
    : INetMessage<PreviewProbe>
{
    public void Encode(NetWriter w)
    {
        w.UInt32(Seq).Bool(Ground).Position(At).Byte((byte)Verdict).Single(Distance);
        if (Reach > 0) w.Single(Reach);  // 0.5.2: after everything an older game reads
    }

    public static PreviewProbe Decode(ref NetReader r)
    {
        var seq = r.UInt32();
        var ground = r.Bool();
        var at = new WorldPosition(r.Double(), r.Double(), r.Double());
        var verdict = r.Byte();
        var distance = r.Single();
        var reach = TransportPadding.AtEnd(ref r, "Invalid preview probe.") ? -1f : r.Single();
        TransportPadding.CheckTail(ref r, "Invalid preview probe.");
        if (!PreviewWire.Finite(at) || verdict > (byte)ProbeVerdict.Unknown || !float.IsFinite(distance) || distance < -1 ||
            !PreviewWire.Reach(reach))
            throw new NetFormatException("Invalid preview probe.");
        return new(seq, ground, at, (ProbeVerdict)verdict, distance, reach);
    }
}

/// <summary>Server to client: the player now holds a Flame Altar in hand (or no longer does), as the server sees it.</summary>
public sealed record PreviewHolding(bool Holding) : INetMessage<PreviewHolding>
{
    public void Encode(NetWriter w) => w.Bool(Holding);
    public static PreviewHolding Decode(ref NetReader r) => new(r.Bool());
}

internal static class PreviewWire
{
    public const string Channel = "more-flame-altars:preview";
    public const string Version = "1";

    /// <summary>A base name's longest form on the wire (the game's names are short; more is cut).</summary>
    public const int NameBytes = 128;

    public static void Vector(NetWriter w, Vector3 v) => w.Single(v.X).Single(v.Y).Single(v.Z);

    public static Vector3 Vector(ref NetReader r) => new(r.Single(), r.Single(), r.Single());

    /// <summary>A reach a server may say: -1 (not said), or a finite number of metres above 0 and at most
    /// <see cref="PreviewGeometry.UnlimitedReach"/>.</summary>
    public static bool Reach(float metres) =>
        metres == -1 || (float.IsFinite(metres) && metres > 0 && metres <= PreviewGeometry.UnlimitedReach);

    public static bool Finite(WorldPosition p) => double.IsFinite(p.X) && double.IsFinite(p.Y) && double.IsFinite(p.Z);

    /// <summary>Inside the game's world and well clear of the 32.32 metres' range (Kiln's teleport bound is
    /// -1000..12000 on x and z).</summary>
    public static bool InWorld(WorldPosition p) => p.X is > -5000 and < 20000 && p.Z is > -5000 and < 20000 && p.Y is > -5000 and < 10000;

    /// <summary>A full zone size the game can have: every side above 0 and at most 512 m.</summary>
    public static bool Size(Vector3 s) =>
        float.IsFinite(s.X) && float.IsFinite(s.Y) && float.IsFinite(s.Z) && s.X > 0 && s.Y > 0 && s.Z > 0 && s.X <= 512 && s.Y <= 512 && s.Z <= 512;

    /// <summary>A name cut to fit <see cref="NameBytes"/> of UTF-8, at a character boundary.</summary>
    public static string Cut(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var s = name.Trim().ReplaceLineEndings(" ");
        while (System.Text.Encoding.UTF8.GetByteCount(s) > NameBytes)
            s = s[..^(s.Length > 1 && char.IsLowSurrogate(s[^1]) ? 2 : 1)];
        return s;
    }
}
