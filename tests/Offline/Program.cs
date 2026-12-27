// SPDX-License-Identifier: MIT
// Managed regression checks only: no game, native hooks or server is started.
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.InteropServices;
using Kiln;
using MoreFlameAltars;
using ModSettings = MoreFlameAltars.Settings;

// a lab answer read with the mod's own code (LabZones.cs), not the regression checks
if (args is ["--lab-zones", ..]) Environment.Exit(LabZones.Run(args[1..]));

var modType = typeof(MoreFlameAltarsMod);
const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
const BindingFlags statics = BindingFlags.Static | BindingFlags.NonPublic;
var checks = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    checks++;
}
object? Call(object mod, string method, params object?[] args) => modType.GetMethod(method, instance)!.Invoke(mod, args);
MoreFlameAltarsMod OfflineMod()
{
    var mod = new MoreFlameAltarsMod();
    var logger = (Logger)Activator.CreateInstance(typeof(Logger), instance, null, [0UL], null)!;
    var context = (ModContext)Activator.CreateInstance(typeof(ModContext), instance, null,
        [new ModInfo("more-flame-altars", "More Flame Altars", "0.4.1", ""), logger, ""], null)!;
    typeof(Mod).GetProperty(nameof(Mod.Context))!.SetValue(mod, context);
    return mod;
}
void Reject(Action decode, string name)
{
    try { decode(); }
    catch (NetFormatException) { checks++; return; }
    throw new Exception(name);
}
AltarsLimits Limits(AltarsLimits message)
{
    var writer = new NetWriter();
    message.Encode(writer);
    var reader = new NetReader(writer.WrittenSpan);
    return AltarsLimits.Decode(ref reader);
}
AltarsState State(AltarsState message)
{
    var writer = new NetWriter();
    message.Encode(writer);
    var reader = new NetReader(writer.WrittenSpan);
    return AltarsState.Decode(ref reader);
}
AltarsState Snapshot(int altars) => new(false, true, false, true, "", 1, 20, 1, 16, 0, 1,
    [16, 0, 0, 0, 0, 1, 100], [altars, 0, 0, 0, 0, 1, 100], [16, 16], [1, 1], [40, 80, 120, 160, 160]);

foreach (var method in new[] { "SetCommand", "FlameCommand" })
{
    var command = modType.GetMethod(method, instance)!.GetCustomAttribute<CommandAttribute>()!;
    Check(command.Node == "more-flame-altars.manage" && command.Permission == CommandPermission.Admin,
        $"{method} must enforce the window's admin permission node");
}

Check(Limits(new AltarsLimits(true, [1, 16, 32, 128])).ByLevel.SequenceEqual(new byte[] { 1, 16, 32, 128 }), "valid limits up to 128");
Check(Limits(new AltarsLimits(true, [128], true)).Merge, "the merge flag survives the wire");
Check(!Limits(new AltarsLimits(true, [20])).Merge, "no merge unless the server says so");
Reject(() => Limits(new AltarsLimits(true, [129])), "server must not bypass cap 128");
Reject(() => Limits(new AltarsLimits(false, [16], true)), "merged bases without altars above 16");
Reject(() => Limits(new AltarsLimits(false, [17])), "normal server must not bypass cap 16");
Reject(() => Limits(new AltarsLimits(true, [0])), "zero limit");
Reject(() => Limits(new AltarsLimits(true, [])), "empty limits");
Check(State(Snapshot(12)).Saved[0] == 12, "valid state round trip");
Reject(() => State(Snapshot(12) with { WaterByLevel = [] }), "mismatched arrays would crash drawing");
Reject(() => State(Snapshot(12) with { FlameLevel = int.MinValue }), "negative level would index before array");
Reject(() => State(Snapshot(12) with { Saved = [16, 0, 0, 0, 2, 1, 100] }), "boolean must be 0 or 1");
Reject(() => State(Snapshot(12) with { Saved = [16, 0, 0, 0, 1, 2, 100] }), "mergeBases must be 0 or 1");
Check(State(Snapshot(12) with { Saved = [16, 0, 0, 0, 0, 1, 200] }).Saved[6] == 200, "buildArea 200 round trip");
Reject(() => State(Snapshot(12) with { Saved = [16, 0, 0, 0, 0, 1, 201] }), "buildArea 201 is past the cap");
Reject(() => State(Snapshot(12) with { Saved = [16, 0, 0, 0, 0, 1, 99] }), "buildArea below the game's 100");
Check(State(Snapshot(12) with { AreaByAltarLevel = [80, 160, 239, 239, 239] }).AreaByAltarLevel.SequenceEqual(new[] { 80, 160, 239, 239, 239 }),
    "the build area by altar level survives the wire");
Check(State(Snapshot(12) with { AreaByAltarLevel = [] }).AreaByAltarLevel.Length == 0, "an unreadable build area is sent as empty");
Reject(() => State(Snapshot(12) with { AreaByAltarLevel = [-1] }), "a negative build area");
Reject(() => State(Snapshot(12) with { AreaByAltarLevel = new int[17] }), "more build-area levels than the game has room for");
Check(State(Snapshot(128)).Saved[0] == 128, "128 altars round trip");
Reject(() => State(Snapshot(129)), "129 altars is past the cap");

// A result and its state arrive separately; a render frame may run between them.
var window = (UiWindow)Activator.CreateInstance(typeof(UiWindow), instance, null,
    ["offline", (Action<UiDraw>)(_ => { }), new UiWindowOptions { StartOpen = true }, null], null)!;
var uiMod = new MoreFlameAltarsMod();
modType.GetField("_window", instance)!.SetValue(uiMod, window);
Call(uiMod, "OnState", Snapshot(16));
Call(uiMod, "OnResult", new AltarsResult(true, "Saved"));
var edit = modType.GetField("_edit", instance)!;
if (edit.GetValue(uiMod) is null) edit.SetValue(uiMod, Snapshot(16).Saved.Clone()); // an intervening draw
Call(uiMod, "OnState", Snapshot(12));
Check(((int[])edit.GetValue(uiMod)!)[0] == 12, "save response must replace stale edit values");
Call(uiMod, "ResetWindow");
Check(!window.Open && edit.GetValue(uiMod) is null && modType.GetField("_state", instance)!.GetValue(uiMod) is null,
    "leaving a server must close and clear its window");

var root = Path.Combine(Path.GetTempPath(), "mfa-offline-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var paths = typeof(Config).Assembly.GetType("Kiln.KilnPaths")!;
var directory = paths.GetProperty("Config", BindingFlags.Public | BindingFlags.Static)!;
var previous = directory.GetValue(null);
directory.SetValue(null, root);
try
{
    // Load real 0.4.0-shaped files, without asking the player to edit or reset their percentage.
    for (var percent = 150; percent <= 200; percent++)
    {
        var name = $"upgrade-{percent}";
        File.WriteAllText(Path.Combine(root, name + ".json"), System.Text.Json.JsonSerializer.Serialize(
            new ModSettings { Altars = 12, ExtraWaterSources = 3, BuildArea = percent },
            new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase }));
        var upgraded = Config.Register<ModSettings>(name: name);
        Check(upgraded.Value.BuildArea == percent && upgraded.Value.Altars == 12 && upgraded.Value.ExtraWaterSources == 3,
            $"0.4.0 settings at {percent}% load without losing unrelated settings or lower-level scaling");
        var migrated = (ResourcePatchBlock)modType.GetMethod("Patch", statics)!.Invoke(null, [upgraded.Value])!;
        Check(new[] { "x", "y", "z" }.All(axis => migrated.Set[$"buildzoneSizesPerAltarLevel[*].{axis}"].Max == 239),
            $"0.4.0 setting {percent}% is automatically capped on all axes at load");
        var text = (string)modType.GetMethod("BuildAreaWarning", statics)!.Invoke(null, [upgraded.Value.BuildArea])!;
        Check(text.Contains("levels 4-5 are capped at 239 m") && text.Contains("lose saved building blocks"),
            $"0.4.0 setting {percent}% gets the migration warning");
    }
    var cfg = Config.Register<ModSettings>(name: "offline");
    var mod = OfflineMod();
    modType.GetField("_cfg", instance)!.SetValue(mod, cfg);
    (bool Ok, string Text) Save(int[] values) => ((bool, string))Call(mod, "SaveSettings", values)!;
    var before = File.ReadAllText(cfg.FilePath);
    Check(!Save([12, 2, 10, 50, 0, 1, 100]).Ok, "invalid numeric setting must be refused");
    Check(File.ReadAllText(cfg.FilePath) == before, "invalid batch must leave every file value unchanged");
    Check(!Save([12, 2, 10, 5, 2, 1, 100]).Ok, "non-boolean switch must be refused");
    Check(!Save([12, 2, 10, 5, 1, 2, 100]).Ok, "non-boolean mergeBases must be refused");
    Check(!Save([129, 2, 10, 5, 1, 1, 100]).Ok, "129 altars must be refused");
    Check(!Save([12, 2, 10, 5, 1, 1, 201]).Ok, "buildArea 201 must be refused");
    Check(!Save([12, 2, 10, 5, 1, 1, 99]).Ok, "buildArea 99 must be refused");
    Check(File.ReadAllText(cfg.FilePath) == before, "invalid boolean must not partially save");
    Check(!Save([12]).Ok, "short settings must be refused");
    Check(!Save([12, 2, 10, 5, 1, 1]).Ok, "settings without buildArea (a 0.3.0 window) must be refused");
    // The command bypasses the settings window. Check the actual admin reply.
    string SetBeyond(int value) => (string)Call(mod, "SetCommand", null, "beyondSixteen", value)!;
    var enabled = SetBeyond(1);
    Check(enabled.Contains("Back up your world") && enabled.Contains("World Capacity Info > Voxels") &&
          enabled.Contains("before 100%"), "enabling extra altars by command includes the terrain storage warning");
    Check(!SetBeyond(0).Contains("World Capacity Info"), "switching extra altars off does not show the warning");
    Check(Save([128, 127, 10, 5, 1, 0, 200]).Ok, "128 altars with beyondSixteen and buildArea 200 must persist");
    Check(Convert.ToInt32(cfg.Entries.First(e => e.Path == "buildArea").FileValue) == 200, "buildArea 200 is in the file");
    Check(Convert.ToInt32(cfg.Entries.First(e => e.Path == "altars").FileValue) == 128 &&
          !Convert.ToBoolean(cfg.Entries.First(e => e.Path == "mergeBases").FileValue), "128 and mergeBases off are in the file");
    Check(Save([12, 2, 10, 5, 1, 1, 150]).Ok, "valid settings must persist");
    Check(cfg.Value.Altars == 16 && cfg.Value.BeyondSixteen == false && cfg.Value.BuildArea == 100, "restart settings must keep running values");
    var pending = cfg.Entries.ToDictionary(e => e.Path, e => e.FileValue);
    Check(Convert.ToInt32(pending["altars"]) == 12 && Convert.ToBoolean(pending["beyondSixteen"]), "saved values pending restart");

    // Restoring a RequiresRestart entry through TrySet emits no event in dev.28.
    modType.GetField("ServerSide", statics)!.SetValue(null, (Func<bool>)(() => true));
    modType.GetField("_observedSettings", instance)!.SetValue(mod, new int[] { 12, 2, 10, 5, 1, 1, 150 });
    Check(cfg.TrySet("altars", 16, out _), "restore running altar setting");
    Call(mod, "CheckSettings", default(TickInfo));
    Check(((int[])modType.GetField("_observedSettings", instance)!.GetValue(mod)!)[0] == 16,
        "tick fallback observes restoring a restart setting without a config event");

    // A directory at the destination makes the SDK's atomic rename fail, even when running as root.
    var blocked = Path.Combine(root, "blocked.json");
    Directory.CreateDirectory(blocked);
    typeof(ConfigFile).GetProperty("FilePath")!.SetValue(cfg, blocked);
    Check(!Save([14, 2, 10, 5, 1, 1, 100]).Ok, "an SDK write failure must not be reported as saved");
}
finally
{
    typeof(Config).GetMethod("Reset", statics)!.Invoke(null, null);
    directory.SetValue(null, previous);
    Directory.Delete(root, recursive: true);
}
// The hook's answer (AltarLimitHook.Answer): the live rule on the game's number, whatever this start's table holds.
{
    var asm = modType.Assembly;
    var ruleType = asm.GetType("MoreFlameAltars.AltarRule")!;
    var hookType = asm.GetType("MoreFlameAltars.AltarLimitHook")!;
    var rulesType = hookType.GetNestedType("Rules", BindingFlags.NonPublic)!;
    object Rule(int atLeast, int extra, int cap) => Activator.CreateInstance(ruleType, atLeast, extra, cap)!;
    object Rules(object boot, object live) => Activator.CreateInstance(rulesType, boot, live)!;
    var answer = hookType.GetMethod("Answer", statics, [rulesType, typeof(uint), typeof(int)])!;
    int Answer(object rules, uint level, int table) => (int)answer.Invoke(null, [rules, level, table])!;
    var start16 = Rule(16, 0, 16);   // a start with the defaults: the table holds 16 at every level
    Check(Answer(Rules(start16, Rule(32, 0, 32)), 1, 16) == 32, "beyondSixteen switched on in a running start answers 32 at once");
    Check(Answer(Rules(start16, Rule(20, 0, 32)), 12, 16) == 20, "a raised number applies to every level at once");
    Check(Answer(Rules(start16, Rule(1, 0, 16)), 1, 16) == 2, "lowering again answers the game's own number (2 at level 1)");
    Check(Answer(Rules(start16, Rule(1, 2, 32)), 1, 16) == 4, "extraAltars applies to the game's number, not to the raised table");
    Check(Answer(Rules(start16, Rule(32, 0, 32)), 1, 2) == 32, "a start whose boot patch did not run (the game's 2) still answers the rule");
    Check(Answer(Rules(start16, Rule(1, 0, 16)), 1, 5) == 5, "a table that matches neither rule (a game update) is never answered below");
    Check(Answer(Rules(start16, Rule(1, 0, 16)), 1, 20) == 16, "an unknown table value above 16 is answered as the game would: 16");
    Check(Answer(Rules(start16, Rule(32, 0, 32)), 1, 40) == 32, "an unknown table value never takes the answer past the cap of 32");
    Check(Answer(Rules(start16, Rule(32, 0, 32)), 40, 16) == 32, "levels past the list use the last level");
    Check(Answer(Rules(start16, Rule(128, 0, 128)), 1, 16) == 128, "128 altars at Flame level 1");
    Check(Answer(Rules(start16, Rule(1, 127, 128)), 11, 16) == 128, "extraAltars 127 stops at the cap of 128");
    Check(Answer(Rules(Rule(128, 0, 128), Rule(128, 0, 128)), 1, 128) == 128, "a start whose table holds 128 answers 128");
    Check(Answer(Rules(Rule(32, 0, 32), Rule(32, 0, 16)), 3, 32) == 16, "beyondSixteen switched off again caps at 16 at once");
}

// The boot patch: buildArea scales the three sides of buildzoneSizesPerAltarLevel, only above 100, never past the cap.
{
    var patch = modType.GetMethod("Patch", statics)!;
    ResourcePatchBlock? Block(ModSettings s) => (ResourcePatchBlock?)patch.Invoke(null, [s]);
    var area = new[] { "buildzoneSizesPerAltarLevel[*].x", "buildzoneSizesPerAltarLevel[*].y", "buildzoneSizesPerAltarLevel[*].z" };
    var none = new ModSettings { Altars = 1 };
    Check(Block(none) is null, "the lowest settings change nothing (no patch)");
    Check(Block(new ModSettings()) is { } d && !d.Set.Keys.Any(k => k.StartsWith("buildzone")), "buildArea 100 leaves the build area alone");
    var doubled = Block(new ModSettings { Altars = 1, BuildArea = 200 });
    Check(doubled is not null && doubled.Set.Count == 3 && area.All(doubled.Set.ContainsKey), "buildArea 200 alone patches the three sides and nothing else");
    Check(area.All(k => doubled!.Set[k].Mul == 2.0 && doubled.Set[k].Max == 239 && !doubled.Set[k].RaiseOnly && doubled.Set[k].Add is null && doubled.Set[k].Value is null),
        "buildArea 200 must cap every side at 239 m (without RaiseOnly overriding the cap)");
    Check(Block(new ModSettings { Altars = 1, BuildArea = 150 })!.Set[area[0]].Mul == 1.5, "buildArea 150: times 1.5");
    Check(Block(new ModSettings { Altars = 1, BuildArea = 500 })!.Set[area[0]].Mul == 2.0, "a value past the cap is held at 200 (the file's range is checked too)");
    Check(Block(new ModSettings { Altars = 1, BuildArea = 50 }) is null, "a value below 100 never shrinks the game's build area");
    var both = Block(new ModSettings { BuildArea = 120, WaterSources = 10 })!;
    Check(both.Set.ContainsKey("altarsPerFlameLevel[*]") && both.Set.ContainsKey("waterSourcesPerFlameLevel[*]") && both.Set.Count == 5,
        "the build area goes into the same patch as the altars and water sources");
    Check(both.Resource == new Guid("82706b40-61b1-4b8f-8b23-dcec6971bda1") && both.Type == "keen::BalancingTable", "the patch names the balancing table");
    var cap = (int)modType.GetField("BuildAreaCap", statics | BindingFlags.Public)!.GetValue(null)!;
    Check(cap == 200, "the cap is 200 percent");
    var range = typeof(ModSettings).GetProperty("BuildArea")!.GetCustomAttribute<RangeAttribute>()!;
    Check(Convert.ToInt32(range.Min) == 100 && Convert.ToInt32(range.Max) == cap, "the config file's range is 100 to the cap");
    var describe = (string)modType.GetMethod("Describe", statics)!.Invoke(null, [new ModSettings { Altars = 1, BuildArea = 200 }])!;
    Check(describe.Contains("200%") && describe.Contains("80 to 239 m"), $"the words name the percent and the capped sizes ({describe})");

    var preview = modType.GetMethod("BuildAreaAt", statics)!;
    double Preview(int game, int percent) => (double)preview.Invoke(null, [game, percent])!;
    double Apply(ResourceValue rule, double game)
    {
        var value = game * (rule.Mul ?? 1) + (rule.Add ?? 0);
        if (rule.Min is { } min) value = Math.Max(value, min);
        if (rule.Max is { } max) value = Math.Min(value, max);
        if (rule.RaiseOnly) value = Math.Max(value, game);
        if (rule.LowerOnly) value = Math.Min(value, game);
        return value;
    }
    for (var percent = 100; percent <= 200; percent++)
        foreach (var game in new[] { 0, 40, 80, 120, 160, 160 })
            foreach (var axis in area)
            {
                var block = Block(new ModSettings { Altars = 1, BuildArea = percent });
                var actual = block is null ? game : Apply(block.Set[axis], game);
                var expected = Math.Min(239, game * percent / 100.0);
                Check(Math.Abs(actual - expected) < 0.0001 && actual <= 239,
                    $"boot patch: {game} m at {percent}% on {axis} must be {expected} m, not {actual}");
                Check(Math.Abs(Preview(game, percent) - expected) < 0.0001,
                    $"window preview: {game} m at {percent}% must be {expected} m");
            }
    Check(Preview(160, 150) == 239 && Preview(160, 159) == 239 && Preview(160, 160) == 239 && Preview(160, 180) == 239 && Preview(120, 200) == 239,
        "reported 159/160/180 percent settings never reach the unsafe range");
    Check(area.All(k => Apply(doubled!.Set[k], 300) == 239), "the upper bound wins even over an unexpectedly large original side");
    var warning = modType.GetMethod("BuildAreaWarning", statics)!;
    string Warning(int percent) => (string)warning.Invoke(null, [percent])!;
    const string capWarning = "levels 4-5 are capped at 239 m; larger build areas lose saved building blocks in the game";
    Check(Warning(149) == "" && Warning(100) == "", "no clamp warning at safe settings");
    Check(Warning(150) != "", "150% (240 m at levels 4-5) is past the 239 m cap and warns");
    for (var percent = 150; percent <= 200; percent++)
        Check(Warning(percent) == capWarning, $"the clamp warning explains the data-loss risk at {percent}%");
    var logMod = OfflineMod();
    var output = Console.Out;
    var errorOutput = Console.Error;
    using var logged = new StringWriter();
    try
    {
        Console.SetOut(logged);
        Console.SetError(logged);
        Call(logMod, "WarnBuildAreaCap", 149);
        var warned = modType.GetField("_buildAreaCapWarned", instance)!;
        Check(!(bool)warned.GetValue(logMod)!, "a safe setting must not consume the one-time log warning");
        Call(logMod, "WarnBuildAreaCap", 200);
        Check((bool)warned.GetValue(logMod)!, "the unsafe setting triggers the one-time log warning");
        Call(logMod, "WarnBuildAreaCap", 180);
        Check((bool)warned.GetValue(logMod)!, "later unsafe settings keep the warning marked as already logged");
    }
    finally
    {
        Console.SetOut(output);
        Console.SetError(errorOutput);
    }
    Check(logged.ToString().Split(capWarning, StringSplitOptions.None).Length == 2,
        "the server log gets the exact data-loss warning once, not once per settings check");
    var warnedState = State(Snapshot(12) with
    {
        Note = capWarning, Saved = [12, 0, 0, 0, 0, 1, 200], AreaByAltarLevel = [80, 160, 239, 239, 239],
    });
    Check(warnedState.Note == capWarning && warnedState.Saved[6] == 200,
        "the window receives the exact warning even when only the saved setting exceeds the cap");
    var areaText = modType.GetMethod("AreaText", statics)!;
    Check(((string)areaText.Invoke(null, [new int[] { 80, 160, 239, 239, 239 }, 200])!).Contains("80 to 239 m"),
        "the window's running area text shows the real capped sizes");
    Check(((string)areaText.Invoke(null, [Array.Empty<int>(), 200])!).Contains("capped at 239 m"),
        "the window explains the cap even if reflection is unavailable");
    var differs = modType.GetMethod("Differs", statics)!;
    bool Differs(int[] a, int[] b, bool hooked) => (bool)differs.Invoke(null, [a, b, hooked])!;
    Check(Differs([16, 0, 0, 0, 0, 1, 100], [16, 0, 0, 0, 0, 1, 200], hooked: true), "a different build area matters with the hook in");
    Check(!Differs([16, 0, 0, 0, 0, 1, 100], [20, 0, 0, 0, 1, 1, 100], hooked: true), "with the hook in, altar settings follow the server");
}

// mergeBases' BasesContains hook (0.4.3, Wittie2m's report): the game's callers of BasesContains keep their loop index in
// r11 and the point in xmm4/xmm5 across the call, so it is a mid hook at the function's first instruction, never a
// detour, and it gives the game back every register except when it answers for a merged base itself.
{
    var hook = modType.Assembly.GetType("MoreFlameAltars.BaseMergeHook")!;
    var detoured = (string[])hook.GetField("Detoured", statics)!.GetValue(null)!;
    var atEntry = (string)hook.GetField("AtEntry", statics)!.GetValue(null)!;
    Check(atEntry == "BasesContains" && !detoured.Contains(atEntry), "BasesContains gets a mid hook at its entry, not a detour");
    Check(detoured.Order().SequenceEqual(new[] { "BasesAdd", "BasesPoint", "BasesRebuild", "BasesRegion", "BasesWater" }),
        "the rebuild, the add and the other three queries stay detours (no caller of theirs keeps a register across the call)");
    var entry = hook.GetMethod("ContainsEntry", statics)!;
    Check(entry.GetParameters() is [{ ParameterType: { IsByRef: true } t }] && t.GetElementType() == typeof(Registers) && entry.ReturnType == typeof(void),
        "ContainsEntry is a mid-hook handler (ref Registers)");
    var merged = (ConcurrentDictionary<nuint, byte>)hook.GetField("_merged", statics)!.GetValue(null)!;
    const int zones = 20, zoneList = 0x1330;
    static float X(int i) => 100000 + i * 1000;
    var pb = (nuint)Marshal.AllocHGlobal(0x2070);
    var list = (nuint)Marshal.AllocHGlobal(zones * 32);
    try
    {
        Marshal.Copy(new byte[0x2070], 0, (nint)pb, 0x2070);
        for (var i = 0; i < zones; i++)
        {
            float[] box = [X(i), 0, 0, 0, X(i) + 50, 50, 50, 0];
            Marshal.Copy(box, 0, (nint)(list + (nuint)(i * 32)), 8);
        }
        Marshal.WriteIntPtr((nint)(pb + zoneList), (nint)list);
        Marshal.WriteInt64((nint)(pb + zoneList + 8), zones);
        var inLast = Marshal.AllocHGlobal(12);
        var between = Marshal.AllocHGlobal(12);
        Marshal.Copy(new float[] { X(zones - 1) + 25, 25, 25 }, 0, inLast, 3);
        Marshal.Copy(new float[] { X(zones - 1) + 500, 25, 25 }, 0, between, 3);
        Registers Contains(ulong index, nint point)
        {
            var regs = new Registers { Rcx = pb, Rdx = (nuint)index, R8 = (nuint)point, Rax = 0x1234, R11 = 0x5, Rsp = 0x7000, TrampolineRsp = 0x6ff8, Rip = 0x4000 };
            regs.Xmm(4).Fill(0x44);
            regs.Xmm(5).Fill(0x55);
            object?[] args = [regs];
            entry.Invoke(null, args);
            return (Registers)args[0]!;
        }
        bool Untouched(Registers r) => r.Rax == 0x1234 && r.TrampolineRsp == 0x6ff8 && r.Rip == 0x4000;
        bool Kept(Registers r) => r.R11 == 0x5 && r.Xmm(4).ToArray().All(b => b == 0x44) && r.Xmm(5).ToArray().All(b => b == 0x55) &&
                                  r.Rcx == pb && r.R8 != 0;
        try
        {
            Check(Untouched(Contains(0, inLast)) && Kept(Contains(0, inLast)), "a base system that is not merged: the game's own function answers, registers as they were");
            merged[pb] = 0;
            var hit = Contains(0, inLast);
            Check(hit.Rax == 1 && hit.TrampolineRsp == hit.Rsp && hit.Rip == 0x4000 && Kept(hit),
                "merged: a point in the 20th zone is in base 0, answered at once, with r11, xmm4 and xmm5 as the caller left them");
            Check(Untouched(Contains(1, inLast)) && Kept(Contains(1, inLast)), "merged: base 1 is the game's own answer");
            Check(Untouched(Contains(0, between)) && Kept(Contains(0, between)), "merged: a point between zones is the game's own answer");
        }
        finally
        {
            merged.TryRemove(pb, out _);
            Marshal.FreeHGlobal(inLast);
            Marshal.FreeHGlobal(between);
        }
    }
    finally
    {
        Marshal.FreeHGlobal((nint)list);
        Marshal.FreeHGlobal((nint)pb);
    }
}

// mergeBases no longer touches a player's base window lists (0.4.4): the client's two generic resize functions are not
// hooked, and the zone list's resize gives storage of the mod's only to a base system's zone list the rebuild saw.
{
    var hook = modType.Assembly.GetType("MoreFlameAltars.BaseMergeHook")!;
    Check(hook.GetField("UiZones", statics) is null && hook.GetField("UiZoneIndex", statics) is null && hook.GetMethod("InUiInfo", statics) is null,
        "no takeover of the base window's lists is left (0.3.0 to 0.4.3 crashed the game's copies of them past 32 altars)");
    var decide = hook.GetMethod("Decide", statics)!;
    var zonesKind = hook.GetField("BaseZones", statics)!.GetValue(null)!;
    var setEnabled = hook.GetMethod("SetEnabled", BindingFlags.Static | BindingFlags.Public)!;
    var foreign = (nuint)Marshal.AllocHGlobal(0x400);
    try
    {
        Marshal.Copy(new byte[0x400], 0, (nint)foreign, 0x400);
        Marshal.WriteInt64((nint)foreign, (long)(foreign + 0x30));
        Marshal.WriteInt64((nint)(foreign + 8), 16);
        Marshal.WriteInt64((nint)(foreign + 0x10), 16);
        setEnabled.Invoke(null, [true]);
        Check(!(bool)decide.Invoke(null, [foreign, 64UL, zonesKind])! && Marshal.ReadInt64((nint)(foreign + 0x10)) == 16,
            "a list of the game that is no base system's zone list, past its 16: the game's own resize");
    }
    finally
    {
        setEnabled.Invoke(null, [false]);
        Marshal.FreeHGlobal((nint)foreign);
    }
}

// A list of ours that the game destroyed without the resize to 0 (a copy it frees itself, a stack list going out of
// scope) leaves its address behind; the next list there, of the game, must get the game's own resize, and the mod's
// unload must leave it alone too (0.4.3 review).
{
    var hook = modType.Assembly.GetType("MoreFlameAltars.BaseMergeHook")!;
    var decide = hook.GetMethod("Decide", statics)!;
    var zonesKind = hook.GetField("BaseZones", statics)!.GetValue(null)!;
    var setEnabled = hook.GetMethod("SetEnabled", BindingFlags.Static | BindingFlags.Public)!;
    var release = hook.GetMethod("Release", BindingFlags.Static | BindingFlags.Public)!;
    var stale = hook.GetProperty("StaleLists", BindingFlags.Static | BindingFlags.Public)!;
    var zoneLists = (ConcurrentDictionary<nuint, byte>)hook.GetField("_zoneLists", statics)!.GetValue(null)!;
    const int size = 0x2070, zoneList = 0x1330;
    void Put(nuint at, ulong v) => Marshal.WriteInt64((nint)at, (long)v);
    ulong Get(nuint at) => (ulong)Marshal.ReadInt64((nint)at);
    bool Decide(nuint vec, ulong capacity) => (bool)decide.Invoke(null, [vec, capacity, zonesKind])!;
    // a base system's zone list (16 inline boxes at +0x30, no allocator) that the mod takes over
    nuint System()
    {
        var pb = (nuint)Marshal.AllocHGlobal(size);
        Marshal.Copy(new byte[size], 0, (nint)pb, size);
        var vec = pb + zoneList;
        Put(vec, (ulong)(vec + 0x30));
        Put(vec + 8, 16);
        Put(vec + 0x10, 16);
        zoneLists[vec] = 0;
        return pb;
    }
    // then the game reuses the address for another list: its own inline boxes (marked), 3 of 16, an allocator of its own
    void Replace(nuint vec)
    {
        Put(vec, (ulong)(vec + 0x30));
        Put(vec + 8, 3);
        Put(vec + 0x10, 16);
        Put(vec + 0x20, 0x5001);
        Marshal.Copy(Enumerable.Repeat((byte)0xAB, 3 * 32).ToArray(), 0, (nint)(vec + 0x30), 3 * 32);
    }
    bool Untouched(nuint vec)
    {
        var boxes = new byte[3 * 32];
        Marshal.Copy((nint)(vec + 0x30), boxes, 0, boxes.Length);
        return Get(vec) == (ulong)(vec + 0x30) && Get(vec + 8) == 3 && Get(vec + 0x10) == 16 && boxes.All(b => b == 0xAB);
    }
    var a = System();
    var b = System();
    try
    {
        setEnabled.Invoke(null, [true]);
        var va = a + zoneList;
        var vb = b + zoneList;
        Check(Decide(va, 20) && Get(va) != (ulong)(va + 0x30) && Get(va + 0x10) >= 20, "a base system's zone list past 16: the mod's storage");
        var before = (long)stale.GetValue(null)!;
        Replace(va);
        Check(!Decide(va, 20) && Untouched(va),
            "another list at the address of a list of ours: growing within our old room is the game's own resize (no room reported that it lacks)");
        Check(!Decide(va, 8) && Untouched(va), "and shrinking it is the game's own too (our old contents are not copied over its boxes)");
        Check((long)stale.GetValue(null)! == before + 1, "the stale entry is counted once and dropped");
        Check(Decide(vb, 20), "a second system's zone list past 16: the mod's storage");
        Replace(vb);
        release.Invoke(null, []);
        Check(Untouched(vb), "the mod's unload leaves a list that is no longer ours alone");
    }
    finally
    {
        setEnabled.Invoke(null, [false]);
        zoneLists.TryRemove(a + zoneList, out _);
        zoneLists.TryRemove(b + zoneList, out _);
        Marshal.FreeHGlobal((nint)a);
        Marshal.FreeHGlobal((nint)b);
    }
}

// Run independent base-system checks to the end so every failure is listed.
var failures = new List<string>();
void RunPath(string name, Action body)
{
    try { body(); }
    catch (Exception e) { failures.Add($"{name}: {(e is TargetInvocationException { InnerException: { } inner } ? inner.Message : e.Message)}"); }
}

static byte[] Hex(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => Convert.ToByte(t, 16)).ToArray();

// mergeBases sizes the base system's zone list from the world's zones before the game's rebuild copies them. Where the
// world keeps them moved in 27054986/27063612 (+0x15fa278 to +0x15fbe78; 0.5.3 read the old offset there): 0.5.4 reads it
// from the game's copy, which the rebuild calls (bytes read from the exes: the call at rebuild +0x105, the copy's start).
RunPath("the world's zones, read from the game's copy", () =>
{
    var hook = modType.Assembly.GetType("MoreFlameAltars.BaseMergeHook")!;
    var copies = new (string Build, string Copy, long Zones)[]
    {
        ("client 26430625", "48 83 EC 38 48 8B 82 78 A2 5F 01 48 89 44 24 20 48 8B 82 80 A2 5F 01", 0x15fa278),
        ("server 26430253", "48 83 EC 38 48 8B 82 78 A2 5F 01 48 89 44 24 20 48 8B 82 80 A2 5F 01", 0x15fa278),
        ("client 27063612", "48 83 EC 38 48 8B 82 78 BE 5F 01 48 89 44 24 20 48 8B 82 80 BE 5F 01", 0x15fbe78),
        ("server 27054986", "48 83 EC 38 48 8B 82 78 BE 5F 01 48 89 44 24 20 48 8B 82 80 BE 5F 01", 0x15fbe78),
    };
    foreach (var (build, copy, zones) in copies)
        Check(BaseMergeHook.WorldZonesOf(Hex(copy)) == zones, $"{build}: the world's zones at +0x{zones:x}");
    // the rebuild's call of the copy (rebuild +0x105), and where its rel32 lands (the copy above)
    var calls = new (string Build, string Call, long At, long Copy)[]
    {
        ("client 26430625", "4D 89 A5 38 13 00 00 49 8D 8D 30 13 00 00 44 88 64 24 40 E8 E3 E0 54 00 49 8B 9D 38 13 00 00", 0x46dea5, 0x9bbfa0),
        ("client 27063612", "4D 89 A5 38 13 00 00 49 8D 8D 30 13 00 00 44 88 64 24 40 E8 C3 EB 54 00 49 8B 9D 38 13 00 00", 0x473a75, 0x9c2650),
        ("server 26430253", "4D 89 A5 38 13 00 00 49 8D 8D 30 13 00 00 44 88 64 24 40 E8 03 18 45 00 49 8B 9D 38 13 00 00", 0x206615, 0x657e30),
        ("server 27054986", "4D 89 A5 38 13 00 00 49 8D 8D 30 13 00 00 44 88 64 24 40 E8 A3 18 45 00 49 8B 9D 38 13 00 00", 0x20a185, 0x65ba40),
    };
    foreach (var (build, call, at, target) in calls)
        Check(GameCode.TryMatch(BaseMergeHook.ZonesCall, Hex(call), out var h) && at + 0x18 + h["copy"] == target,
            $"{build}: the rebuild's call fits and lands on the copy");
    Check(GameCode.Length(BaseMergeHook.ZonesCopy) == 23, "the copy's pattern covers its first three instructions");
    void Refused(string what, Action<byte[]> change)
    {
        var code = Hex(copies[2].Copy);
        change(code);
        Check(BaseMergeHook.WorldZonesOf(code) == 0, $"the world's zones refused: {what}");
    }
    static void D32(byte[] c, int at, uint v) => BitConverter.TryWriteBytes(c.AsSpan(at, 4), v);
    Check(BaseMergeHook.WorldZonesOf(Hex(copies[2].Copy).AsSpan(0, 22)) == 0, "the world's zones refused: 22 of the 23 bytes");
    Refused("a count that is not right after the pointer", c => D32(c, 19, 0x15fbe88));
    Refused("a misaligned offset", c => { D32(c, 7, 0x15fbe7c); D32(c, 19, 0x15fbe84); });
    Refused("an offset past 256 MB", c => { D32(c, 7, 0x10000000); D32(c, 19, 0x10000008); });
    Refused("a negative offset", c => { D32(c, 7, 0xFFFFFF00); D32(c, 19, 0xFFFFFF08); });
    Refused("another register for the world (rcx for rdx)", c => c[6] = 0x81);
    Refused("another frame (sub rsp, 0x28)", c => c[3] = 0x28);

    // the merge's sizing of the zone list reads the count at the offset read from the game, and nothing without one
    var worldZones = hook.GetField("_worldZones", statics)!;
    var before = hook.GetMethod("BeforeRebuild", statics)!;
    var decide = hook.GetMethod("Decide", statics)!;
    var zonesKind = hook.GetField("BaseZones", statics)!.GetValue(null)!;
    var setEnabled = hook.GetMethod("SetEnabled", BindingFlags.Static | BindingFlags.Public)!;
    var zoneLists = (ConcurrentDictionary<nuint, byte>)hook.GetField("_zoneLists", statics)!.GetValue(null)!;
    const int size = 0x2070, zoneList = 0x1330;
    const long at27063612 = 0x15fbe78;
    var pb = (nuint)Marshal.AllocHGlobal(size);
    var world = (nuint)Marshal.AllocHGlobal((nint)(at27063612 + 16));
    try
    {
        Marshal.Copy(new byte[size], 0, (nint)pb, size);
        var vec = pb + zoneList;
        void Inline()
        {
            Marshal.WriteInt64((nint)vec, (long)(vec + 0x30));   // the game's own 16 inline boxes
            Marshal.WriteInt64((nint)(vec + 8), 16);
            Marshal.WriteInt64((nint)(vec + 0x10), 16);
        }
        Inline();
        Marshal.WriteInt64((nint)(world + 0x15fa278 + 8), 3);    // 0.5.3's offset: another field of the world
        Marshal.WriteInt64((nint)(world + (nuint)at27063612), 0);
        Marshal.WriteInt64((nint)(world + (nuint)at27063612 + 8), 40);
        setEnabled.Invoke(null, [true]);
        Check(BaseMergeHook.WorldZones == 0, "no offset before the watch is in");
        Check((bool)before.Invoke(null, [pb, (nuint)0x10])! && Marshal.ReadInt64((nint)(vec + 0x10)) == 16,
            "without the offset the merge's rebuild does not read the world (a made-up one that would fault) and leaves the sizing to the resize");
        worldZones.SetValue(null, at27063612);
        Check((bool)before.Invoke(null, [pb, world])! && (ulong)Marshal.ReadInt64((nint)(vec + 0x10)) >= 40 &&
              Marshal.ReadInt64((nint)vec) != (long)(vec + 0x30) && Marshal.ReadInt64((nint)(vec + 8)) == 16,
            "27063612: the world's 40 zones at +0x15fbe78 give the zone list room for them before the game copies them (its 16 kept)");
        Check((bool)decide.Invoke(null, [vec, 0UL, zonesKind])! && Marshal.ReadInt64((nint)(vec + 0x10)) == 0,
            "the base system's destructor gives the list back to the game");
    }
    finally
    {
        setEnabled.Invoke(null, [false]);
        worldZones.SetValue(null, 0L);
        zoneLists.TryRemove(pb + zoneList, out _);
        Marshal.FreeHGlobal((nint)pb);
        Marshal.FreeHGlobal((nint)world);
    }
});

// Switching beyondSixteen or mergeBases off while a merge is in effect would split the merged base into the game's 16
// bases while the world runs: refused in the window, /altars set and the config (set back), with the way out.
RunPath("switching the merge off while it is in effect", () =>
{
    var refusal = modType.GetMethod("MergeOffRefusal", statics)!;
    string? Refused(int[] next, int zones) => (string?)refusal.Invoke(null, [next, zones]);
    Check(Refused([16, 10, 0, 0, 0, 1, 100], 33) is { } off && off.Contains("beyondSixteen stays on") && off.Contains("33 altar zones") &&
          off.Contains("16 altar zones or fewer") && off.Contains("kiln/config/more-flame-altars.json"),
        "beyondSixteen off while 33 altar zones are one base: refused, with the reason and the way out");
    // review 0.4.4: a game that hosts its world keeps its settings in Kiln's profile, not in a kiln/config folder
    Check(Refused([16, 10, 0, 0, 0, 1, 100], 33) is { } hosted && hosted.Contains("a world you host") &&
          hosted.Contains("Kiln's menu > Mods > More Flame Altars > Config"),
        "the way out for a world a player hosts names where that player switches it off");
    Check(Refused([16, 10, 0, 0, 0, 0, 100], 255) is { } both && both.Contains("beyondSixteen and mergeBases stay on") &&
          System.Text.Encoding.UTF8.GetByteCount(both) < 1024,
        "the longest refusal fits the window's answer (AltarsResult text, at most 1024)");
    var note = (string)modType.GetMethod("BasesNote", statics)!.Invoke(null, [255, 128, true])!;
    Check(note.Contains("a world you host") && note.Contains("kiln/config/more-flame-altars.json") && note.Length < 1000,
        "the window's note on a merged world names both ways to switch off, for a server and for a hosted world");
    Check(Refused([50, 10, 0, 0, 1, 0, 100], 33) is { } m && m.Contains("mergeBases stays on"), "mergeBases off while merged: refused");
    Check(Refused([16, 10, 0, 0, 1, 1, 100], 33) is null, "fewer altars with both switches on: allowed (only the limit changes)");
    Check(Refused([16, 10, 0, 0, 0, 0, 100], 0) is null, "both off while no base is merged (16 altar zones or fewer): allowed");
    var tmp = Path.Combine(Path.GetTempPath(), "mfa-offline-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(tmp);
    var configDir = typeof(Config).Assembly.GetType("Kiln.KilnPaths")!.GetProperty("Config", BindingFlags.Public | BindingFlags.Static)!;
    var previousDir = configDir.GetValue(null);
    configDir.SetValue(null, tmp);
    var mergedNow = modType.GetField("MergedZonesNow", statics)!;
    var oldMerged = mergedNow.GetValue(null);
    try
    {
        var cfg = Config.Register<ModSettings>(name: "merge-off");
        var mod = OfflineMod();
        modType.GetField("_cfg", instance)!.SetValue(mod, cfg);
        modType.GetField("ServerSide", statics)!.SetValue(null, (Func<bool>)(() => true));
        Check(cfg.TrySet("altars", 50, out _) && cfg.TrySet("extraAltars", 10, out _) && cfg.TrySet("beyondSixteen", true, out _),
            "Katzen_Opa's settings: altars 50, extraAltars 10, beyondSixteen and mergeBases on");
        modType.GetField("_observedSettings", instance)!.SetValue(mod, (int[])modType.GetMethod("Saved", statics)!.Invoke(null, [cfg])!);
        mergedNow.SetValue(null, (Func<int>)(() => 33));
        (bool Ok, string Text) Save(int[] values) => ((bool, string))Call(mod, "SaveSettings", values)!;
        var file = File.ReadAllText(cfg.FilePath);
        var (ok, text) = Save([16, 10, 0, 0, 0, 1, 100]);
        Check(!ok && text.Contains("beyondSixteen stays on") && File.ReadAllText(cfg.FilePath) == file,
            "the window: switching beyondSixteen off while merged is refused and nothing is saved");
        Check(Save([16, 10, 0, 0, 1, 1, 100]).Ok, "the window: lowering the altar settings with both switches on is saved");
        Check(cfg.TrySet("beyondSixteen", false, out _), "the file now says beyondSixteen off (Kiln's menu, or an edit while the server runs)");
        var answer = (string)Call(mod, "ApplyNow")!;
        Check(Convert.ToBoolean(cfg.Entries.First(e => e.Path == "beyondSixteen").FileValue) && answer.Contains("beyondSixteen stays on"),
            "a config change that switches the merge off while it is in effect is set back, with the reason");
        // review 0.4.4: the set-back cannot be written (a config folder the server may not write). The switches still count
        // as on for the live limit (every HookRules caller, a player's disconnect too, reads the file again): above 16 and
        // merged, so the server does not tell its players to un-merge while it stays merged itself
        int LiveCap()
        {
            var rules = Call(mod, "HookRules")!;
            var live = rules.GetType().GetProperty("Live")!.GetValue(rules)!;
            return (int)live.GetType().GetProperty("Cap")!.GetValue(live)!;
        }
        Check(LiveCap() == 128, "merged, both switches on: the live limit goes up to 128");
        Check(cfg.TrySet("beyondSixteen", false, out _), "the file says beyondSixteen off again");
        var folder = Path.GetDirectoryName(cfg.FilePath)!;
        var mode = File.GetUnixFileMode(folder);
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var held = (string)Call(mod, "ApplyNow")!;
            Check(held.Contains("beyondSixteen stays on") && held.Contains("failed") &&
                  !Convert.ToBoolean(cfg.Entries.First(e => e.Path == "beyondSixteen").FileValue),
                "the set-back cannot be written: refused all the same, and the answer says the file still holds off");
            Check(LiveCap() == 128, "the file says off but the merge is held: the live limit stays above 16 (a player's game keeps merging)");
        }
        finally { File.SetUnixFileMode(folder, mode); }
        // the held merge ends (16 altar zones or fewer): the next settings check applies the file's off
        mergedNow.SetValue(null, (Func<int>)(() => 0));
        modType.GetField("_nextSettingsCheck", instance)!.SetValue(mod, 0L);
        modType.GetMethod("CheckSettings", instance)!.Invoke(mod, [default(TickInfo)]);
        Check(LiveCap() == 16, "the held merge has ended: the settings check applies the file's beyondSixteen off");
        Check(cfg.TrySet("beyondSixteen", true, out _), "beyondSixteen on again in the file");
        Check(Save([16, 10, 0, 0, 0, 1, 100]).Ok && !Convert.ToBoolean(cfg.Entries.First(e => e.Path == "beyondSixteen").FileValue),
            "with no base merged, switching beyondSixteen off is saved");
    }
    finally
    {
        mergedNow.SetValue(null, oldMerged);
        typeof(Config).GetMethod("Reset", statics)!.Invoke(null, null);
        configDir.SetValue(null, previousDir);
        Directory.Delete(tmp, recursive: true);
    }
});

// the placement preview (0.5.0): tests/Offline/PreviewChecks.cs
RunPath("placement preview", () => checks += PreviewChecks.Run());
RunPath("the pinned altar's height and facing (0.5.7)", () => checks += HeightChecks.Run());
RunPath("a placed altar's build area (0.5.6)", () => checks += PlacedChecks.Run());
RunPath("0.5.6 inspection review regressions", () => checks += InspectionChecks.Run());

// placeReach (0.5.2): the boot patch, the maths at several reaches, the wire both ways: tests/Offline/ReachChecks.cs
RunPath("placing reach", () => checks += ReachChecks.Run());

// joined games (0.5.3): the merge watch, the rejoin note, the settings split, the merged zones on the wire:
// tests/Offline/JoinedChecks.cs
RunPath("joined games", () => checks += JoinedChecks.Run());

// placeReach in the settings file and the window's saves: an older file gets the default, an older window's seven
// settings keep the saved reach; the server tells its players the reach its game runs with
RunPath("placing reach in the settings", () =>
{
    var tmp = Path.Combine(Path.GetTempPath(), "mfa-offline-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(tmp);
    var configDir = typeof(Config).Assembly.GetType("Kiln.KilnPaths")!.GetProperty("Config", BindingFlags.Public | BindingFlags.Static)!;
    var previousDir = configDir.GetValue(null);
    configDir.SetValue(null, tmp);
    var oldRead = MoreFlameAltarsMod.ReadReach;
    try
    {
        // a 0.5.1 file: no placeReach in it
        File.WriteAllText(Path.Combine(tmp, "reach-051.json"),
            "{ \"altars\": 12, \"extraAltars\": 2, \"waterSources\": 0, \"extraWaterSources\": 0, \"beyondSixteen\": false, " +
            "\"mergeBases\": true, \"buildArea\": 150, \"placementPreview\": true, \"previewOutlines\": false }");
        var upgraded = Config.Register<ModSettings>(name: "reach-051");
        Check(upgraded.Value.PlaceReach == 32 && upgraded.Value.Altars == 12 && upgraded.Value.BuildArea == 150 && !upgraded.Value.PreviewOutlines,
            "a 0.5.1 settings file loads with placeReach 32 and keeps every other value");
        // /altars set writes one setting; the saved check then reads placeReach from that 0.5.1 file too
        Check(upgraded.TrySet("altars", 13, out _), "one setting written into the 0.5.1 file");
        var onDisk = modType.GetMethod("SavedOnDisk", statics)!;
        object?[] diskArgs = [upgraded, null];
        Check((bool)onDisk.Invoke(null, diskArgs)! && System.Text.Json.JsonDocument.Parse(File.ReadAllText(upgraded.FilePath),
                  new System.Text.Json.JsonDocumentOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true })
                  .RootElement.GetProperty("placeReach").GetInt32() == 32,
            $"and the file then holds placeReach, so the save is confirmed ({diskArgs[1]})");
        var cfg = Config.Register<ModSettings>(name: "reach");
        var mod = OfflineMod();
        modType.GetField("_cfg", instance)!.SetValue(mod, cfg);
        (bool Ok, string Text) Save(int[] values) => ((bool, string))Call(mod, "SaveSettings", values)!;
        int InFile() => Convert.ToInt32(cfg.Entries.First(e => e.Path == "placeReach").FileValue);
        Check(Save([16, 0, 0, 0, 0, 1, 100, 48]).Ok && InFile() == 48, "a 0.5.2 window saves placeReach 48");
        Check(cfg.Value.PlaceReach == 32, "and it waits for the next start (the running value stays)");
        var saved = Save([14, 0, 0, 0, 0, 1, 100]);
        Check(saved.Ok && InFile() == 48 && Convert.ToInt32(cfg.Entries.First(e => e.Path == "altars").FileValue) == 14,
            "a 0.5.0/0.5.1 window's seven settings are saved and the saved placeReach stays");
        Check(Save([14, 0, 0, 0, 0, 1, 100, SettingIndex.NotSent]).Ok && InFile() == 48, "a request without the reach (NotSent) keeps it too");
        var before = File.ReadAllText(cfg.FilePath);
        Check(Save([14, 0, 0, 0, 0, 1, 100, 7]) is { Ok: false } low && low.Text.Contains("placeReach") && File.ReadAllText(cfg.FilePath) == before,
            "7 m is refused and nothing is saved");
        Check(!Save([14, 0, 0, 0, 0, 1, 100, 65]).Ok, "65 m is refused");
        Check(Save([14, 0, 0, 0, 0, 1, 100, 8]).Ok && InFile() == 8, "8 m, the game's own, is saved");
        Check(Save([14, 0, 0, 0, 0, 1, 100, 40]) is { Ok: true } named && named.Text.Contains("up to 40 m"), "the save's answer names the reach");

        // the reach the server tells: its game's item data, else this start's boot content, else the game's 8 m
        MoreFlameAltarsMod.ReadReach = () => null;
        var noData = OfflineMod();
        Check(noData.ReachNow() == 8, "nothing to read and no boot content: the game's 8 m");
        modType.GetField("_bootReach", instance)!.SetValue(noData, 32.0);
        Check(noData.ReachNow() == 32, "the item data unreadable, the boot content in with placeReach 32: 32 m");
        var reads = 0;
        MoreFlameAltarsMod.ReadReach = () => { reads++; return 31.5; };
        var withData = OfflineMod();
        Check(withData.ReachNow() == 31.5 && withData.ReachNow() == 31.5 && reads == 1, "the item data's value, read once (boot data does not change)");
        var z = (PreviewZones)Call(withData, "ZonesNear", 3u, new WorldPosition(3000, 850, 1500))!;
        Check(z.Reach == 31.5f, "the zones tell the player the reach this server's game runs with");
        var w = new NetWriter();
        z.Encode(w);
        var r = new NetReader(w.WrittenSpan);
        Check(PreviewZones.Decode(ref r).Reach == 31.5f, "and a player reads it");
        MoreFlameAltarsMod.ReadReach = () => PreviewGeometry.UnlimitedReach;
        Check(((PreviewZones)Call(OfflineMod(), "ZonesNear", 4u, new WorldPosition(3000, 850, 1500))!).Reach == (float)PreviewGeometry.UnlimitedReach,
            "the item's distance check off (another mod): said as no bound");
    }
    finally
    {
        MoreFlameAltarsMod.ReadReach = oldRead;
        typeof(Config).GetMethod("Reset", statics)!.Invoke(null, null);
        configDir.SetValue(null, previousDir);
        Directory.Delete(tmp, recursive: true);
    }
});

// 0.5.2 (HadToRegister): the preview's switch keys (Ctrl+F5, Shift+F5) run on the client tick, the game's main thread. In a
// game that hosts its world (single player too) Kiln's mods tick on the server world's thread, and a config write off it
// throws ("This must run on the tick thread"): 0.5.1 wrote the setting right there, so the key did nothing. The write is
// posted to the mods' tick now: nothing changes on the calling thread, each press flips the value once when it runs.
RunPath("the preview's switches write on the mods' tick", () =>
{
    var tmp = Path.Combine(Path.GetTempPath(), "mfa-offline-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(tmp);
    var configDir = typeof(Config).Assembly.GetType("Kiln.KilnPaths")!.GetProperty("Config", BindingFlags.Public | BindingFlags.Static)!;
    var previousDir = configDir.GetValue(null);
    configDir.SetValue(null, tmp);
    try
    {
        var cfg = Config.Register<ModSettings>(name: "switch");
        var mod = OfflineMod();
        modType.GetField("_cfg", instance)!.SetValue(mod, cfg);
        var pending = (Queue<Action>)typeof(ModContext).GetField("Pending", instance)!.GetValue(mod.Context)!;
        void Press() => Call(mod, "SetPreviewSetting", "placementPreview", (Func<ModSettings, bool>)(s => s.PlacementPreview),
            (Func<bool, string>)(on => $"Placement preview {(on ? "on" : "off")}"));
        void RunTick()
        {
            while (pending.TryDequeue(out var work)) work();
        }
        bool InFile() => Convert.ToBoolean(cfg.Entries.First(e => e.Path == "placementPreview").FileValue);
        Check(cfg.Value.PlacementPreview, "the preview starts on");
        Press();
        Check(cfg.Value.PlacementPreview && pending.Count == 1, "the press writes nothing on the calling thread: one piece of tick work waits");
        RunTick();
        Check(!cfg.Value.PlacementPreview && !InFile() && !(bool)modType.GetField("_saving", instance)!.GetValue(mod)!,
            "on the mods' tick the preview goes off, the file holds it, and the save guard is down again");
        Press();
        Press();
        RunTick();
        Check(!cfg.Value.PlacementPreview && !InFile(), "two presses before the tick: on, then off again (each press flips once)");
        Call(mod, "SetPreviewSetting", "previewOutlines", (Func<ModSettings, bool>)(s => s.PreviewOutlines), (Func<bool, string>)(on => $"{on}"));
        RunTick();
        Check(!cfg.Value.PreviewOutlines && !Convert.ToBoolean(cfg.Entries.First(e => e.Path == "previewOutlines").FileValue),
            "the outlines switch the same way");
    }
    finally
    {
        typeof(Config).GetMethod("Reset", statics)!.Invoke(null, null);
        configDir.SetValue(null, previousDir);
        Directory.Delete(tmp, recursive: true);
    }
});

// 0.5.7: the pin's height and facing are kept for the next pin, in the player's own config, written on the mods' tick as
// the switches are; a height past the control's travel is the player's to set (a soft range), and the server ignores both
RunPath("the pin's height and facing are kept", () =>
{
    var tmp = Path.Combine(Path.GetTempPath(), "mfa-offline-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(tmp);
    var configDir = typeof(Config).Assembly.GetType("Kiln.KilnPaths")!.GetProperty("Config", BindingFlags.Public | BindingFlags.Static)!;
    var previousDir = configDir.GetValue(null);
    configDir.SetValue(null, tmp);
    try
    {
        var cfg = Config.Register<ModSettings>(name: "aim");
        var mod = OfflineMod();
        modType.GetField("_cfg", instance)!.SetValue(mod, cfg);
        var pending = (Queue<Action>)typeof(ModContext).GetField("Pending", instance)!.GetValue(mod.Context)!;
        void RunTick()
        {
            while (pending.TryDequeue(out var work)) work();
        }
        object? FileValue(string path) => cfg.Entries.First(e => e.Path == path).FileValue;
        Check(cfg.Value.PlaceDepth == 0.5 && cfg.Value.PlaceFacing == AltarFacing.You, "a new config: half a metre down, facing you");
        Call(mod, "SaveAim", 0.0, AltarFacing.North);
        Check(cfg.Value.PlaceDepth == 0.5 && pending.Count == 1, "nothing is written on the calling thread: one piece of tick work waits");
        RunTick();
        Check(cfg.Value.PlaceDepth == 0 && cfg.Value.PlaceFacing == AltarFacing.North && Convert.ToDouble(FileValue("placeDepth")) == 0 &&
              string.Equals(FileValue("placeFacing")?.ToString(), "North", StringComparison.OrdinalIgnoreCase) &&
              !(bool)modType.GetField("_saving", instance)!.GetValue(mod)!,
            "on the mods' tick the height and facing are kept in the file, and the save guard is down again");
        Call(mod, "SaveAim", 3.0, AltarFacing.North);
        RunTick();
        Check(cfg.Value.PlaceDepth == 3 && Convert.ToDouble(FileValue("placeDepth")) == 3,
            "a depth past the control's travel is kept as it is (no limit of the mod's)");
        Check(cfg.TrySet("placeFacing", "west", out _) && cfg.Value.PlaceFacing == AltarFacing.West &&
              cfg.TrySet("placeDepth", -2.5, out _) && cfg.Value.PlaceDepth == -2.5, "a player may write either in the config");
        Check(MoreFlameAltarsMod.OnlyPreviewSettings(["placeDepth", "placeFacing"]),
            "a change of the pin's height and facing alone applies nothing of the world's numbers");
        Check(!SettingIndex.Paths.Contains("placeDepth") && !SettingIndex.Paths.Contains("placeFacing"),
            "the /altars window's messages never carry them");
        typeof(Config).GetMethod("Reset", statics)!.Invoke(null, null);
        var reloaded = Config.Register<ModSettings>(name: "aim");
        Check(reloaded.Value.PlaceDepth == -2.5 && reloaded.Value.PlaceFacing == AltarFacing.West,
            "the next start loads the player's saved height and facing, including a height outside the picker");
        File.WriteAllText(Path.Combine(tmp, "aim-056.json"), "{ \"previewOutlines\": false }");
        var upgraded = Config.Register<ModSettings>(name: "aim-056");
        Check(upgraded.Value.PlaceDepth == 0.5 && upgraded.Value.PlaceFacing == AltarFacing.You && !upgraded.Value.PreviewOutlines,
            "a 0.5.6 config gets the new defaults and keeps its existing settings");
        // 0.5.10: the view from above's way up, the player's own (a 0.5.9 config gets the turned view)
        Check(upgraded.Value.TopView == TopViewWay.FaceUp, "a 0.5.9 config gets the view from above facing the player's way");
        Check(upgraded.TrySet("topView", "northup", out _) && upgraded.Value.TopView == TopViewWay.NorthUp &&
              MoreFlameAltarsMod.OnlyPreviewSettings(["topView"]) && !SettingIndex.Paths.Contains("topView"),
            "a player may keep north up; the change applies nothing of the world's numbers and never goes on the window's wire");
        typeof(Config).GetMethod("Reset", statics)!.Invoke(null, null);
        Check(Config.Register<ModSettings>(name: "aim-056").Value.TopView == TopViewWay.NorthUp, "north up is kept for the next start");
    }
    finally
    {
        typeof(Config).GetMethod("Reset", statics)!.Invoke(null, null);
        configDir.SetValue(null, previousDir);
        Directory.Delete(tmp, recursive: true);
    }
});
RunPath("the preview's server answer without a world", () =>
{
    // no Kiln services here (no world, no build zones, no table): the server still answers, with the game's own sizes
    var z = (PreviewZones)Call(OfflineMod(), "ZonesNear", 3u, new WorldPosition(3000, 850, 1500))!;
    Check(z.Seq == 3 && z.Zones.Length == 0 && z.Altars == -1 && z.AltarsAllowed == -1 && !z.MergedWorld &&
          z.Sizes.SequenceEqual(PreviewGeometry.GameSizes) && z.Offset == System.Numerics.Vector3.Zero,
        "zones with nothing to read: none, the count unknown, the game's sizes");
    var w = new NetWriter();
    z.Encode(w);
    var r = new NetReader(w.WrittenSpan);
    Check(PreviewZones.Decode(ref r).Sizes.Length == 5, "and the answer passes the client's decoder");
    // no world here: the server can't say where the asking player stands, so it rays no ground for it
    var p = (PreviewProbe)Call(OfflineMod(), "ProbeAt", 4u, new WorldPosition(3000, 850, 1500), new EntityId(77), 0.5)!;
    Check(p.Seq == 4 && !p.Ground && p.Verdict == ProbeVerdict.Unknown && p.Distance == -1,
        "a probe for a player whose position is unknown: no ground ray, the answer unknown");
});

// 0.5.1: the window without the chat (a single-player game has none). The window key and the pause menu's entry ask
// with a Refresh whose level is AltarsRequest.OpenWindow: the server answers as /altars does, and a 0.5.0 server, which
// reads no level on a Refresh, answers with the plain state, which opens the window in the game that asked.
RunPath("the window without the chat", () =>
{
    byte[] Wire(AltarsRequest message)
    {
        var writer = new NetWriter();
        message.Encode(writer);
        return writer.WrittenSpan.ToArray();
    }
    AltarsRequest Request(AltarsRequest message)
    {
        var bytes = Wire(message);
        var reader = new NetReader(bytes);
        return AltarsRequest.Decode(ref reader);
    }
    var none = new int[SettingIndex.Count];
    var ask = new AltarsRequest(AltarsAction.Refresh, none, AltarsRequest.OpenWindow);
    var plain = new AltarsRequest(AltarsAction.Refresh, none, 0);  // the window's own Refresh button, 0.4.0 to 0.5.1
    Check(Request(ask) is { Action: AltarsAction.Refresh, OpensWindow: true }, "the ask for the window is a Refresh that survives the wire");
    Check(!Request(plain).OpensWindow, "the window's own Refresh (a 0.5.0 player's too) never opens it");
    Check(!new AltarsRequest(AltarsAction.SetFlameLevel, none, 1).OpensWindow && !new AltarsRequest(AltarsAction.SaveSettings, none, 1).OpensWindow,
        "only a Refresh asks for the window: Flame level 1 stays a Flame level");
    var askBytes = Wire(ask);
    var plainBytes = Wire(plain);
    Check(askBytes.Length == plainBytes.Length && askBytes[0] == (byte)AltarsAction.Refresh &&
          askBytes.AsSpan(5).SequenceEqual(plainBytes.AsSpan(5)) && !askBytes.AsSpan(1, 4).SequenceEqual(plainBytes.AsSpan(1, 4)),
        "on the wire the ask is a Refresh like 0.5.0's, its level aside (no new action: a 0.5.0 server refuses an unknown one to players)");

    // the game that asked: the state a 0.5.0 server sends back (Open false) opens the window there, and nothing else does
    var w = (UiWindow)Activator.CreateInstance(typeof(UiWindow), instance, null,
        ["offline-ask", (Action<UiDraw>)(_ => { }), new UiWindowOptions { StartOpen = false }, null], null)!;
    var mod = new MoreFlameAltarsMod();
    modType.GetField("_window", instance)!.SetValue(mod, w);
    var askedAt = modType.GetField("_openAskedAt", instance)!;
    var askedSession = modType.GetField("_openAskedSession", instance)!;
    void Asked(long ago, uint session)
    {
        askedAt.SetValue(mod, Environment.TickCount64 - ago);
        askedSession.SetValue(mod, session);
    }
    var here = Client.ClientWorldSession;
    Call(mod, "OnState", Snapshot(16));
    Check(!w.Open, "a plain state (a Refresh, a save's answer) opens no window");
    Asked(0, here);
    Call(mod, "OnState", Snapshot(16));
    Check(w.Open && (long)askedAt.GetValue(mod)! == 0, "the plain state that answers the ask opens the window, and uses the ask up");
    w.Hide();
    Call(mod, "OnState", Snapshot(12));
    Check(!w.Open, "a later state does not open it again");
    Asked(MoreFlameAltarsMod.OpenAskMs + 1, here);
    Call(mod, "OnState", Snapshot(16));
    Check(!w.Open && (long)askedAt.GetValue(mod)! == 0, "an ask the server left unanswered for 10 s opens nothing, and is gone");
    Asked(0, here + 1);
    Call(mod, "OnState", Snapshot(16));
    Check(!w.Open, "an ask made in another world opens nothing");
    Call(mod, "OnState", Snapshot(16) with { Open = true });
    Check(w.Open, "the server's own open (/altars, a 0.5.1 server's answer to the ask) opens it without an ask");
    Asked(0, here);
    Call(mod, "ResetWindow");
    Check(!w.Open && (long)askedAt.GetValue(mod)! == 0, "leaving the server drops a waiting ask");
    Check(!MoreFlameAltarsMod.OpenAskLive(0, 5, here, here) && MoreFlameAltarsMod.OpenAskLive(5, 5, here, here) &&
          !MoreFlameAltarsMod.OpenAskLive(10, 5, here, here), "no ask, an ask made now, a time from the future");

    // the key: rebindable, no key by default (the free letters are other mods' keys), only in play like the pinned keys
    Check(KeyChord.TryParse(MoreFlameAltarsMod.WindowKeyDefault, out var chord) && chord.IsNone, "the window key has no key by default");
    Check(MoreFlameAltarsMod.WindowKeyId.StartsWith("more-flame-altars.", StringComparison.Ordinal) &&
          !MoreFlameAltarsMod.WindowKeyId.StartsWith("more-flame-altars.preview.", StringComparison.Ordinal),
        "the window key has an id of its own, apart from the preview's keys");
    foreach (var kind in Enum.GetValues<ScreenKind>())
        Check(MoreFlameAltarsMod.WindowKeyLive(kind) == (kind is ScreenKind.InGame or ScreenKind.Other or ScreenKind.None),
            $"the window key in {kind}: only in play, never in the chat or a menu");

    // the placement preview's keys rest under the window: Kiln keeps a mod's bindings firing while a mod's window has the
    // input, and the window key opens it with an altar pinned too (Space would place that altar from under the window)
    foreach (var kind in Enum.GetValues<ScreenKind>())
        Check(!MoreFlameAltarsMod.PreviewKeysLive(kind, windowOpen: true) &&
              MoreFlameAltarsMod.PreviewKeysLive(kind, windowOpen: false) == MoreFlameAltarsMod.PinKeysLive(kind),
            $"the preview's keys in {kind}: never under the open window, else as the pinned keys");
    modType.GetField("_pvScreen", instance)!.SetValue(mod, ScreenKind.InGame);
    bool PreviewKeys() => (bool)Call(mod, "PreviewKeysLive")!;
    w.Show();
    Check(!PreviewKeys(), "in play with the window open, the pinned altar's keys rest");
    w.Hide();
    Check(PreviewKeys(), "the window closed, they work again");
});

RunPath("Kiln base-menu guard warning", () => checks += GuardChecks.Run());
RunPath("0.5.8 window key and pin key: always reach the mod, refusals in kiln.log", () => checks += KeyChecks.Run());
RunPath("0.5.8 review: real key callbacks, refused pin presses and window timeout", () => checks += KeyReviewChecks.Run());
RunPath("0.5.8 review: screen-change and client-tick consume race", () => checks += WindowScreenChecks.Run());
RunPath("0.5.8 release metadata, update source and player notes", () => checks += ReleaseChecks.Run());
RunPath("0.5.8 .kiln package and its release zip", () => checks += PackageChecks.Run());
RunPath("0.5.9 the Flame Altars window in the classic look", () => checks += WindowLookChecks.Run());
RunPath("0.5.10 F5 at a placed altar in a hosted world, and the mouse in the view from above", () => checks += F5MouseChecks.Run());
RunPath("0.5.11 placement and inspection hint layout", () => checks += HintChecks.Run());
RunPath("0.5.13 altar upgrade terrain snapshot chunking", () => checks += SnapshotChecks.Run());
RunPath("0.5.13 transport padding on wire messages", () => checks += PaddingChecks.Run());
RunPath("idle CheckSettings ticks allocate zero bytes", () => checks += IdleChecks.Run());

if (failures.Count > 0)
{
    foreach (var f in failures) Console.WriteLine("FAILED " + f);
    Console.WriteLine($"{checks} checks passed; {failures.Count} path(s) failed.");
    return 1;
}
Console.WriteLine($"{checks} offline regression checks passed.");
return 0;
