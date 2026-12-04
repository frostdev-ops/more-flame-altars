// SPDX-License-Identifier: MIT
// 0.5.6, a placed altar's build area seen from above: what a player's game is sent for it. With a bot player in the world
// (Kiln's tools/labbot), this places three Flame Altars near it through the game's building helper: A 8 m east of the
// player, B 30 m east of A (their level 1 areas overlap: one base) and C 70 m west of A (a base of its own, its area
// 30 m from A's at the game's 40 m). It logs "placedView:" lines and writes kiln/data/mfa-labtest-placed.json with their
// ids and positions. A lab script then asks the server for the zones near A as that player's game (a lab peer standing in
// for it) and reads the answer with the mod's own code (tests/Offline --lab-zones). Without a player it is skipped.
// Run it alone: kiln test more-flame-altars-labtest Placed_altars --server <lab>.
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreFlameAltars.LabTest;

public sealed class PlacedAltarTests
{
    private static readonly string StatePath = Path.GetFullPath(Path.Combine("kiln", "data", "mfa-labtest-placed.json"));

    private static void Say(string line) => LabTestMod.Logger?.Info("placedView: " + line);

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private static string P(WorldPosition p) => $"({F(p.X)}, {F(p.Y)}, {F(p.Z)})";

    [KilnTest(Order = 40, TimeoutSeconds = 180)]
    public async Task Placed_altars_near_a_player(TestContext t)
    {
        var player = Players.All.FirstOrDefault();
        if (player is null) Assert.Skip("no player in the world: join a bot player first (tools/labbot)");
        var me = World.Position(player!.Entity) ?? throw new InvalidOperationException($"no position for player {player.Name}");
        Say($"player {player.Name} ({player.Entity}) at {P(me)}");
        var placed = new JsonObject { ["player"] = player.Name, ["entity"] = player.Entity.Value };
        foreach (var (name, dx) in new[] { ("A", 8.0), ("B", 38.0), ("C", -62.0) })
        {
            // the shared ray budget may refuse a ray for a step: a few more steps
            var from = new WorldPosition(me.X + dx, me.Y + 30, me.Z);
            var ground = Queries.GroundBelow(from, 90);
            for (var i = 0; i < 20 && !(ground.Ok && ground.Hit is not null); i++)
            {
                await t.Ticks(2);
                ground = Queries.GroundBelow(from, 90);
            }
            Assert.True(ground.Ok && ground.Hit is not null, $"ground under altar {name} ({F(dx)} m east of the player): {ground}");
            var at = ground.Hit!.Position;
            var altar = Build.PlaceProp("Home_Base_FlameAltar", at, null, 0, new BuildOptions { Flags = BuildFlags.AllowAltars | BuildFlags.InBases });
            Assert.False(altar.IsNone, $"the game's building helper placed altar {name} at {P(at)}");
            await t.Until(() => Build.Bases.Any(b => b.Altar == altar), TimeSpan.FromSeconds(60));
            var zone = Build.Bases.First(b => b.Altar == altar);
            var pos = World.Position(altar) ?? at;
            placed[name] = new JsonObject
            {
                ["altar"] = altar.Value, ["x"] = pos.X, ["y"] = pos.Y, ["z"] = pos.Z,
                ["cx"] = zone.Center.X, ["cy"] = zone.Center.Y, ["cz"] = zone.Center.Z, ["side"] = zone.Half.X * 2,
            };
            Say($"altar {name} {altar}: at {P(pos)}, zone centre {P(zone.Center)}, {F(zone.Half.X * 2)} x {F(zone.Half.Y * 2)} x {F(zone.Half.Z * 2)} m");
        }
        Directory.CreateDirectory(Path.GetDirectoryName(StatePath)!);
        // The host's inspection gate must read every named state on this server build (unknown states disable it).
        // The client uses the same named states through its prediction snapshot.
        var mod = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("MoreFlameAltars.MoreFlameAltarsMod"))
            .First(t => t is not null)!;
        var idle = mod.GetMethod("InspectIdle", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        var state = PlayerStates.Read(player.Entity);
        var flags = new[] { PlayerStateId.Dead, PlayerStateId.Spawning, PlayerStateId.InCombat,
            PlayerStateId.InRangeCombat, PlayerStateId.Blocking, PlayerStateId.Dodging, PlayerStateId.InTargetLockCombatMode }
            .ToDictionary(s => s, s => state?.Check(s));
        var states = string.Join(", ", flags.Select(p => $"{p.Key}={p.Value?.ToString() ?? "unknown"}"));
        Assert.True(flags.Values.All(v => v is not null), $"every inspection state is readable ({states})");
        // A lab bot does not acknowledge client replication and can keep Spawning set even after Gameplay Ready.
        // It should then be refused, not mistaken for an idle real player.
        Assert.Equal(flags.Values.All(v => v == false), (bool)idle.Invoke(null, [state])!, $"the inspection gate follows the live states ({states})");
        // Test only managed copies of that snapshot: clear the seven flags, then set each in turn. No game memory is
        // changed. This proves the positive idle path too, despite a bot retaining its spawn flag.
        var nativeField = typeof(PlayerSnapshot).GetField("N", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var clone = typeof(object).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        PlayerSnapshot CopyWith(PlayerStateId? active)
        {
            var copy = (PlayerSnapshot)clone.Invoke(state!, null)!;
            var native = nativeField.GetValue(state)!;
            var pin = System.Runtime.InteropServices.GCHandle.Alloc(native, System.Runtime.InteropServices.GCHandleType.Pinned);
            try
            {
                var values = pin.AddrOfPinnedObject() + (int)System.Runtime.InteropServices.Marshal.OffsetOf(native.GetType(), "Values");
                foreach (var flag in flags.Keys)
                {
                    var raw = (int)PlayerStates.InfoOf(flag)!.Raw;
                    Assert.True(raw is >= 0 and < 64, $"{flag} is a flag in this build");
                    var slot = values + ((ushort)flag >> 8) * sizeof(ulong);
                    var bits = (ulong)System.Runtime.InteropServices.Marshal.ReadInt64(slot) & ~(1UL << raw);
                    if (flag == active) bits |= 1UL << raw;
                    System.Runtime.InteropServices.Marshal.WriteInt64(slot, (long)bits);
                }
            }
            finally { pin.Free(); }
            nativeField.SetValue(copy, native);
            return copy;
        }
        Assert.True((bool)idle.Invoke(null, [CopyWith(null)])!, "known idle flags enable inspection");
        foreach (var flag in flags.Keys)
            Assert.False((bool)idle.Invoke(null, [CopyWith(flag)])!, $"{flag} disables inspection");
        placed["inspectionGate"] = true;
        placed["inspectionStates"] = states;
        File.WriteAllText(StatePath, placed.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        Say($"wrote {StatePath}");
    }
}
