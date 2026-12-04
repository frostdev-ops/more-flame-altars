// SPDX-License-Identifier: MIT
// 0.5.6: a placed altar's build area from above (HadToRegister's ask). Which altar the crosshair is on (the server's id in
// a hosted world, else the altar's position), the areas drawn (its area now, the larger ones of its next levels) and the
// hint's words (its name, level and area; its base, or the nearest other base).
using System.Numerics;
using Kiln;
using MoreFlameAltars;

internal static class PlacedChecks
{
    public static int Run()
    {
        var n = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("placed altar: " + name);
            n++;
        }

        var sizes = PreviewGeometry.GameSizes;  // 40, 80, 120, 160, 160 m
        PreviewZone Altar(uint id, int key, double x, double z, int level = 1, bool abandoned = false, double y = 10) =>
            new(id, ZoneBox.Around(new WorldPosition(x, y + 2, z), sizes[Math.Max(level, 1) - 1]), abandoned, key,
                new WorldPosition(x, y, z), level);

        // ---- which altar the crosshair is on
        var a = Altar(101, 0, 0, 0, level: 3);
        var b = Altar(202, 1, 4, 0);
        var far = Altar(303, 2, 100, 0);
        PreviewZone[] zones = [a, b, far];
        Check(PreviewGeometry.AltarUnder(zones, new WorldPosition(100, 30, 0), 101) == a,
            "a hosted world: the hit entity is the server's altar, wherever the hit point lies");
        Check(PreviewGeometry.AltarUnder(zones, new WorldPosition(0.4, 11.5, 0.3), 0) == a, "a joined game: a hit on the altar's pedestal is that altar");
        Check(PreviewGeometry.AltarUnder(zones, new WorldPosition(0.4, 11.5, 0.3), 999) == a,
            "a hosted world whose hit entity is no altar: the position decides");
        Check(PreviewGeometry.AltarUnder(zones, new WorldPosition(2.6, 11, 0), 0) == b, "between two altars: the nearer one (b at 1.4 m, a at 2.6 m)");
        Check(PreviewGeometry.AltarUnder(zones, new WorldPosition(-2.4, 10, 0), 0) == a, "2.4 m from the altar still counts");
        Check(PreviewGeometry.AltarUnder(zones, new WorldPosition(-2.6, 10, 0), 0) is null, "2.6 m from every altar: none");
        Check(PreviewGeometry.AltarUnder(zones, new WorldPosition(-1, 8.9, 0), 0) is null, "more than a metre below the altar's foot: none");
        Check(PreviewGeometry.AltarUnder(zones, new WorldPosition(-1, 9.1, 0), 0) == a, "just below its foot (the ground it stands on) counts");
        Check(PreviewGeometry.AltarUnder(zones, new WorldPosition(-1, 14.9, 0), 0) == a, "its flame, up to 5 m above its foot, counts");
        Check(PreviewGeometry.AltarUnder(zones, new WorldPosition(-1, 15.1, 0), 0) is null, "a roof above it does not");
        Check(PreviewGeometry.AltarUnder([], new WorldPosition(0, 10, 0), 101) is null, "no zones known: none");

        // ---- the areas drawn: its area now (the server's box), then its next levels' around the same centre
        var (levels, from) = PreviewGeometry.PlacedLevels(a, sizes);
        Check(from == 3 && levels.Length == 5, "a level 3 altar: five levels, drawn from its own (3)");
        Check(levels[2] == a.Box, "its area now is the server's box");
        Check(levels[3] == ZoneBox.Around(a.Box.Centre, sizes[3]) && levels[4] == ZoneBox.Around(a.Box.Centre, sizes[4]),
            "the next levels' areas are around its zone's centre (its altar plus the zone offset)");
        var odd = a with { Level = 0, Box = ZoneBox.Around(a.Box.Centre, new Vector3(57)) };
        (levels, from) = PreviewGeometry.PlacedLevels(odd, sizes);
        Check(from == 1 && levels.Length == 1 && levels[0] == odd.Box, "an area of no known level is drawn alone, as the server sent it");
        (levels, from) = PreviewGeometry.PlacedLevels(Altar(1, 0, 0, 0, level: 5), sizes);
        Check(from == 5 && levels.Length == 5, "a level 5 altar: its own area only (no level after it)");

        // ---- the words
        Check(PreviewGeometry.PlacedHeadline("LakeShire", a) == "LakeShire · level 3 · 120 m build area", "the headline: its name, level and area");
        Check(PreviewGeometry.PlacedHeadline("Flame Altar", odd) == "Flame Altar · 57 m build area", "no level known: the area alone");
        Check(PreviewGeometry.PlacedHeadline("Hollow", a with { Abandoned = true }).EndsWith(" · abandoned"), "an abandoned altar says so");
        string Name(int key) => key switch { 0 => "LakeShire", 1 => "Hollow", _ => "the base 100 m east" };
        var same = new[] { a, b with { Base = 0 }, Altar(404, 0, -60, 0) };
        Check(PreviewGeometry.PlacedBase(a, same, false, Name) == "One base with 2 more altars (amber)", "two more altars in its base");
        Check(PreviewGeometry.PlacedBase(a, [a, b with { Base = 0 }], false, Name) == "One base with 1 more altar (amber)", "one more altar");
        Check(PreviewGeometry.PlacedBase(a, [a, b with { Base = 0, Abandoned = true }, Altar(5, 1, 200, 0)], false, Name) ==
              "A base of its own · nearest other base: Hollow, 120 m away",
            "an abandoned altar in its base does not count; the nearest other base by the gap between areas (200 - 60 - 20)");
        Check(PreviewGeometry.PlacedBase(a, [a], false, Name) == "A base of its own", "no other base near: a base of its own");
        Check(PreviewGeometry.PlacedBase(a, zones, true, Name).StartsWith("Part of the merged base"), "mergeBases: every altar is one base");
        Check(PreviewGeometry.PlacedBase(a with { Abandoned = true }, zones, false, Name).StartsWith("Abandoned"), "an abandoned altar is no base");

        // ---- the setting says how to reach it
        var comment = typeof(MoreFlameAltars.Settings).GetProperty(nameof(MoreFlameAltars.Settings.PlacementPreview))!
            .GetCustomAttributes(typeof(CommentAttribute), false).Cast<CommentAttribute>().Single();
        Check(comment.Text.Contains("Looking at a Flame Altar that stands, F5 shows its build area from above") &&
              comment.Text.Contains("Ctrl+F5 switches both"), "placementPreview's comment says how to see a placed altar's build area");
        return n;
    }
}
