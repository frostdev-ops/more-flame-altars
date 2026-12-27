// SPDX-License-Identifier: MIT
// Red-first check: idle server CheckSettings ticks allocate zero bytes (both skipped ticks and the 1 Hz check).
using System.Reflection;
using Kiln;
using MoreFlameAltars;
using ModSettings = MoreFlameAltars.Settings;

internal static class IdleChecks
{
    private delegate void TickHandler(in TickInfo tick);

    public static int Run()
    {
        var n = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("idle settings check: " + name);
            n++;
        }

        var modType = typeof(MoreFlameAltarsMod);
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        const BindingFlags statics = BindingFlags.Static | BindingFlags.NonPublic;

        var tmp = Path.Combine(Path.GetTempPath(), "mfa-idle-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        var configDir = typeof(Config).Assembly.GetType("Kiln.KilnPaths")!.GetProperty("Config", BindingFlags.Public | BindingFlags.Static)!;
        var previousDir = configDir.GetValue(null);
        var serverSide = modType.GetField("ServerSide", statics)!;
        var previousServerSide = serverSide.GetValue(null);
        configDir.SetValue(null, tmp);
        try
        {
            var cfg = Config.Register<ModSettings>(name: "idle-check");
            var mod = new MoreFlameAltarsMod();
            var logger = (Logger)Activator.CreateInstance(typeof(Logger), instance, null, [0UL], null)!;
            var context = (ModContext)Activator.CreateInstance(typeof(ModContext), instance, null,
                [new ModInfo("more-flame-altars", "More Flame Altars", "0.5.14", ""), logger, ""], null)!;
            typeof(Mod).GetProperty(nameof(Mod.Context))!.SetValue(mod, context);
            modType.GetField("_cfg", instance)!.SetValue(mod, cfg);
            modType.GetField("_observedSettings", instance)!.SetValue(mod, (int[])modType.GetMethod("Saved", statics)!.Invoke(null, [cfg])!);
            serverSide.SetValue(null, (Func<bool>)(() => true));

            var check = (TickHandler)Delegate.CreateDelegate(typeof(TickHandler), mod, modType.GetMethod("CheckSettings", instance)!);
            var nextField = modType.GetField("_nextSettingsCheck", instance)!;
            var tick = default(TickInfo);

            // Warm up JIT and both branches (skipped tick and 1 Hz check tick).
            for (var i = 0; i < 5; i++)
            {
                nextField.SetValue(mod, 0L);
                check(in tick);
                check(in tick);
            }

            // Measure 10 one-second check ticks + 590 skipped ticks (10 s at 60 Hz).
            // Use a separate helper so boxing 0L in reflection isn't counted in the allocation measurement.
            var b0 = GC.GetAllocatedBytesForCurrentThread();
            for (var sec = 0; sec < 10; sec++)
            {
                check(in tick);
                for (var f = 1; f < 60; f++) check(in tick);
            }
            var skippedAllocated = GC.GetAllocatedBytesForCurrentThread() - b0;
            Check(skippedAllocated == 0, $"skipped CheckSettings ticks allocated {skippedAllocated} bytes (expected 0)");

            // Now force 10 one-second check ticks (resetting _nextSettingsCheck outside the measured calls).
            long checkAllocated = 0;
            for (var sec = 0; sec < 10; sec++)
            {
                nextField.SetValue(mod, 0L);
                var before = GC.GetAllocatedBytesForCurrentThread();
                check(in tick);
                checkAllocated += GC.GetAllocatedBytesForCurrentThread() - before;
            }
            Check(checkAllocated == 0, $"1 Hz CheckSettings ticks allocated {checkAllocated} bytes over 10 checks (expected 0)");
        }
        finally
        {
            serverSide.SetValue(null, previousServerSide);
            typeof(Config).GetMethod("Reset", statics)!.Invoke(null, null);
            configDir.SetValue(null, previousDir);
            Directory.Delete(tmp, recursive: true);
        }
        return n;
    }
}
