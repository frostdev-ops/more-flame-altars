// SPDX-License-Identifier: MIT
// 0.5.9: the Flame Altars window is drawn in the classic look again. Kiln draws the windows of a mod made for mod API 0.2.35
// or later (kilnBuild.api, else the floor of apiVersion) in the game look: 21 units per em at the game's UI scale, a frame
// instead of ImGui's title bar. 0.5.7 was built for API 0.2.32, 0.5.8 for 0.2.48, so its 580 x 720 window held about 1.8 times
// the text and the tables were cramped. UiWindowOptions.ClassicLook keeps a window as it was.
using System.Text.Json;
using System.Text.RegularExpressions;
using Kiln;
using MoreFlameAltars;

internal static class WindowLookChecks
{
    /// <summary>The mod API from which Kiln's game look reaches a mod's windows (Kiln's UiBackdrop.Since).</summary>
    private static readonly Version NewLookFrom = new(0, 2, 35);

    /// <summary>Windows, screens and panels the mod creates with options of their own after a look at them in the game look
    /// (the file, and the start of the statement). None: every window takes MoreFlameAltarsMod.WindowOptions().</summary>
    private static readonly (string File, string StatementStart)[] Reviewed = [];

    /// <summary>Ui.AddMenuSection: a page in Kiln's menu, drawn in the look around it for a mod made for 0.2.35 or later (it has
    /// no ClassicLook).</summary>
    private static readonly Regex Creator = new(@"\bUi\.(Window|Screen)\(|\.AddPanel\(|\.AddConfigPage\(|\.AddMenuSection\(");

    /// <summary>The window's own options (MoreFlameAltarsMod.WindowOptions(), or WindowOptions() inside the class), not
    /// new UiWindowOptions().</summary>
    private static readonly Regex OwnOptions = new(@"(?<![\w.])WindowOptions\(\)|\bMoreFlameAltarsMod\.WindowOptions\(\)");

    internal static bool AsksForTheClassicLook(string statement) =>
        OwnOptions.IsMatch(statement) || statement.Contains("ClassicLook = true", StringComparison.Ordinal);

    /// <summary>The mod API a manifest says the mod was built for: kilnBuild.api, else apiVersion (what Kiln's ModApiBuiltFor reads).</summary>
    internal static Version BuiltForApi(string manifest)
    {
        using var doc = JsonDocument.Parse(manifest);
        var m = doc.RootElement;
        var api = m.TryGetProperty("kilnBuild", out var build) && build.TryGetProperty("api", out var built) ? built.GetString() : null;
        api ??= m.GetProperty("apiVersion").GetString();
        return Version.Parse(Regex.Match(api!, @"^\d+\.\d+\.\d+").Value);
    }

    public static int Run()
    {
        var n = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("window look: " + name);
            n++;
        }
        var repo = new DirectoryInfo(AppContext.BaseDirectory);
        while (repo is not null && !File.Exists(Path.Combine(repo.FullName, "MoreFlameAltars.csproj"))) repo = repo.Parent;
        Check(repo is not null, "the source worktree is available");
        var root = repo!.FullName;

        // the window's options: the classic look, and the rest as it was
        var options = MoreFlameAltarsMod.WindowOptions();
#pragma warning disable KILNX033 // the redesign's option: this window stays as it was
        Check(options.ClassicLook, "the window is drawn in the classic look, so it keeps the size and room it had in 0.5.7");
#pragma warning restore KILNX033
        Check(!options.StartOpen && options.Width == 580 && options.Height == 720 && !options.AutoResize,
            "it opens on request, at 580 x 720 pixels as before");
        Check(options.Theme is null && options.Style == UiStyle.Player,
            "it is in the player's look (ClassicLook is ignored with a theme or UiStyle.Kiln)");

        // the guard: from the API on that gets the new look, every window the mod creates asks for the classic one or is reviewed
        Check(BuiltForApi("""{"apiVersion":"0.2.32","kilnBuild":{"api":"0.2.48"}}""") == new Version(0, 2, 48),
            "the guard reads kilnBuild.api first");
        Check(BuiltForApi("""{"apiVersion":"0.2.32"}""") == new Version(0, 2, 32), "and apiVersion when there is none");
        Check(BuiltForApi("""{"apiVersion":"0.2.48-dev.1"}""") == new Version(0, 2, 48), "a pre-release counts as its release");

        Check(AsksForTheClassicLook("Ui.Window(\"Flame Altars\", Draw, WindowOptions())") &&
              AsksForTheClassicLook("Ui.Window(t, Draw, MoreFlameAltarsMod.WindowOptions())") &&
              AsksForTheClassicLook("Ui.Window(t, Draw, new UiWindowOptions { Width = 580, ClassicLook = true })"),
            "the guard takes the window's own options or ClassicLook = true");
        Check(!AsksForTheClassicLook("Ui.Window(t, Draw, new UiWindowOptions())") &&
              !AsksForTheClassicLook("Ui.Screen(t, Draw, new UiScreenOptions())") &&
              !AsksForTheClassicLook("Ui.Window(t, Draw, new UiWindowOptions { ClassicLook = false })") &&
              !AsksForTheClassicLook("Ui.Window(t, Draw)"),
            "the guard does not take new UiWindowOptions(), ClassicLook = false or no options as the classic look");

        var skipped = new[] { "tests", "eml", "bin", "obj", "dist" };
        var creations = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Select(file => (File: Path.GetRelativePath(root, file).Replace('\\', '/'), Text: File.ReadAllText(file)))
            .Where(f => !skipped.Contains(f.File.Split('/')[0]))
            .SelectMany(f => Creator.Matches(f.Text).Select(hit => (f.File,
                Statement: Regex.Replace(f.Text[hit.Index..f.Text.IndexOf(';', hit.Index)], @"\s+", " "))))
            .ToList();
        Check(creations.Any(c => c.File == "AltarsWindow.cs"), "the scan finds the Flame Altars window");

        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        var api = BuiltForApi(File.ReadAllText(Path.Combine(root, "bin", configuration, "net10.0", "kiln.mod.json")));
        if (api >= NewLookFrom)
            foreach (var (file, statement) in creations)
                Check(AsksForTheClassicLook(statement) ||
                      Reviewed.Any(r => r.File == file && statement.StartsWith(r.StatementStart, StringComparison.Ordinal)),
                    $"{file}: built for mod API {api}, this needs UiWindowOptions.ClassicLook (MoreFlameAltarsMod.WindowOptions()) or a review here: {statement}");
        else Check(true, "below mod API 0.2.35 Kiln draws a mod's windows in the classic look anyway");
        return n;
    }
}
