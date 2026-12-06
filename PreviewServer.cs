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

    /// <summary>Asks a player may send per second, by kind (PreviewGeometry.cs).</summary>
    private readonly PreviewRate _previewRate = new();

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
        if (player.IsNone || !IsServerSide || !_previewRate.Allow(player.Value, m.Kind, Environment.TickCount64)) return;
        try
        {
            if (m.Kind == PreviewAskKind.Probe) PreviewSend(player, ProbeAt(m.Seq, m.Point, player, m.Sink));
            // only around the asking player's character (the preview asks around its crosshair or its pin): no scan of
            // the world's bases from afar; the client keeps what it had and asks again
            else if (PreviewGeometry.ZonesAllowed(AltarPosition(player), m.Point)) PreviewSend(player, ZonesNear(m.Seq, m.Point));
        }
        catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException or NotSupportedException or ArgumentException)
        {
            if (!_previewAskWarned)
            {
                _previewAskWarned = true;
                Log.Warn($"More Flame Altars: the placement preview could not answer {NameOf(player)} ({e.Message}); the preview shows less");
            }
            if (m.Kind == PreviewAskKind.Probe)
                PreviewSend(player, new PreviewProbe(m.Seq, false, m.Point, ProbeVerdict.Unknown, -1, ReachSaid()));
        }
    }

    private bool _previewAskWarned;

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

    /// <summary>The host's own player, asked from its game: whether it holds a Flame Altar now, and whether its character
    /// is dead (tick thread).</summary>
    private void TellHostHolding(EntityId player)
    {
        if (!IsLocalHost(player)) return;
        bool holding, dead;
        string? busy;
        var session = Client.ServerWorldSession;
        try
        {
            holding = Players.Find(player)?.HeldItem.Id == PreviewGeometry.FlameAltarItem;
            var state = PlayerStates.Read(player);
            dead = state?.Is(PlayerStateId.Dead) == true;
            busy = state is null ? "your character's state cannot be read in this game's own server part" : InspectBusy(state.Check);
        }
        catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException or NotSupportedException) { return; }
        Client.Post(() =>
        {
            if (session != Client.ServerWorldSession || player != Client.LocalPlayer) return;
            OnPreviewHolding(holding);
            _pvDead = dead;
            _pvInspectIdle = busy is null;
            _pvInspectWhy = busy ?? "";
            _pvInspectAt = Environment.TickCount64;
        });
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
            names.ToArray(), ReachSaid());
    }

    /// <summary>The reach this server tells its players (0.5.2): the one its game places a Flame Altar within now.</summary>
    private float ReachSaid() => (float)PreviewGeometry.SessionReach(ReachNow());

    /// <summary>The ground under a pinned spot and what the server can tell of it (tick thread). The ray goes only within
    /// <see cref="PreviewGeometry.ProbeRadius"/> of the asking player's character. The reach is judged to the altar,
    /// <paramref name="sink"/> metres under the ground found (0.5.7; 0 from older clients, which placed at the ground).</summary>
    private PreviewProbe ProbeAt(uint seq, WorldPosition point, EntityId player, double sink = 0)
    {
        // a ground ray only near the asking player's character, and none where the server can't say where it is
        var me = AltarPosition(player);
        var reach = ReachSaid();
        if (PreviewGeometry.ProbeRefusal(seq, point, me, reach) is { } refused) return refused;
        // from just above the pin's last ground (a floor under a roof stays the floor), from higher up only where that ray
        // starts inside the ground (PreviewGeometry.GroundLow)
        var r = Queries.GroundBelow(point with { Y = point.Y + PreviewGeometry.GroundLow }, PreviewGeometry.GroundReach);
        var read = PreviewGeometry.ReadLowRay(r.Ok, r.Hit?.Distance);
        if (read == GroundRead.Higher) r = Queries.GroundBelow(point with { Y = point.Y + PreviewGeometry.GroundHigh }, PreviewGeometry.GroundReach);
        if (read == GroundRead.Unknown || !r.Ok)  // not known this step: the pin keeps its height and asks again
            return new PreviewProbe(seq, false, point, ProbeVerdict.Unknown, (float)me!.Value.DistanceTo(point), reach);
        var ground = r.Hit is not null;
        var at = ground ? r.Hit!.Position : point;
        // the answer carries the ground (the pin's height); the distance is to where the altar goes
        var distance = (float)me!.Value.DistanceTo(PreviewGeometry.Sunk(at, sink));
        var (altars, allowed) = AltarCountNow();
        // judged by the reach this server's game runs with (its item data), which the answer carries
        return new PreviewProbe(seq, ground, at, PreviewGeometry.Judge(ground, distance, altars, allowed, reach), distance, reach);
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

    /// <summary>Where an entity (an altar, a player's character) is in the server's world; null when it can't be read.</summary>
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
