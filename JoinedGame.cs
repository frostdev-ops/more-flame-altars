// SPDX-License-Identifier: MIT
// A game that joins a server (0.5.3, work-b6's proposal from AlphaNovaLight's report: his friend saw 16 altars where he
// saw 33). Which settings the server decides for its world (the player's own only count in worlds the player hosts) and
// which are this game's own, for the /altars window's two blocks and the log line on joining; the merge state of the
// server next to this game's; and the note when this game built its bases before it could follow the server's merge.
// Pure texts: the callers draw or log them.
namespace MoreFlameAltars;

public sealed partial class MoreFlameAltarsMod
{
    /// <summary>A rule for altars or water sources in words: "at least 16", "the game's + 2, at least 3", "the game's own";
    /// then the cap.</summary>
    internal static string RuleWords(int atLeast, int extra, int cap)
    {
        var parts = new List<string>();
        if (extra > 0) parts.Add($"the game's + {extra}");
        if (atLeast > 1) parts.Add($"at least {Math.Min(atLeast, cap)}");
        return (parts.Count == 0 ? "the game's own" : string.Join(", ", parts)) + $", up to {cap}";
    }

    private static string OnOff(bool on) => on ? "on" : "off";

    /// <summary>The bases merged on one side in words: <paramref name="mergedZones"/> above 16 is one merged base; -1 is a
    /// server that does not say (before 0.5.3).</summary>
    internal static string MergedWords(int mergedZones) =>
        mergedZones < 0 ? "not said (its More Flame Altars is older than 0.5.3)"
        : mergedZones > AltarCap ? $"yes: {mergedZones} altar zones are one base"
        : "no";

    /// <summary>What the server decides for its world, from the state it sent: its running settings (the ones its world
    /// uses), the reach its game places within, and its merged altar zones (-1: not said).</summary>
    internal static IReadOnlyList<(string Name, string Value)> ServerDecides(IReadOnlyList<int> running, float reach, int mergedZones)
    {
        var beyond = running[SettingIndex.BeyondSixteen] != 0;
        return
        [
            ("Flame Altars", RuleWords(running[SettingIndex.Altars], running[SettingIndex.ExtraAltars], beyond ? AltarHardCap : AltarCap)),
            ("More than 16 altars", OnOff(beyond)),
            ("One base past 16 altar zones", OnOff(beyond && running[SettingIndex.MergeBases] != 0)),
            ("Water sources", RuleWords(running[SettingIndex.WaterSources], running[SettingIndex.ExtraWaterSources], WaterCap)),
            ("Build area", running[SettingIndex.BuildArea] <= 100 ? "the game's own (100%)"
                : $"{running[SettingIndex.BuildArea]}% of the game's, each side capped at {SafeBuildAreaMetres} m"),
            ("Placing reach (what the server places)", ReachWords(reach > 0 ? reach : MinReach)),
            ("Bases merged on the server", MergedWords(mergedZones)),
        ];
    }

    /// <summary>What is this game's own while it is joined: the preview's switches, the reach of its own cursor and the
    /// build-area table it started with (each game reads placeReach and buildArea at its own start: see
    /// <see cref="Settings.PlaceReach"/>), and its own merge state.</summary>
    internal static IReadOnlyList<(string Name, string Value)> YourGame(IReadOnlyList<int> booted, bool preview, bool outlines,
        double ownReach, int mergedHere) =>
    [
        ("Placement preview", OnOff(preview)),
        ("Preview outlines", OnOff(outlines)),
        ("Your cursor's placing reach", ReachWords(ownReach) + " (your placeReach at your game's start)"),
        ("Build area in your game's table", $"{Math.Clamp(booted[SettingIndex.BuildArea], 100, BuildAreaCap)}% (your buildArea at your game's start)"),
        ("Bases merged in your game", MergedWords(mergedHere)),
    ];

    /// <summary>The line under the server's block.</summary>
    internal const string ServerDecidesNote =
        "The server decides these for its world. Your own settings for them only count in worlds you host.";

    /// <summary>The line under this game's block.</summary>
    internal const string YourGameNote = "Your game's own, here too. Kiln menu > Mods > More Flame Altars > Config; the reach " +
                                         "and the build area apply from your game's next start.";

    /// <summary>The note when this game built its bases before it could follow the server's merge: the merge hook came in
    /// after the client world was built (the watch was not in at the start) and no rebuild has been seen since. Null when
    /// there is nothing to say.</summary>
    internal static string? RejoinNote(bool serverMerges, bool mergeOn, int knownSystems, bool watchLate) =>
        serverMerges && mergeOn && watchLate && knownSystems == 0
            ? "Rejoin to see the server's merged bases: this game built its bases before it could follow the server's merge."
            : null;

    /// <summary>The server's merge and this game's differ: what the window says (null when they agree or the server does
    /// not say). <paramref name="canFollow"/>: this game's merge hooks are in (BaseMergeHook.Installed); without them it
    /// never follows, and rejoining does not help.</summary>
    internal static string? MergeMismatch(int serverMerged, int mergedHere, string? rejoin, bool canFollow)
    {
        if (serverMerged < 0 || (serverMerged > AltarCap) == (mergedHere > AltarCap)) return null;
        if (serverMerged > AltarCap && !canFollow)
            return $"The server's {serverMerged} altar zones are one base, but your game could not switch its merge on (kiln.log " +
                   "says why), so it keeps the game's separate bases.";
        if (serverMerged > AltarCap)
            return rejoin ?? $"The server's {serverMerged} altar zones are one base, your game's are not merged yet: it follows " +
                             "at its next rebuild of its bases (a moment after joining, or when an altar is placed or removed).";
        return "Your game still has a merged base the server no longer has: it follows at its next rebuild of its bases.";
    }

    /// <summary>The log line when a joined game gets the server's state the first time on a connection.</summary>
    internal static string JoinLine(IReadOnlyList<(string Name, string Value)> server, IReadOnlyList<(string Name, string Value)> mine) =>
        "More Flame Altars: joined a server. The server decides: " + string.Join("; ", server.Select(r => $"{r.Name} {r.Value}")) +
        ". Your game's own: " + string.Join("; ", mine.Select(r => $"{r.Name} {r.Value}")) +
        ". Your own settings for the server's ones only count in worlds you host.";
}
