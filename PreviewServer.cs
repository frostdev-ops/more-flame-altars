// SPDX-License-Identifier: MIT
// The placement preview's server part (a dedicated server, or a game that hosts its world): the altar zones near a point,
// the ground under a pinned spot, and the word that a player now holds a Flame Altar. Every answer comes from the
// server's own world (Kiln.Build's zones, Kiln's base list and the names players gave their altars, Kiln.Queries' ground
// ray, the world's altar count and limit), so a joined player sees what the server will decide. Nothing here changes the
// world: placing stays the game's own action, through the player's input.
using System.Numerics;
using Kiln;

namespace MoreFlameAltars;

public sealed partial class MoreFlameAltarsMod
{
    private NetChannel? _preview;

    /// <summary>Asks a player may send in one second (probes come at most 10 a second, zones every few seconds).</summary>
    private const int PreviewAsksPerSecond = 30;
    private readonly Dictionary<uint, (long Second, int Count)> _previewRate = [];

    /// <summary>Both sides: the preview's channel. Not required: a player without it joins as before and gets no preview.</summary>
    private void OpenPreviewChannel()
    {
        _preview = Network.Channel(PreviewWire.Channel, PreviewWire.Version, required: false)
            .Register<PreviewAsk>((m, ctx) => OnPreviewAsk(m, ctx.Player), NetDirection.ToServer)
            .Register<PreviewZones>((m, _) => OnPreviewZones(m), NetDirection.ToClient)
            .Register<PreviewProbe>((m, _) => OnPreviewProbe(m), NetDirection.ToClient)
            .Register<PreviewHolding>((m, _) => OnPreviewHolding(m.Holding), NetDirection.ToClient);
    }

    /// <summary>Server, tick thread: an ask from a player's game (or the host's own, posted here).</summary>
    private void OnPreviewAsk(PreviewAsk m, EntityId player)
    {
        if (player.IsNone || !IsServerSide || !PreviewRateOk(player)) return;
        try
        {
            if (m.Kind == PreviewAskKind.Zones) PreviewSend(player, ZonesNear(m.Seq, m.Point));
            else PreviewSend(player, ProbeAt(m.Seq, m.Point, player));
        }
        catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException or NotSupportedException or ArgumentException)
        {
            if (!_previewAskWarned)
            {
                _previewAskWarned = true;
                Log.Warn($"More Flame Altars: the placement preview could not answer {NameOf(player)} ({e.Message}); the preview shows less");
            }
            if (m.Kind == PreviewAskKind.Probe)
                PreviewSend(player, new PreviewProbe(m.Seq, false, m.Point, ProbeVerdict.Unknown, -1));
        }
    }

    private bool _previewAskWarned;

    private bool PreviewRateOk(EntityId player)
    {
        var second = Environment.TickCount64 / 1000;
        if (_previewRate.Count > 512) _previewRate.Clear();  // players come and go; an entry is one second's count
        var (at, count) = _previewRate.GetValueOrDefault(player.Value);
        count = at == second ? count + 1 : 1;
        _previewRate[player.Value] = (second, count);
        return count <= PreviewAsksPerSecond;
    }

    private void PreviewSend(EntityId player, PreviewZones m)
    {
        if (IsLocalHost(player)) Client.Post(() => OnPreviewZones(m));
        else _preview?.SendTo(player, m);
    }

    private void PreviewSend(EntityId player, PreviewProbe m)
    {
        if (IsLocalHost(player)) Client.Post(() => OnPreviewProbe(m));
        else _preview?.SendTo(player, m);
    }

    /// <summary>A player's hand changed (tick thread on a server or host; a joined game may see its own player's too).</summary>
    [Subscribe]
    private void OnPreviewHotbar(PlayerHotbarChangedEvent e)
    {
        bool now = e.Held.Id == PreviewGeometry.FlameAltarItem, before = e.HeldBefore.Id == PreviewGeometry.FlameAltarItem;
        if (now == before) return;
        var player = e.Player.Entity;
        if (!IsServerSide)
        {
            if (!player.IsNone && player == Client.LocalPlayer) OnPreviewHolding(now);
            return;
        }
        if (IsLocalHost(player)) Client.Post(() => OnPreviewHolding(now));
        else _preview?.SendTo(player, new PreviewHolding(now));
    }

    /// <summary>The host's own player, asked from its game: whether it holds a Flame Altar now (tick thread).</summary>
    private void TellHostHolding(EntityId player)
    {
        if (!IsLocalHost(player)) return;
        bool holding;
        try { holding = Players.Find(player)?.HeldItem.Id == PreviewGeometry.FlameAltarItem; }
        catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException or NotSupportedException) { return; }
        Client.Post(() => OnPreviewHolding(holding));
    }

    /// <summary>The zones near <paramref name="point"/> (tick thread).</summary>
    private PreviewZones ZonesNear(uint seq, WorldPosition point)
    {
        var all = Build.Available ? Build.Bases : [];
        var positions = new WorldPosition?[all.Count];
        for (var i = 0; i < all.Count; i++) positions[i] = AltarPosition(all[i].Altar);
        var offset = PreviewGeometry.MedianOffset(Enumerable.Range(0, all.Count)
            .Where(i => positions[i] is not null && !all[i].Abandoned).Select(i => (positions[i]!.Value, all[i].Center)));

        // which base each zone is in: the game's own base list when Kiln reads it here, else touching zones as the game groups them
        var baseOf = new int[all.Count];
        var gameNames = new Dictionary<int, string?>();
        var fromGame = false;
        try
        {
            if (Bases.Available)
            {
                var byAltar = new Dictionary<uint, int>();
                var list = Bases.All;
                for (var b = 0; b < list.Count; b++)
                    foreach (var altar in list[b].Altars) byAltar[altar.Entity.Value] = b;
                for (var i = 0; i < all.Count; i++) baseOf[i] = byAltar.TryGetValue(all[i].Altar.Value, out var b) ? b : list.Count + i;
                fromGame = true;
            }
        }
        catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException) { }
        if (!fromGame)
        {
            var boxes = all.Select(b => new ZoneBox(b.Center.X, b.Center.Y, b.Center.Z, b.Half.X, b.Half.Y, b.Half.Z)).ToArray();
            var groups = PreviewGeometry.GroupByTouch(boxes, all.Select(b => b.Abandoned).ToArray());
            Array.Copy(groups, baseOf, groups.Length);
        }

        // the nearest zones, with base keys 0..n-1 in the order they come
        var near = Enumerable.Range(0, all.Count)
            .Select(i => (i, d: PreviewGeometry.Horizontal(all[i].Center, point) - Math.Max(all[i].Half.X, all[i].Half.Z)))
            .Where(t => t.d <= PreviewGeometry.ZoneRadius).OrderBy(t => t.d).Take(PreviewGeometry.MaxZones).Select(t => t.i).ToList();
        var keys = new Dictionary<int, ushort>();
        var names = new List<string>();
        var zones = new List<PreviewZoneWire>();
        foreach (var i in near)
        {
            var b = all[i];
            if (!keys.TryGetValue(baseOf[i], out var key))
            {
                key = (ushort)keys.Count;
                keys[baseOf[i]] = key;
                names.Add("");
            }
            if (names[key].Length == 0 && AltarName(b.Altar) is { Length: > 0 } name) names[key] = name;
            zones.Add(new PreviewZoneWire(b.Altar.Value, b.Center, b.Half, b.Abandoned, key, positions[i] ?? b.Center));
        }
        var (altars, allowed) = AltarCountNow();
        return new PreviewZones(seq, point, MergedZonesNow() > AltarCap, altars, allowed, offset, NewAltarSizes(), zones.ToArray(),
            names.ToArray());
    }

    /// <summary>The ground under a pinned spot and what the server can tell of it (tick thread).</summary>
    private PreviewProbe ProbeAt(uint seq, WorldPosition point, EntityId player)
    {
        const double Above = 30, Down = 60;  // a pinned altar moves at most 16 m: hills within 30 m up or down
        var r = Queries.GroundBelow(point with { Y = point.Y + Above }, Down);
        var ground = r.Ok && r.Hit is not null;
        var at = ground ? r.Hit!.Position : point;
        var me = AltarPosition(player);
        var distance = me is { } p ? (float)p.DistanceTo(at) : -1f;
        var (altars, allowed) = AltarCountNow();
        return new PreviewProbe(seq, ground, at, PreviewGeometry.Judge(ground, Math.Max(0, distance), altars, allowed), distance);
    }

    /// <summary>The world's Flame Altars now and the number its Flame level allows (as the window shows them), -1 unknown.</summary>
    private static (int Altars, int Allowed) AltarCountNow()
    {
        var flame = WorldProgress.Available ? WorldProgress.Flame : null;
        if (flame is null) return (-1, -1);
        var limits = WorldProgress.LimitsAt(flame.Level);
        var allowed = limits is null ? -1
            : AltarLimitHook.Installed ? AltarLimitHook.Answer((uint)flame.Level, limits.Altars) : Math.Min(limits.Altars, AltarCap);
        return (flame.Altars, allowed);
    }

    /// <summary>A new altar's full zone size at altar levels 1 to 5, as this server's game runs with them.</summary>
    private static Vector3[] NewAltarSizes()
    {
        try
        {
            if (Build.BaseLimits is { EffectiveSizes.Count: > 0 } limits)
            {
                var by = new Vector3[PreviewGeometry.Levels];
                foreach (var s in limits.EffectiveSizes)
                    if (s.AltarLevel is >= 1 and <= PreviewGeometry.Levels && PreviewWire.Size(s.Size)) by[s.AltarLevel - 1] = s.Size;
                if (by.All(PreviewWire.Size)) return by;
            }
        }
        catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException) { }
        var area = AreaNow();
        if (area.Length >= PreviewGeometry.Levels && area.Take(PreviewGeometry.Levels).All(m => m is > 0 and <= 512))
            return area.Take(PreviewGeometry.Levels).Select(m => new Vector3(m)).ToArray();
        return PreviewGeometry.GameSizes.ToArray();
    }

    private static WorldPosition? AltarPosition(EntityId entity)
    {
        try { return World.Available ? World.Position(entity) : null; }
        catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException) { return null; }
    }

    /// <summary>The name a player gave the altar (its Rename), cut to fit the message; null when it has none or names
    /// cannot be read here.</summary>
    private static string? AltarName(EntityId altar)
    {
        try { return Items.ContainerNamesAvailable && PreviewWire.Cut(Items.ContainerName(altar)) is { Length: > 0 } n ? n : null; }
        catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException or NotSupportedException) { return null; }
    }
}
