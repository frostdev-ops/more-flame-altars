// SPDX-License-Identifier: MIT
// Regression paths for the 0.5.6 review. These drive the real placed-view step without a game or a camera service.
using System.Reflection;
using Kiln;
using MoreFlameAltars;

internal static class InspectionChecks
{
    public static int Run()
    {
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(MoreFlameAltarsMod);
        var failures = new List<string>();
        var n = 0;
        void Check(bool ok, string what) { if (ok) n++; else failures.Add(what); }
        var at = new WorldPosition(0, 10, 0);
        var altar = new PreviewZone(101, ZoneBox.Around(at, PreviewGeometry.GameSizes[0]), false, 0, at, 1);
        Check(PreviewGeometry.AltarUnder([altar], new WorldPosition(100, 30, 0), 101) is null,
            "an entity id cannot select an altar behind the nearest hit surface");
        Check(PreviewGeometry.AltarUnder([altar], new WorldPosition(0.5, 11, 0), 999) is null,
            "an id the hit must have (an altar's own, PickEntity) refuses another entity's; since 0.5.10 a host passes only altars' ids");
        Check(!PreviewGeometry.ZonesAllowed(null, at), "no zone scan without a known player position");
        var hit = new CrosshairHit { IsHit = true, Position = new WorldPosition(0.5, 11, 0), Entity = new EntityId(101),
            Distance = 7, Sequence = 1 };
        Check(PreviewGeometry.InspectTarget([altar], hit, true) == altar, "fresh host entity and surface agree");
        Check(PreviewGeometry.InspectTarget([altar], hit with { Entity = new EntityId(999) }, false) == altar,
            "a joined client's entity ids need not equal the server's");
        Check(PreviewGeometry.InspectTarget([altar], hit with { Entity = default }, false) is null, "terrain near the foot is not an altar");
        Check(PreviewGeometry.InspectTarget([altar], hit with { IsHit = false }, false) is null, "no crosshair hit");
        Check(PreviewGeometry.InspectTarget([altar], hit with { Age = TimeSpan.FromSeconds(1) }, false) is null, "no stale crosshair");
        Check(PreviewGeometry.InspectTarget([altar], hit with { Distance = 32 }, false) is null, "no hit beyond the game's 31 m trace");
        Check(PreviewGeometry.InspectTarget([altar], hit with { Distance = null }, false) is null, "no unknown trace range");
        var other = altar with { Altar = 202, AltarAt = at with { X = 1 } };
        Check(PreviewGeometry.InspectTarget([altar, other], hit, false) is null, "a joined client's equidistant altars are ambiguous");
        Check(PreviewGeometry.InspectTarget([altar, other], hit, true) == altar, "a host disambiguates by entity");
        foreach (var screen in Enum.GetValues<ScreenKind>())
        {
            Check(MoreFlameAltarsMod.InspectKeysLive(screen, false, true) == (screen == ScreenKind.InGame), "inspection only on the known play screen: " + screen);
            Check(!MoreFlameAltarsMod.InspectKeysLive(screen, true, true), "no inspection under the mod's window: " + screen);
            Check(!MoreFlameAltarsMod.InspectKeysLive(screen, false, false), "combat/unknown state leaves lock-on to the game: " + screen);
        }
        Check(!MoreFlameAltarsMod.InspectIdle(null), "unknown player state never enables inspection");

        // An open view whose last server answer is old must close, even when a far-away player's asks are refused.
        var mod = new MoreFlameAltarsMod();
        var logger = (Logger)Activator.CreateInstance(typeof(Logger), hidden, null, [0UL], null)!;
        var context = (ModContext)Activator.CreateInstance(typeof(ModContext), hidden, null,
            [new ModInfo("more-flame-altars", "More Flame Altars", "0.5.6", ""), logger, ""], null)!;
        typeof(Mod).GetProperty(nameof(Mod.Context))!.SetValue(mod, context);
        void Set(string name, object value) => type.GetField(name, hidden)!.SetValue(mod, value);
        var keysType = type.GetNestedType("PvKeys", BindingFlags.NonPublic)!;
        var keys = Activator.CreateInstance(keysType, true)!;
        var keyCtor = typeof(KeyBinding).GetConstructors(hidden).Single();
        foreach (var f in keysType.GetFields(BindingFlags.Public | BindingFlags.Instance))
            f.SetValue(keys, keyCtor.Invoke(["review." + f.Name, KeyChord.None, null, f.Name, "review", null]));
        Set("_pvKeys", keys);
        Set("_pvScreen", ScreenKind.InGame);
        Set("_pvCamFailed", true);
        Set("_pvZonesNext", long.MaxValue); // no native network call: a server that stops answering
        var placedType = type.GetNestedType("PvPlaced", BindingFlags.NonPublic)!;
        var placed = Activator.CreateInstance(placedType, true)!;
        placedType.GetField("Altar")!.SetValue(placed, 101u);
        placedType.GetField("Zone")!.SetValue(placed, altar);
        placedType.GetField("View")!.SetValue(placed, new PinView(at, PreviewGeometry.GameSizes));
        placedType.GetField("Opened")!.SetValue(placed, 1L);
        var msg = new PreviewZones(1, at, false, 1, 16, default, PreviewGeometry.GameSizes,
            [new PreviewZoneWire(101, at, new System.Numerics.Vector3(20), false, 0, at)], ["Home"], 32);
        type.GetMethod("OnPreviewZones", hidden)!.Invoke(mod, [msg]);
        Set("_pvPlaced", placed);
        Set("_pvScreen", ScreenKind.Other);
        var armed = (HashSet<KeyBinding>)type.GetField("_pvArmed", hidden)!.GetValue(mod)!;
        armed.Add((KeyBinding)keysType.GetField("Up")!.GetValue(keys)!);
        type.GetMethod("SetPinnedKeys", hidden)!.Invoke(mod, null);
        Check(armed.Count == 0, "an unknown screen clears held inspection keys before their bindings are disabled");
        Check(!(bool)type.GetField("_pvPinnedNow", hidden)!.GetValue(mod)!, "an unknown screen disables inspection clicks");
        Set("_pvScreen", ScreenKind.InGame);
        Set("_pvPinnedNow", true);
        Set("_pvCamBusy", true); // a late camera request must be invalidated by closing
        var data = type.GetField("_pvData", hidden)!.GetValue(mod)!;
        var received = (long)data.GetType().GetProperty("At")!.GetValue(data)!;
        type.GetMethod("PlacedStep", hidden)!.Invoke(mod, [received + 20_000, 0.0]);
        Check(type.GetField("_pvPlaced", hidden)!.GetValue(mod) is null, "stale placed view closes and releases its input");
        Check(!(bool)type.GetField("_pvPinnedNow", hidden)!.GetValue(mod)!, "closing disables the click/Escape listener");
        Check(!(bool)type.GetField("_pvCamBusy", hidden)!.GetValue(mod)!, "closing clears a pending camera request");
        Check((int)type.GetField("_pvPinGen", hidden)!.GetValue(mod)! == 1, "closing invalidates late camera completions");
        Check(keysType.GetFields(BindingFlags.Public | BindingFlags.Instance).Select(f => (KeyBinding)f.GetValue(keys)!)
            .Where(b => b.Id is not "review.Toggle" and not "review.Pin" and not "review.PinPad" and not "review.Outlines")
            .All(b => !b.Enabled), "closing disables every pinned movement/zoom/place binding");
        type.GetMethod("OnPreviewZones", hidden)!.Invoke(mod, [msg with { Zones = [] }]);
        Set("_pvPlaced", placed);
        type.GetMethod("PlacedStep", hidden)!.Invoke(mod, [Environment.TickCount64, 0.0]);
        Check(type.GetField("_pvPlaced", hidden)!.GetValue(mod) is null, "a fresh answer without the altar closes its view");
        if (failures.Count > 0) throw new Exception(string.Join("; ", failures));
        return n;
    }
}
