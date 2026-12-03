// SPDX-License-Identifier: MIT
using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;
using MoreFlameAltars;

internal static class ReleaseChecks
{
    public static int Run()
    {
        var n = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("release: " + name);
            n++;
        }
        var repo = new DirectoryInfo(AppContext.BaseDirectory);
        while (repo is not null && !File.Exists(Path.Combine(repo.FullName, "MoreFlameAltars.csproj"))) repo = repo.Parent;
        Check(repo is not null, "the source worktree is available for release checks");
        var root = repo!.FullName;
        var project = XDocument.Load(Path.Combine(root, "MoreFlameAltars.csproj"));
        Check(project.Descendants("Version").Single().Value == "0.5.5", "the project version is 0.5.5");
        Check(project.Descendants("KilnDependency").Single(e => (string?)e.Attribute("Include") == "kiln")
            .Attribute("Version")!.Value == ">=0.2.0-dev.32.14", "the project requires Kiln dev.32.14 or newer");
        var assembly = typeof(MoreFlameAltarsMod).Assembly;
        Check(assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0] == "0.5.5",
            "the built mod version is 0.5.5");
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "bin", configuration, "net10.0", "kiln.mod.json")));
        var mod = manifest.RootElement;
        Check(mod.GetProperty("version").GetString() == "0.5.5" && mod.GetProperty("side").GetString() == "both",
            "the generated manifest is 0.5.5 on both sides");
        Check(mod.GetProperty("dependencies").GetProperty("kiln").GetString() == ">=0.2.0-dev.32.14",
            "the generated manifest enforces the Kiln guard dependency floor");
        var changelog = Path.Combine(root, "CHANGELOG.md");
        Check(File.Exists(changelog), "CHANGELOG.md has the 0.5.5 player-facing release notes");
        var notes = File.ReadAllText(changelog);
        Check(notes.Contains("## 0.5.5"), "the changelog has a 0.5.5 entry");
        var entry = notes.Split("## 0.5.5", 2)[1].Split("\n## ", 2)[0];
        entry = string.Join(" ", entry.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Check(entry.Contains("HadToRegister") && entry.Contains("0.5.2") && entry.Contains("0.5.4") &&
              entry.Contains("guard for bases with more than 32 Flame Altars could not be installed") &&
              entry.Contains("already fixed") && entry.Contains("permanent") && entry.Contains("Kiln's built-in guard") &&
              entry.Contains("follows game updates"), "0.5.5 includes the requested HadToRegister warning history and permanent fix");
        return n;
    }
}
