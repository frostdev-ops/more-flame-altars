// SPDX-License-Identifier: MIT
// Managed regression checks only: no game, native hooks or server is started.
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.InteropServices;
using Kiln;
using MoreFlameAltars;
using ModSettings = MoreFlameAltars.Settings;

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

// 0.4.4 (Katzen_Opa's report): the two paths of the report run to the end, and each failure is listed.
var failures = new List<string>();
void RunPath(string name, Action body)
{
    try { body(); }
    catch (Exception e) { failures.Add($"{name}: {(e is TargetInvocationException { InnerException: { } inner } ? inner.Message : e.Message)}"); }
}

// Both crashes: a player's game keeps the Flame Altars of each base for its base window in a list with room for 32 and
// no allocator (client 26430625: 0x31a318 fills it, 0x31cf20 empties it; 27063612: 0x31d788, 0x320c10). The 33rd altar
// in one base makes the game grow it without may-fail, and the game stops ("No allocator set in BaseDynamicArray"):
// crash 2, the game's own 16 bases when one of them holds 33 altars. 0.4.3's merge gave that list storage of its own
// instead, and the game's copies of a base's window info (26430625: 0xd65150, 0xd65f00, 0xd3e8e0) free their copy
// through the list's allocator, null, once it is past 32: crash 1, a merged world's 33rd altar zone. 0.4.4's guard
// leaves the 33rd altar out of the window, on every player's game. 0.5.4: client 27063612 moved the UI state's array, and
// the guard reads its offsets from the game's fill; the window guard runs at both builds' offsets.
//
// The fill's per-altar step as the game builds have it, from its base check to the push (Pattern's 85 bytes; read from
// the exes: client 26430625 at 0x31a318, client 27063612 at 0x31d788).
const string Fill26430625 =
    "44 0F B6 7D CF 41 8B C7 4D 3B BD 18 B8 44 00 0F 83 51 02 00 00 4D 8B B5 10 B8 44 00 48 69 F0 C8 0B 00 00 49 8B 54 36 30 " +
    "49 8D 3C 36 48 FF C2 4C 8D 47 38 48 89 55 7F 49 3B 10 76 21 48 8B 47 40 48 85 C0 0F 84 75 02 00 00 48 F7 DA 48 8D 4F 28 " +
    "45 33 C0 FF D0";
const string Fill27063612 =
    "44 0F B6 7D CF 41 8B C7 4D 3B BD E8 ED 44 00 0F 83 51 02 00 00 4D 8B B5 E0 ED 44 00 48 69 F0 C8 0B 00 00 49 8B 54 36 30 " +
    "49 8D 3C 36 48 FF C2 4C 8D 47 38 48 89 55 7F 49 3B 10 76 21 48 8B 47 40 48 85 C0 0F 84 75 02 00 00 48 F7 DA 48 8D 4F 28 " +
    "45 33 C0 FF D0";
// 0.4.4 to 0.5.3's pattern, with the offsets of 26430625 spelled out: it finds nothing on 27063612
const string Pattern053 =
    "44 0F B6 7D ?? 41 8B C7 4D 3B BD 18 B8 44 00 0F 83 ?? ?? ?? ?? 4D 8B B5 10 B8 44 00 48 69 F0 C8 0B 00 00 49 8B 54 36 30 " +
    "49 8D 3C 36 48 FF C2 4C 8D 47 38 48 89 55 ?? 49 3B 10 76 ?? 48 8B 47 40 48 85 C0 0F 84 ?? ?? ?? ?? 48 F7 DA 48 8D 4F 28 " +
    "45 33 C0 FF D0";
static byte[] Hex(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => Convert.ToByte(t, 16)).ToArray();

RunPath("the guard's offsets, read from the game's fill", () =>
{
    Check(GameCode.Length(BaseUiGuard.Pattern) == 85 && Hex(Fill26430625).Length == 85 && Hex(Fill27063612).Length == 85,
        "the pattern covers the step's 85 bytes");
    Check(Hex(Fill27063612).AsSpan(BaseUiGuard.Site, 3).SequenceEqual(new byte[] { 0x4D, 0x3B, 0xBD }),
        "the hook's site is the base check (cmp r15, [r13+disp32]), 7 bytes with nothing rip-relative");
    Check(GameCode.TryMatch(Pattern053, Hex(Fill26430625), out _) && !GameCode.TryMatch(Pattern053, Hex(Fill27063612), out _),
        "0.5.3's pattern fits 26430625 and not 27063612 (the guard was not installed there)");
    Check(BaseUiGuard.Read(Hex(Fill27063612), out var why) == new BaseUiGuard.Layout(0x44ede0, 0x44ede8, 0xbc8, 0x28) && why == "",
        "client 27063612: the array at +0x44ede0, its count at +0x44ede8, infos of 0xbc8 bytes, the altar list at +0x28");
    Check(BaseUiGuard.Read(Hex(Fill26430625), out why) == new BaseUiGuard.Layout(0x44b810, 0x44b818, 0xbc8, 0x28) && why == "",
        "client 26430625: the array at +0x44b810, its count at +0x44b818, infos of 0xbc8 bytes, the altar list at +0x28");

    // anything else is refused, with a reason: the guard is not installed
    void Refused(string what, Action<byte[]> change)
    {
        var code = Hex(Fill27063612);
        change(code);
        Check(BaseUiGuard.Read(code, out var reason) is null && reason.Length > 0, $"refused: {what}");
    }
    static void D32(byte[] c, int at, uint v) => BitConverter.TryWriteBytes(c.AsSpan(at, 4), v);
    Check(BaseUiGuard.Read(Hex(Fill27063612).AsSpan(0, 84), out why) is null && why.Length > 0, "refused: 84 of the 85 bytes");
    Refused("a push with may-fail (mov r8b, 1 for xor r8d, r8d)", c => { c[80] = 0x41; c[81] = 0xB0; c[82] = 0x01; });
    Refused("another register for the base (cmp r14 for cmp r15)", c => c[10] = 0xB5);
    Refused("a count that is not right after the array's pointer", c => D32(c, 11, 0x44edf0));
    Refused("an array at a misaligned offset", c => { D32(c, 24, 0x44ede4); D32(c, 11, 0x44edec); });
    Refused("an array past the UI state's first 16 MB", c => { D32(c, 24, 0x1000000); D32(c, 11, 0x1000008); });
    Refused("a negative array offset", c => { D32(c, 24, 0xFFFFFFF0); D32(c, 11, 0xFFFFFFF8); });
    Refused("infos of a misaligned size", c => D32(c, 31, 0xbcc));
    Refused("infos too small for the altar list", c => D32(c, 31, 0x48));
    Refused("infos past 64 KB", c => D32(c, 31, 0x10008));
    Refused("the altar list's count elsewhere than right after its pointer", c => c[39] = 0x38);
    Refused("the altar list's capacity elsewhere", c => c[50] = 0x40);
    Refused("the grow callback elsewhere", c => c[63] = 0x48);
    Refused("a misaligned altar list", c => { c[79] = 0x2c; c[39] = 0x34; c[50] = 0x3c; c[63] = 0x44; });
    Refused("an altar list whose displacements would be negative bytes", c => { c[79] = 0x68; c[39] = 0x70; c[50] = 0x78; c[63] = 0x80; });
    var moved = Hex(Fill27063612);
    D32(moved, 24, 0x450000); D32(moved, 11, 0x450008); D32(moved, 31, 0xc00);
    Check(BaseUiGuard.Read(moved, out _) == new BaseUiGuard.Layout(0x450000, 0x450008, 0xc00, 0x28),
        "a later build that moves the array again or grows the info: the guard follows the game's own numbers");
});

RunPath("the base window guard", () =>
{
    var asm = modType.Assembly;
    var guard = asm.GetType("MoreFlameAltars.BaseUiGuard")!;
    var merge = asm.GetType("MoreFlameAltars.BaseMergeHook")!;
    var fill = guard.GetMethod("Fill", statics)!;
    Check(fill.ReturnType == typeof(void) && fill.GetParameters() is [{ ParameterType: { IsByRef: true } t }] && t.GetElementType() == typeof(Registers),
        "the guard is a mid-hook handler (ref Registers)");
    var skipped = guard.GetProperty("Skipped", BindingFlags.Static | BindingFlags.Public)!;
    // 0.4.3's takeover of these lists, while the mod still has one: its resize hook decides, as on a merged player's game
    var uiZones = merge.GetField("UiZones", statics)?.GetValue(null);
    var decide = merge.GetMethod("Decide", statics);
    var setEnabled = merge.GetMethod("SetEnabled", BindingFlags.Static | BindingFlags.Public)!;
    var readWord = merge.GetField("ReadWord", statics);
    var oldRead = readWord?.GetValue(null);
    Check(BaseUiGuard.Current is null, "no offsets before the guard is installed");
    {
        // not installed (no game): the hook does nothing, whatever the registers say
        object?[] args = [new Registers { R13 = 0x1000, R15 = 3 }];
        fill.Invoke(null, args);
        Check(((Registers)args[0]!).R15 == 3, "without the game's offsets the guard reads nothing and changes nothing");
    }
    var wants = modType.GetMethod("WantsBaseUiGuard", statics)!;
    Check((bool)wants.Invoke(null, [ModSide.Client])! && !(bool)wants.Invoke(null, [ModSide.Server])!,
        "every player's game installs the guard, whatever its own settings; a dedicated server has no base window");

    foreach (var (build, bytes) in new[] { ("27063612", Fill27063612), ("26430625", Fill26430625) })
    {
        var layout = BaseUiGuard.Read(Hex(bytes), out _)!;
        // the game's UI state: its array of base window infos at +layout.Array (ptr, count, capacity 32, grow, allocator,
        // then the 32 objects of layout.Size bytes), each object's altar list at +layout.Altars (ptr, count, capacity, grow,
        // allocator, 32 inline)
        int array = layout.Array, obj = layout.Size, altars = layout.Altars;
        const int slots = 32;
        var size = array + 0x28 + slots * obj;
        var state = (nuint)Marshal.AllocHGlobal(size);
        var storage = state + (nuint)array + 0x28;
        void Put(nuint at, ulong v) => Marshal.WriteInt64((nint)at, (long)v);
        ulong Get(nuint at) => (ulong)Marshal.ReadInt64((nint)at);
        nuint Altars(int b) => storage + (nuint)(b * obj) + (nuint)altars;
        readWord?.SetValue(null, new Func<nuint, ulong?>(a => a >= state && a + 8 <= state + (nuint)size ? Get(a) : null));
        void World(int bases, ulong allocator = 0)
        {
            Marshal.Copy(new byte[size - array], 0, (nint)(state + (nuint)array), size - array);
            Put(state + (nuint)array, (ulong)storage);
            Put(state + (nuint)layout.Count, (ulong)bases);
            Put(state + (nuint)array + 0x10, slots);
            for (var b = 0; b < slots; b++)
            {
                var list = Altars(b);
                Put(list, (ulong)(list + 0x28));
                Put(list + 0x10, 32);
                Put(list + 0x18, 1);
                Put(list + 0x20, allocator);
            }
        }
        // one altar of the game's fill: the guard at its base check, the game's own check, then the game's push, which
        // asks the list's resize function for room without may-fail when the list is full
        bool Altar(int b)
        {
            object?[] args = [new Registers { R13 = state, R15 = (nuint)b }];
            fill.Invoke(null, args);
            var r15 = ((Registers)args[0]!).R15;
            if ((ulong)r15 >= Get(state + (nuint)layout.Count)) return false;
            Check(r15 == (nuint)b, $"{build}: the guard changes the base index of a skipped altar only");
            var list = Altars(b);
            var n = Get(list + 8);
            if (n + 1 > Get(list + 0x10))
            {
                var mod = uiZones is not null && decide is not null && (bool)decide.Invoke(null, [list, n + 1, false, uiZones])!;
                if (!mod && (Get(list + 0x20) & ~1UL) == 0)
                    throw new Exception($"{build}: the game stops: no allocator for base {b}'s altar {n + 1} (\"No allocator set in BaseDynamicArray\", crash 2)");
                if (!mod) Put(list + 0x10, n + 1);  // the game's own allocator grows it
            }
            Put(list + 8, n + 1);
            return true;
        }
        // the game's copy of a base's window info: the copy takes the list's allocator and capacity, and past 32 it is
        // freed through that allocator
        void Copy(int b)
        {
            var list = Altars(b);
            if (Get(list + 0x10) > 32 && (Get(list + 0x20) & ~1UL) == 0)
                throw new Exception($"{build}: the game frees its copy of base {b}'s window info through a null allocator (crash 1)");
        }
        try
        {
            BaseUiGuard.Use(layout);
            setEnabled.Invoke(null, [true]);  // a player's game that follows a merged server
            var before = (long)skipped.GetValue(null)!;
            World(1);
            var listed = Enumerable.Range(0, 33).Count(_ => Altar(0));
            Copy(0);
            Check(listed == 32 && Get(Altars(0) + 8) == 32 && Get(Altars(0) + 0x10) == 32 && Get(Altars(0)) == (ulong)(Altars(0) + 0x28),
                $"{build}: a merged world's 33 altar zones in base 0: the window lists 32 and the list keeps the game's own room and storage");
            Check((long)skipped.GetValue(null)! == before + 1, $"{build}: the guard counts the altar it left out");
            setEnabled.Invoke(null, [false]);
            World(16);
            Check(Enumerable.Range(0, 40).Count(_ => Altar(3)) == 32, $"{build}: the game's own 16 bases, 40 altars in base 3's zones: 32 listed, the game does not stop");
            Copy(3);
            Check(Enumerable.Range(0, 20).All(_ => Altar(5)) && Get(Altars(5) + 8) == 20, $"{build}: a base with room keeps every altar in its window");
            World(2, allocator: 0x5001);
            Check(Enumerable.Range(0, 40).All(_ => Altar(1)), $"{build}: a list with an allocator of the game's (another game build) is the game's own");
            World(2);
            object?[] args = [new Registers { R13 = state, R15 = 7 }];
            fill.Invoke(null, args);
            Check(((Registers)args[0]!).R15 == 7, $"{build}: a base past the window's count is left to the game's own check");
        }
        finally
        {
            if (uiZones is not null && decide is not null)
                for (var b = 0; b < slots; b++) decide.Invoke(null, [Altars(b), 0UL, false, uiZones]);  // the game's resize to 0
            BaseUiGuard.Use(null);
            setEnabled.Invoke(null, [false]);
            readWord?.SetValue(null, oldRead);
            Marshal.FreeHGlobal((nint)state);
        }
    }
});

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
    var p = (PreviewProbe)Call(OfflineMod(), "ProbeAt", 4u, new WorldPosition(3000, 850, 1500), new EntityId(77))!;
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

if (failures.Count > 0)
{
    foreach (var f in failures) Console.WriteLine("FAILED " + f);
    Console.WriteLine($"{checks} checks passed; {failures.Count} path(s) failed.");
    return 1;
}
Console.WriteLine($"{checks} offline regression checks passed.");
return 0;
