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
        Check(project.Descendants("Version").Single().Value == "0.5.14", "the project version is 0.5.14");
        Check(project.Descendants("KilnDependency").Single(e => (string?)e.Attribute("Include") == "kiln")
            .Attribute("Version")!.Value == ">=0.2.0-dev.32.24", "the project requires Kiln dev.32.24 or newer");
        // 0.5.8 builds on Kiln 0.2.0-dev.32.24's public SDK feed and ships as a .kiln package
        Check(project.Root!.Attribute("Sdk")!.Value == "Kiln.Sdk/0.2.0-dev.32.24", "the mod builds on Kiln.Sdk 0.2.0-dev.32.24");
        var feeds = XDocument.Load(Path.Combine(root, "nuget.config")).Descendants("packageSources").Single().Elements("add")
            .Select(e => (string?)e.Attribute("value")).ToArray();
        Check(feeds.Contains("https://frostdev.io/kiln/downloads/0.2.0-dev.32.24/sdk/feed/index.json") &&
              !feeds.Any(f => f is null || !f.StartsWith("https://", StringComparison.Ordinal)),
            "nuget.config takes Kiln's packages from the public 32.24 feed and names no local folder");
        Check(XDocument.Load(Path.Combine(root, "tests", "Offline", "Offline.csproj")).Descendants("PackageReference")
                .Single(e => (string?)e.Attribute("Include") == "Kiln.Api").Attribute("Version")!.Value == "0.2.0-dev.32.24",
            "the offline checks load Kiln.Api 0.2.0-dev.32.24");
        Check(XDocument.Load(Path.Combine(root, "tests", "LabTest", "LabTest.csproj")).Root!.Attribute("Sdk")!.Value ==
              "Kiln.Sdk/0.2.0-dev.32.24", "the lab check builds on Kiln.Sdk 0.2.0-dev.32.24");
        var assembly = typeof(MoreFlameAltarsMod).Assembly;
        Check(assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0] == "0.5.14",
            "the built mod version is 0.5.14");
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "bin", configuration, "net10.0", "kiln.mod.json")));
        var mod = manifest.RootElement;
        Check(mod.GetProperty("version").GetString() == "0.5.14" && mod.GetProperty("side").GetString() == "both",
            "the generated manifest is 0.5.14 on both sides");
        // 0.5.6: the launcher can tell players a new version is out (Pawz's suggestion), from the GitHub releases (tag
        // v0.5.6, more-flame-altars-0.5.6.zip, as every release since 0.4.2), and links the Nexus page
        Check(mod.GetProperty("url").GetString() == "https://www.nexusmods.com/enshrouded/mods/353", "the manifest's url is the Nexus page");
        var updates = mod.GetProperty("updates");
        Check(updates.GetProperty("provider").GetString() == "github" &&
              updates.GetProperty("repository").GetString() == "frostdev-ops/more-flame-altars" &&
              updates.GetProperty("asset").GetString() == "more-flame-altars-{version}.zip" &&
              (!updates.TryGetProperty("tagPattern", out var tag) || tag.GetString() == "v{version}") &&
              (!updates.TryGetProperty("channel", out var channel) || channel.GetString() == "stable"),
            "the manifest's updates follow the stable GitHub releases of frostdev-ops/more-flame-altars");
        Check(mod.GetProperty("dependencies").GetProperty("kiln").GetString() == ">=0.2.0-dev.32.24",
            "the generated manifest needs Kiln 0.2.0-dev.32.24 (package support and the base menu guard)");
        Check(mod.GetProperty("apiVersion").GetString() == "0.2.48" && mod.GetProperty("boot").GetBoolean(),
            "the generated manifest is for mod API 0.2.48 and keeps the boot phase");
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
        var latest = notes.Split("## 0.5.6", 2);
        Check(latest.Length == 2 && notes.IndexOf("## 0.5.6", StringComparison.Ordinal) < notes.IndexOf("## 0.5.5", StringComparison.Ordinal),
            "the changelog has 0.5.6 above 0.5.5");
        var entry056 = string.Join(" ", latest[1].Split("\n## ", 2)[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Check(entry056.Contains("HadToRegister") && entry056.Contains("F5") && entry056.Contains("build area") && entry056.Contains("Pawz"),
            "0.5.6 thanks HadToRegister for the build area view and Pawz for the update notice");
        // 0.5.7 (HadToRegister): the pinned altar's height and facing
        var newest = notes.Split("## 0.5.7", 2);
        Check(newest.Length == 2 && notes.IndexOf("## 0.5.7", StringComparison.Ordinal) < notes.IndexOf("## 0.5.6", StringComparison.Ordinal),
            "the changelog has 0.5.7 above 0.5.6");
        var entry057 = string.Join(" ", newest[1].Split("\n## ", 2)[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Check(entry057.Contains("HadToRegister") && entry057.Contains("height") && entry057.Contains("facing", StringComparison.OrdinalIgnoreCase) &&
              entry057.Contains("square") && entry057.Contains("0.2.0-dev.32.14"),
            "0.5.7 credits HadToRegister for the height control, says what changed in the facing, and keeps the Kiln floor");
        // 0.5.8 (HadToRegister): the window key and the pin key at a placed altar
        var top = notes.Split("## 0.5.8", 2);
        Check(top.Length == 2 && notes.IndexOf("## 0.5.8", StringComparison.Ordinal) < notes.IndexOf("## 0.5.7", StringComparison.Ordinal),
            "the changelog has 0.5.8 above 0.5.7");
        var entry058 = string.Join(" ", top[1].Split("\n## ", 2)[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Check(entry058.Contains("HadToRegister") && entry058.Contains("window key") && entry058.Contains("F5") &&
              entry058.Contains("kiln.log") && entry058.Contains("0.2.0-dev.32.24"),
            "0.5.8 credits HadToRegister, says what changed for the window key and F5, where the log is, and the Kiln floor");
        Check(entry058.Contains("`.kiln`") && entry058.Contains("kiln/mods/") && entry058.Contains("kiln/config/more-flame-altars.json") &&
              entry058.Contains("folder") && entry058.Contains("0.5.7"),
            "0.5.8 says it ships as one .kiln, how to install it, that settings are kept, that an old folder wins, and what older Kiln uses");
        // 0.5.9 (HTR, Wulfhram): the settings windows of 0.2.31 and 0.5.8 grew when Kiln 32.24 drew them in the game look
        var newest059 = notes.Split("## 0.5.9", 2);
        // an "## Unreleased" entry may stand above it until the next release names it
        var released = notes.StartsWith("# Changelog\n\n## Unreleased\n", StringComparison.Ordinal)
            ? notes.IndexOf("\n## ", notes.IndexOf("## Unreleased", StringComparison.Ordinal), StringComparison.Ordinal) + 1
            : notes.IndexOf("## ", StringComparison.Ordinal);
        Check(newest059.Length == 2 && notes.IndexOf("## 0.5.10", StringComparison.Ordinal) < notes.IndexOf("## 0.5.9", StringComparison.Ordinal) &&
              notes.IndexOf("## 0.5.9", StringComparison.Ordinal) < notes.IndexOf("## 0.5.8", StringComparison.Ordinal),
            "the changelog's 0.5.9 entry stands below 0.5.10 and above 0.5.8");
        var entry059 = string.Join(" ", newest059[1].Split("\n## ", 2)[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Check(entry059.Contains("Flame Altars window") && entry059.Contains("0.5.8") && entry059.Contains("0.5.7") &&
              entry059.Contains("0.2.0-dev.32.24") && entry059.Contains("`.kiln`"),
            "0.5.9 says the Flame Altars window is as it was in 0.5.7 (it changed in 0.5.8), the Kiln floor and how to update");
        // 0.5.10 (HadToRegister): F5 at a placed altar in a world you host, the hint, the view from above facing your way
        var newest0510 = notes.Split("## 0.5.10\n", 2);
        Check(newest0510.Length == 2 && released < notes.IndexOf("## 0.5.10", StringComparison.Ordinal),
            "the changelog keeps 0.5.10 below the new release");
        var entry0510 = string.Join(" ", newest0510[1].Split("\n## ", 2)[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Check(entry0510.Contains("HadToRegister") && entry0510.Contains("F5") && entry0510.Contains("`topView`") &&
              entry0510.Contains("0.2.0-dev.32.24") && entry0510.Contains("`.kiln`"),
            "0.5.10 credits HadToRegister, names F5 and the topView setting, the Kiln floor and how to update");
        var newest0511 = notes.Split("## 0.5.11\n", 2);
        Check(newest0511.Length == 2 && released < notes.IndexOf("## 0.5.11", StringComparison.Ordinal),
            "the changelog keeps 0.5.11 below the new release");
        var entry0511 = string.Join(" ", newest0511[1].Split("\n## ", 2)[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Check(entry0511.Contains("HTR") && entry0511.Contains("hint") && entry0511.Contains("0.2.0-dev.32.24") && entry0511.Contains("`.kiln`"),
            "0.5.11 credits HTR for larger hints and explains how to update");
        var newest0512 = notes.Split("## 0.5.12\n", 2);
        Check(newest0512.Length == 2 && released < notes.IndexOf("## 0.5.12", StringComparison.Ordinal),
            "the changelog keeps 0.5.12 below the new release");
        var entry0512 = string.Join(" ", newest0512[1].Split("\n## ", 2)[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Check(entry0512.Contains("arrow") && entry0512.Contains("0.2.0-dev.32.24") && entry0512.Contains("`.kiln`"),
            "0.5.12 explains the facing-arrow hint and how to update");
        var newest0513 = notes.Split("## 0.5.13\n", 2);
        Check(newest0513.Length == 2 && released < notes.IndexOf("## 0.5.13", StringComparison.Ordinal),
            "the changelog keeps 0.5.13 below the new release");
        var entry0513 = string.Join(" ", newest0513[1].Split("\n## ", 2)[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Check(entry0513.Contains("small pieces") && entry0513.Contains("empty bytes") &&
              entry0513.Contains("0.2.0-dev.32.24") && entry0513.Contains("`.kiln`"),
            "0.5.13 explains the shorter pause at upgrades, the messages' empty bytes, the Kiln it needs and how to update");
        var newest0514 = notes.Split("## 0.5.14\n", 2);
        Check(newest0514.Length == 2 && released == notes.IndexOf("## 0.5.14", StringComparison.Ordinal),
            "the changelog's newest released entry is 0.5.14");
        var entry0514 = string.Join(" ", newest0514[1].Split("\n## ", 2)[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Check(entry0514.Contains("once a second") && entry0514.Contains("0.2.0-dev.32.24") && entry0514.Contains("`.kiln`"),
            "0.5.14 says what the server no longer does, the Kiln it needs and how to update");
        return n;
    }
}
