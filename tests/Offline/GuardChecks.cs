// SPDX-License-Identifier: MIT
// Exercise the real OnLoad warning with Kiln's in-memory capability registry, without native hooks or a game.
using System.Reflection;
using Kiln;
using MoreFlameAltars;

internal static class GuardChecks
{
    public static int Run()
    {
        var n = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("guard warning: " + name);
            n++;
        }
        const BindingFlags statics = BindingFlags.Static | BindingFlags.NonPublic;
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        const string capability = "limits.altar_ui_guard";
        var api = typeof(Mod).Assembly;
        var backend = api.GetType("Kiln.ModsBackend")!.GetProperty("Current")!;
        var previousBackend = backend.GetValue(null);
        var fake = DispatchProxy.Create(api.GetType("Kiln.IModsBackend")!, typeof(OfflineModsProxy));
        var current = typeof(ModContext).GetField("CurrentMod", statics)!;
        var previousContext = current.GetValue(null);
        var configDir = api.GetType("Kiln.KilnPaths")!.GetProperty("Config")!;
        var previousDir = configDir.GetValue(null);
        var snapshot = typeof(Capabilities).GetField("_snapshot", statics)!;
        var previousSnapshot = snapshot.GetValue(null);
        var reset = typeof(Capabilities).GetMethod("Reset", statics)!;
        var report = typeof(Capabilities).GetMethod("Report", statics)!;
        var tmp = Path.Combine(Path.GetTempPath(), "mfa-guard-offline-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        var output = Console.Out;
        var error = Console.Error;
        try
        {
            backend.SetValue(null, fake);
            configDir.SetValue(null, tmp);
            foreach (var side in new[] { ModSide.Client, ModSide.Server })
            foreach (var state in new[] { "missing", "off", "pending", "available" })
            {
                ((OfflineModsProxy)fake).Side = side;
                reset.Invoke(null, null);
                if (state != "missing")
                    report.Invoke(null, [capability,
                        state == "available" ? CapabilityState.Available : state == "pending" ? CapabilityState.Pending : CapabilityState.Unavailable,
                        state == "available" ? CapabilityReason.None : state == "pending" ? CapabilityReason.Session : CapabilityReason.Policy,
                        "test guard " + state]);
                var cfg = Config.Register<MoreFlameAltars.Settings>(name: $"guard-{side.ToString().ToLowerInvariant()}-{state}");
                var logger = (Logger)Activator.CreateInstance(typeof(Logger), instance, null, [0UL], null)!;
                var context = (ModContext)Activator.CreateInstance(typeof(ModContext), instance, null,
                    [new ModInfo("more-flame-altars", "More Flame Altars", "0.5.5", ""), logger, ""], null)!;
                var mod = new MoreFlameAltarsMod();
                typeof(Mod).GetProperty(nameof(Mod.Context))!.SetValue(mod, context);
                typeof(MoreFlameAltarsMod).GetField("_cfg", instance)!.SetValue(mod, cfg);
                current.SetValue(null, context);
                using var logged = new StringWriter();
                Console.SetOut(logged);
                Console.SetError(logged);
                try
                {
                    mod.OnLoad();
                    var warning = logged.ToString().Split('\n').Where(l => l.Contains("Kiln's base menu guard is unavailable")).ToArray();
                    var shouldWarn = side == ModSide.Client && state != "available";
                    Check(warning.Length == (shouldWarn ? 1 : 0), $"{side}/{state}: one unavailable warning on clients only");
                    if (shouldWarn)
                    {
                        Check(warning[0].Contains(Capabilities.Why(capability)) && warning[0].Contains("can crash") &&
                              warning[0].Contains("more than 32 Flame Altars"), $"{state}: the reason and crash risk are clear");
                        Check(state != "missing" || warning[0].Contains("no capability of this name is registered"),
                            "a missing row explains that the capability is not registered");
                    }
                    var beforeTicks = logged.ToString();
                    var checkSettings = typeof(MoreFlameAltarsMod).GetMethod("CheckSettings", instance)!;
                    for (var i = 0; i < 100; i++) checkSettings.Invoke(mod, [default(TickInfo)]);
                    Check(logged.ToString() == beforeTicks, $"{side}/{state}: repeated settings ticks do not repeat the warning");
                }
                finally
                {
                    mod.OnUnload();
                    typeof(ModContext).GetMethod("Retire", instance)!.Invoke(context, null);
                    current.SetValue(null, previousContext);
                    Console.SetOut(output);
                    Console.SetError(error);
                }
            }
        }
        finally
        {
            Console.SetOut(output);
            Console.SetError(error);
            current.SetValue(null, previousContext);
            backend.SetValue(null, previousBackend);
            typeof(Config).GetMethod("Reset", statics)!.Invoke(null, null);
            configDir.SetValue(null, previousDir);
            snapshot.SetValue(null, previousSnapshot);
            Directory.Delete(tmp, recursive: true);
        }
        return n;
    }
}

// The only mod-manager fact OnLoad needs here is the process side. DispatchProxy supplies the internal SDK interface.
public class OfflineModsProxy : DispatchProxy
{
    public ModSide Side { get; set; }
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        targetMethod?.Name == "get_Side" ? Side : throw new NotSupportedException(targetMethod?.Name);
}
