// SPDX-License-Identifier: MIT
// `dotnet run --project tests/Offline -c Release -- --lab-zones <answer.bin> <x,y,z>`: a PreviewZones answer a lab server
// sent a player's game (captured by a lab peer standing in for a bot player), read the way the mod's game reads it (its
// own decoder and OnPreviewZones), then what a placed altar's build area view (0.5.6) makes of a crosshair hit at x,y,z in
// a joined game: the altar it picks, the areas it draws, its words and its neighbours' colours. One JSON object on stdout.
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Kiln;
using MoreFlameAltars;

internal static class LabZones
{
    public static int Run(string[] args)
    {
        if (args.Length < 2) { Console.Error.WriteLine("usage: --lab-zones <answer.bin> <x,y,z>"); return 2; }
        var bytes = File.ReadAllBytes(args[0]);
        var reader = new NetReader(bytes);
        var msg = PreviewZones.Decode(ref reader);
        var xyz = args[1].Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
        var hit = new WorldPosition(xyz[0], xyz[1], xyz[2]);

        // the game's own reading of the answer (OnPreviewZones), on a mod with no game
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var mod = new MoreFlameAltarsMod();
        typeof(MoreFlameAltarsMod).GetMethod("OnPreviewZones", instance)!.Invoke(mod, [msg]);
        var data = typeof(MoreFlameAltarsMod).GetField("_pvData", instance)!.GetValue(mod)!;
        var zones = (PreviewZone[])data.GetType().GetProperty("Zones")!.GetValue(data)!;
        var names = (Dictionary<int, string>)data.GetType().GetProperty("Names")!.GetValue(data)!;

        // Synthetic fresh entity hit, not a game-client ray: a joined game's id is unrelated to the server's.
        var me = PreviewGeometry.InspectTarget(zones, new CrosshairHit { IsHit = true, Position = hit,
            Entity = new EntityId(uint.MaxValue), Distance = 7, Sequence = 1 }, hosting: false);
        object? view = null;
        if (me is not null)
        {
            var (levels, from) = PreviewGeometry.PlacedLevels(me, msg.Sizes);
            var name = names.TryGetValue(me.Base, out var n) ? n : "Flame Altar";
            view = new
            {
                altar = me.Altar, level = me.Level, from, sides = levels.Select(b => Math.Round(Math.Max(b.HX, b.HZ) * 2, 2)).ToArray(),
                headline = PreviewGeometry.PlacedHeadline(name, me),
                baseLine = PreviewGeometry.PlacedBase(me, zones, msg.MergedWorld, k => PreviewGeometry.BaseName(k, names, zones, me.AltarAt)),
                neighbours = zones.Where(z => z.Altar != me.Altar).Select(z => new
                {
                    altar = z.Altar, sameBase = !z.Abandoned && (msg.MergedWorld || z.Base == me.Base),
                    metres = Math.Round(PreviewGeometry.Horizontal(z.AltarAt, me.AltarAt), 1),
                }).ToArray(),
            };
        }
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            seq = msg.Seq, zones = zones.Length, altars = msg.Altars, allowed = msg.AltarsAllowed, reach = msg.Reach,
            sizes = msg.Sizes.Select(s => s.X).ToArray(),
            all = zones.Select(z => new { altar = z.Altar, at = new[] { z.AltarAt.X, z.AltarAt.Y, z.AltarAt.Z }, level = z.Level, key = z.Base }).ToArray(),
            picked = view,
        }));
        return me is null ? 1 : 0;
    }
}
