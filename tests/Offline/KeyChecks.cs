// SPDX-License-Identifier: MIT
// 0.5.8 (HadToRegister, 12-04 and 12-05): the Flame Altars window key did nothing (L, Alt+5, PrtSc), and F5 at a placed altar in
// Fort Kelvin did nothing, with no line in kiln.log either time. Kiln drops a press of a switched-off binding before the mod
// sees it, so both keys now stay switched on: whether they work decides only whether the game also gets the key (Consume),
// and a press that opens nothing says which gate stopped it.
using System.Reflection;
using Kiln;
using MoreFlameAltars;

internal static class KeyChecks
{
    public static int Run()
    {
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(MoreFlameAltarsMod);
        var failures = new List<string>();
        var n = 0;
        void Check(bool ok, string what) { if (ok) n++; else failures.Add(what); }

        // ---- the window key's gates, in words
        Check(MoreFlameAltarsMod.WindowKeyRefusal(ScreenKind.InGame, false, false) == "no world is running", "no world: said so");
        Check(MoreFlameAltarsMod.WindowKeyRefusal(ScreenKind.InGame, true, false) == "your character is not in the world yet",
            "no character yet: said so");
        foreach (var kind in Enum.GetValues<ScreenKind>())
        {
            var why = MoreFlameAltarsMod.WindowKeyRefusal(kind, true, true);
            Check((why is null) == MoreFlameAltarsMod.WindowKeyLive(kind), $"the window key asks exactly where it works: {kind}");
            Check(why is null || why.Contains(MoreFlameAltarsMod.ScreenWords(kind)), $"a refusal names the screen: {kind}");
            Check(MoreFlameAltarsMod.ScreenWords(kind).Length > 0, $"every screen has words: {kind}");
        }
        Check(MoreFlameAltarsMod.WindowKeyRefusal(ScreenKind.Chat, true, true)!.Contains("text chat"), "the chat is named as such");
        Check(MoreFlameAltarsMod.KeyWords(KeyChord.None) == "no key", "an unbound key reads \"no key\"");
        Check(MoreFlameAltarsMod.KeyWords(KeyChord.Parse("L")) == "L" && MoreFlameAltarsMod.KeyWords(KeyChord.Parse("Alt+5")) == "Alt+5",
            "a key reads as the Keys page writes it");

        // ---- refused presses go to kiln.log at most once in 2 s per key
        long last = 0;
        Check(MoreFlameAltarsMod.KeyNoteDue(ref last, 10_000) && last == 10_000, "the first refused press is told");
        Check(!MoreFlameAltarsMod.KeyNoteDue(ref last, 10_000 + MoreFlameAltarsMod.KeyNoteMs - 1) && last == 10_000,
            "a press within 2 s is not told again");
        Check(MoreFlameAltarsMod.KeyNoteDue(ref last, 10_000 + MoreFlameAltarsMod.KeyNoteMs), "after 2 s it is told again");
        last = 50_000;
        Check(MoreFlameAltarsMod.KeyNoteDue(ref last, 1_000), "a clock that went back does not silence the key");
        last = 0;
        var told = 0;
        Parallel.For(0, 1000, _ =>
        {
            if (MoreFlameAltarsMod.KeyNoteDue(ref last, 60_000)) Interlocked.Increment(ref told);
        });
        Check(told == 1 && last == 60_000, "concurrent callbacks and ticks allow just one notice per 2 s");

        // ---- the window key binding: on for good, kept from the game only in play
        var mod = OfflineMod();
        var keyCtor = typeof(KeyBinding).GetConstructors(hidden).Single();
        KeyBinding Binding(string id, string key) => (KeyBinding)keyCtor.Invoke([id, KeyChord.Parse(key), null, id, "keys", null]);
        var window = Binding("keys.window", "L");
        window.Enabled = false;  // as 0.5.7 left it after a menu
        type.GetField("_windowKey", hidden)!.SetValue(mod, window);
        var setLive = type.GetMethod("SetWindowKeyLive", hidden)!;
        foreach (var kind in Enum.GetValues<ScreenKind>())
        {
            setLive.Invoke(mod, [kind]);
            Check(window.Enabled, $"the window key stays on: {kind}");
            Check(window.Consume == MoreFlameAltarsMod.WindowKeyLive(kind), $"the window key is kept from the game only in play: {kind}");
        }
        // the client tick puts it right even when no screen change came (no game here: the screen reads as unknown, play)
        window.Enabled = false;
        window.Consume = false;
        var tick = type.GetMethod("OnWindowKeyTick", hidden)!;
        object TickArg() => Activator.CreateInstance(tick.GetParameters()[0].ParameterType.GetElementType()!)!;
        tick.Invoke(mod, [TickArg()]);
        Check(window.Enabled && window.Consume, "the client tick switches a key left off back on");
        // an ask the server never answers is given up after 10 s
        var askedAt = type.GetField("_openAskedAt", hidden)!;
        askedAt.SetValue(mod, Environment.TickCount64 - MoreFlameAltarsMod.OpenAskMs - 1);
        tick.Invoke(mod, [TickArg()]);
        Check((long)askedAt.GetValue(mod)! == 0, "an unanswered ask is given up (and kiln.log says so)");
        askedAt.SetValue(mod, Environment.TickCount64);
        tick.Invoke(mod, [TickArg()]);
        Check((long)askedAt.GetValue(mod)! != 0, "a fresh ask still waits for its answer");

        // ---- the pin keys: on for good; Consume and LiveChords follow the tick's verdict
        var keysType = type.GetNestedType("PvKeys", BindingFlags.NonPublic)!;
        var keys = Activator.CreateInstance(keysType, true)!;
        foreach (var f in keysType.GetFields(BindingFlags.Public | BindingFlags.Instance))
            f.SetValue(keys, Binding("keys." + f.Name, f.Name switch { "Pin" => "F5", "PinPad" => "F4", "Toggle" => "Ctrl+F5", _ => "None" }));
        type.GetField("_pvKeys", hidden)!.SetValue(mod, keys);
        var pin = (KeyBinding)keysType.GetField("Pin")!.GetValue(keys)!;
        var pinPad = (KeyBinding)keysType.GetField("PinPad")!.GetValue(keys)!;
        var setPin = type.GetMethod("SetPinLive", hidden)!;
        var liveChords = type.GetMethod("LiveChords", hidden)!;
        pin.Enabled = pinPad.Enabled = false;
        setPin.Invoke(mod, [keys, false]);
        Check(pin.Enabled && pinPad.Enabled, "a resting pin key still reaches the mod");
        Check(!pin.Consume && !pinPad.Consume, "a resting pin key is the game's (right-stick lock-on, F5)");
        Check(((List<KeyChord>)liveChords.Invoke(mod, [keys])!).Count == 0, "a resting pin key shadows no switch");
        setPin.Invoke(mod, [keys, true]);
        Check(pin.Consume && pinPad.Consume, "a working pin key is kept from the game");
        var chords = (List<KeyChord>)liveChords.Invoke(mod, [keys])!;
        Check(chords.Contains(KeyChord.Parse("F5")) && chords.Contains(KeyChord.Parse("F4")), "working pin keys shadow a switch on the same key");

        // ---- why a pin press opened nothing: the gates in the tick's order
        static string? Idle() => null;
        static string Miss() => "MISS";
        Check(MoreFlameAltarsMod.PinRefusal(false, true, ScreenKind.InGame, false, Idle, Miss).Contains("placement preview is off"),
            "the preview switched off comes first");
        Check(MoreFlameAltarsMod.PinRefusal(true, true, ScreenKind.InGame, true, Idle, Miss).Contains("window is open"),
            "holding an altar: the open window");
        Check(MoreFlameAltarsMod.PinRefusal(true, true, ScreenKind.Map, false, Idle, Miss).Contains("a menu (Map)"),
            "holding an altar: the screen");
        Check(MoreFlameAltarsMod.PinRefusal(true, null, ScreenKind.Other, false, Idle, Miss).Contains("only in play"),
            "a placed altar's area: only on the known play screen");
        Check(MoreFlameAltarsMod.PinRefusal(true, false, ScreenKind.InGame, true, Idle, Miss).Contains("window is open"),
            "a placed altar's area: not under the window");
        Check(MoreFlameAltarsMod.PinRefusal(true, false, ScreenKind.InGame, false, () => "BUSY", Miss) == "BUSY",
            "a placed altar's area: the character's state before the crosshair");
        Check(MoreFlameAltarsMod.PinRefusal(true, false, ScreenKind.InGame, false, Idle, Miss) == "MISS",
            "a placed altar's area: then the crosshair");

        // ---- the character's states that keep inspection off
        Check(MoreFlameAltarsMod.InspectStates.Length == 7, "seven named states gate inspection");
        Check(MoreFlameAltarsMod.InspectBusy(_ => false) is null, "every state false: idle");
        var spawning = MoreFlameAltarsMod.InspectBusy(s => s == PlayerStateId.Spawning);
        Check(spawning is not null && spawning.Contains("Spawning") && !spawning.Contains("InCombat"), "a state that is on is named");
        var unknown = MoreFlameAltarsMod.InspectBusy(s => s == PlayerStateId.InCombat ? null : false);
        Check(unknown is not null && unknown.Contains("InCombat unknown"), "an unknown state is named as unknown");
        Check(!MoreFlameAltarsMod.InspectIdle(null), "no reading: not idle");

        // ---- why the crosshair is on no placed altar
        var at = new WorldPosition(0, 10, 0);
        var altar = new PreviewZone(101, ZoneBox.Around(at, PreviewGeometry.GameSizes[0]), false, 0, at, 1);
        var hit = new CrosshairHit { IsHit = true, Position = new WorldPosition(0.5, 11, 0), Entity = new EntityId(101), Distance = 7, Sequence = 1 };
        string Miss2(CrosshairHit? h, bool hosting, IReadOnlyList<PreviewZone>? zones = null, bool noServer = false) =>
            PreviewGeometry.InspectMiss(noServer ? null : zones ?? [altar], noServer, h, hosting);
        Check(Miss2(null, true).Contains("no reading"), "no crosshair reading");
        Check(Miss2(hit with { Age = TimeSpan.FromSeconds(1) }, true).Contains("old"), "a stale crosshair");
        Check(Miss2(hit with { IsHit = false }, true).Contains("nothing within reach"), "no hit");
        Check(Miss2(hit with { Entity = default }, true).Contains("ground"), "terrain");
        Check(Miss2(hit with { Distance = 40 }, true).Contains("40 m away"), "too far");
        Check(Miss2(hit, true, noServer: true).Contains("needs More Flame Altars"), "a server without the mod");
        Check(Miss2(hit, true, zones: null).Contains("on a Flame Altar now"), "the host's own altar matches (it left before the step)");
        Check(PreviewGeometry.InspectMiss(null, false, hit, true).Contains("no recent build areas"), "no areas yet");
        // 0.5.10: a host's hit on the altar's part (not the altar's own id) is the altar, by its place (HadToRegister, 12-07)
        Check(Miss2(hit with { Entity = new EntityId(999) }, true).Contains("on a Flame Altar now"),
            "a host's hit on another object at the altar matches by place");
        var second = altar with { Altar = 303, AltarAt = new WorldPosition(40, 10, 0) };
        var wrong = Miss2(hit with { Entity = new EntityId(303) }, true, [altar, second]);
        Check(wrong.Contains("Flame Altar 303") && wrong.Contains("Flame Altar 101"),
            "a host's hit naming another altar's own id away from it names both altars");
        Check(Miss2(hit with { Entity = new EntityId(999) }, false).Contains("on a Flame Altar now"), "a joined game matches by place");
        Check(Miss2(hit with { Position = new WorldPosition(6, 11, 0) }, true).Contains("6.0 m from the crosshair"), "an altar too far aside");
        Check(Miss2(hit with { Position = new WorldPosition(0.5, 20, 0) }, true).Contains("+10.0 m"), "an altar far below the point");
        var other = altar with { Altar = 202, AltarAt = at with { X = 1 } };
        Check(Miss2(hit with { Entity = new EntityId(999) }, false, [altar, other]).Contains("two Flame Altars"), "two equidistant altars");
        Check(PreviewGeometry.InspectMiss([], false, hit, true).Contains("no Flame Altar is near"), "no altar at all");

        if (failures.Count > 0) throw new Exception(string.Join("; ", failures));
        return n;

        static MoreFlameAltarsMod OfflineMod()
        {
            var m = new MoreFlameAltarsMod();
            var logger = (Logger)Activator.CreateInstance(typeof(Logger), hidden, null, [0UL], null)!;
            var context = (ModContext)Activator.CreateInstance(typeof(ModContext), hidden, null,
                [new ModInfo("more-flame-altars", "More Flame Altars", "0.5.8", ""), logger, ""], null)!;
            typeof(Mod).GetProperty(nameof(Mod.Context))!.SetValue(m, context);
            return m;
        }
    }
}
