// SPDX-License-Identifier: MIT
using System.IO.Compression;
using System.Text.Json;

/// <summary>Since 0.5.8 the mod ships as one .kiln: what KilnPack wrote to dist/ (run it before these checks, README "Development").</summary>
internal static class PackageChecks
{
    /// <summary>Every entry of the .kiln: the manifest at its root, the mod's assembly and symbols, its icon, and the
    /// symbol fragments Kiln loads for it (Symbols.LoadShipped). Nothing else: no eml/ (0.1.0's start-up data version),
    /// no sources, no settings.</summary>
    internal static readonly string[] Entries =
        ["MoreFlameAltars.dll", "MoreFlameAltars.pdb", "kiln.mod.json", "mod-icon.png", "sigdb/client.json", "sigdb/server.json"];

    public static int Run()
    {
        var n = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("package: " + name);
            n++;
        }
        var repo = new DirectoryInfo(AppContext.BaseDirectory);
        while (repo is not null && !File.Exists(Path.Combine(repo.FullName, "MoreFlameAltars.csproj"))) repo = repo.Parent;
        Check(repo is not null, "the source worktree is available for package checks");
        var root = repo!.FullName;
        var kiln = Path.Combine(root, "dist", "more-flame-altars-0.5.13.kiln");
        Check(File.Exists(kiln), "dist/more-flame-altars-0.5.13.kiln is there (dotnet build -c Release -t:KilnPack -p:KilnPackageOutputPath=dist/ first)");

        using (var package = ZipFile.OpenRead(kiln))
        {
            var names = package.Entries.Select(e => e.FullName).ToArray();
            Check(names.Order(StringComparer.Ordinal).SequenceEqual(Entries.Order(StringComparer.Ordinal)),
                $"the .kiln holds exactly {string.Join(", ", Entries)} (it holds {string.Join(", ", names)})");
            Check(names.Distinct(StringComparer.OrdinalIgnoreCase).Count() == names.Length && names.All(e => !e.Contains('\\')),
                "no entry twice, every path with /");
            Check(!names.Any(e => e.StartsWith("eml/", StringComparison.OrdinalIgnoreCase) || e.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)),
                "the EML-format 0.1.0 version stays out of the .kiln");

            using var manifest = JsonDocument.Parse(package.GetEntry("kiln.mod.json")!.Open());
            var mod = manifest.RootElement;
            Check(mod.GetProperty("id").GetString() == "more-flame-altars" &&
                  mod.GetProperty("name").GetString() == "More Flame Altars" &&
                  mod.GetProperty("version").GetString() == "0.5.13" &&
                  mod.GetProperty("license").GetString() == "MIT",
                "the packed manifest is More Flame Altars 0.5.13 (MIT), at the package's root");
            Check(mod.GetProperty("boot").GetBoolean() && mod.GetProperty("side").GetString() == "both" &&
                  mod.GetProperty("clients").GetString() == "mod" && mod.GetProperty("advanced").GetBoolean(),
                "the packed manifest keeps the boot phase (the balancing-table patch), both sides, players need it, advanced hooks");
            Check(mod.GetProperty("apiVersion").GetString() == "0.2.48" &&
                  mod.GetProperty("dependencies").GetProperty("kiln").GetString() == ">=0.2.0-dev.32.24",
                "the packed manifest needs mod API 0.2.48 and Kiln 0.2.0-dev.32.24");
            Check(mod.GetProperty("entryAssembly").GetString() == "MoreFlameAltars.dll", "the entry assembly is in the package");
            Check(mod.GetProperty("url").GetString() == "https://www.nexusmods.com/enshrouded/mods/353",
                "the packed manifest links the Nexus page");
            var updates = mod.GetProperty("updates");
            Check(updates.GetProperty("provider").GetString() == "github" &&
                  updates.GetProperty("repository").GetString() == "frostdev-ops/more-flame-altars" &&
                  updates.GetProperty("asset").GetString() == "more-flame-altars-{version}.zip" &&
                  (!updates.TryGetProperty("tagPattern", out var tag) || tag.GetString() == "v{version}") &&
                  (!updates.TryGetProperty("channel", out var channel) || channel.GetString() == "stable"),
                "the packed manifest's updates follow the stable GitHub releases of frostdev-ops/more-flame-altars");

            // the package is this build: its assembly is the Release build's, byte for byte (deterministic build)
            var built = Path.Combine(root, "bin", "Release", "net10.0", "MoreFlameAltars.dll");
            using var packed = new MemoryStream();
            using (var dll = package.GetEntry("MoreFlameAltars.dll")!.Open()) dll.CopyTo(packed);
            Check(File.Exists(built) && packed.ToArray().AsSpan().SequenceEqual(File.ReadAllBytes(built)),
                "the .kiln's MoreFlameAltars.dll is the current Release build's (run KilnPack again after a change or a commit)");
            foreach (var shipped in new[] { "mod-icon.png", "sigdb/client.json", "sigdb/server.json" })
            {
                using var bytes = new MemoryStream();
                using (var entry = package.GetEntry(shipped)!.Open()) entry.CopyTo(bytes);
                Check(bytes.ToArray().AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(root, shipped))),
                    $"the packed {shipped} is the repo's");
            }
        }

        // the release zip (GitHub asset and Nexus file) holds only the .kiln, unchanged
        var zip = Path.Combine(root, "dist", "more-flame-altars-0.5.13.zip");
        Check(File.Exists(zip), "dist/more-flame-altars-0.5.13.zip is there");
        using (var release = ZipFile.OpenRead(zip))
        {
            Check(release.Entries.Count == 1 && release.Entries[0].FullName == "more-flame-altars-0.5.13.kiln",
                "the release zip holds only more-flame-altars-0.5.13.kiln");
            using var inner = new MemoryStream();
            using (var entry = release.Entries[0].Open()) entry.CopyTo(inner);
            Check(inner.ToArray().AsSpan().SequenceEqual(File.ReadAllBytes(kiln)), "the zip's .kiln is dist's .kiln");
        }
        return n;
    }
}
