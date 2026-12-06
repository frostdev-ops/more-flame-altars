// SPDX-License-Identifier: MIT
// Drive the real registration, key callbacks, client step and server-state handling with no game or native library.
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Kiln;
using MoreFlameAltars;
using Settings = MoreFlameAltars.Settings;

internal static class KeyReviewChecks
{
    public static int Run()
    {
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(MoreFlameAltarsMod);
        var failures = new List<string>();
        var n = 0;
        void Check(bool ok, string what) { if (ok) n++; else failures.Add(what); }
        var mod = new MoreFlameAltarsMod();
        var logger = (Logger)Activator.CreateInstance(typeof(Logger), hidden, null, [0UL], null)!;
        var context = (ModContext)Activator.CreateInstance(typeof(ModContext), hidden, null,
            [new ModInfo("more-flame-altars", "More Flame Altars", "0.5.8", ""), logger, ""], null)!;
        typeof(Mod).GetProperty(nameof(Mod.Context))!.SetValue(mod, context);
        object? Call(string name, params object?[] args) => type.GetMethod(name, hidden)!.Invoke(mod, args);
        void Set(string name, object? value) => type.GetField(name, hidden)!.SetValue(mod, value);
        T Get<T>(string name) => (T)type.GetField(name, hidden)!.GetValue(mod)!;
        var paths = typeof(Config).Assembly.GetType("Kiln.KilnPaths")!;
        var configDir = paths.GetProperty("Config", BindingFlags.Public | BindingFlags.Static)!;
        var previousDir = configDir.GetValue(null);
        var root = Path.Combine(Path.GetTempPath(), "mfa-keys-review-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        configDir.SetValue(null, root);
        var beforeKeys = KeyBindings.All.ToArray();
        using var client = new OfflineClient();
        var stderr = Console.Error;
        using var log = new StringWriter();
        try
        {
            Set("_cfg", Config.Register<Settings>(name: "key-review"));
            Console.SetError(log);
            Call("StartPreview");
            var pin = KeyBindings.Find("more-flame-altars.preview.pin")!;
            var pad = KeyBindings.Find("more-flame-altars.preview.pin.pad")!;
            void Press(KeyBinding binding)
            {
                typeof(KeyBinding).GetField("_presses", hidden)!.SetValue(binding, 1);
                binding.OnPress?.Invoke();  // the framework increments the count before invoking OnPress
            }
            void Ready()
            {
                OfflineClient.State = ClientState.Hosting;
                Set("_pvSession", Client.ClientWorldSession);
                Set("_pvLocalHeld", 1);
                Set("_pvHeldNext", long.MaxValue);
                Set("_pvZonesNext", long.MaxValue);
                Call("SetPinLive", Get<object>("_pvKeys"), true);
            }

            // No client ticks run in the main menu: the callback must explain this press itself.
            OfflineClient.State = ClientState.Menu;
            log.GetStringBuilder().Clear();
            Press(pin);
            Check(log.ToString().Contains("no world is running"), "a menu pin press names the missing world without a client tick");
            pin.TakePresses();

            // Holding an altar, but no crosshair service: the working key cannot pin any ground point.
            Ready();
            Set("_pvPinNoteAt", 0L);
            log.GetStringBuilder().Clear();
            Press(pin);
            Call("PreviewStep");
            Check(log.ToString().Contains("pin key (F5)") && log.ToString().Contains("crosshair"),
                "a pin press with no ground point writes its reason, not just a toast");
            Check(Get<object?>("_pin") is null, "no ground point creates no pin");

            // Both physical bindings deserve their own first notice, then neither may spam.
            Ready();
            Set("_pvPinNoteAt", 0L);
            type.GetField("_pvPinPadNoteAt", hidden)?.SetValue(mod, 0L);
            Get<ModConfig<Settings>>("_cfg").TrySet("placementPreview", false, out _);
            Call("SetPinLive", Get<object>("_pvKeys"), false);
            log.GetStringBuilder().Clear();
            Press(pin);
            Press(pad);
            Call("PreviewStep");
            Check(log.ToString().Contains("pin key (F5)") && log.ToString().Contains("pin key (Pad:RS)"),
                "keyboard and controller refusals are independently named in the same tick");
            var first = log.ToString();
            Press(pin);
            Press(pad);
            Call("PreviewStep");
            Check(log.ToString() == first, "a burst of refused pin presses is silent for both bindings");
            Check(pin.Enabled && pad.Enabled && !pin.Consume && !pad.Consume,
                "refusal logging leaves resting keys enabled and passes them to the game");
            var later = Environment.TickCount64 + MoreFlameAltarsMod.KeyNoteMs;
            log.GetStringBuilder().Clear();
            Call("NotePinRefusals", 1, 1, later, (Func<string>)(() => "still unavailable"));
            Check(log.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Length == 2,
                "each binding can explain another refusal after 2 s");
            typeof(KeyBinding).GetProperty(nameof(KeyBinding.Key))!.SetValue(pin, KeyChord.Parse("F6"));
            log.GetStringBuilder().Clear();
            Call("NotePinRefusals", 1, 0, later + MoreFlameAltarsMod.KeyNoteMs, (Func<string>)(() => "still unavailable"));
            Check(log.ToString().Contains("pin key (F6)") && !pin.Consume,
                "rebinding changes the logged key without making a resting key consume it");
        }
        finally
        {
            Console.SetError(stderr);
            Call("StopPreview");
            Get<KeyListener?>("_pvListener")?.Dispose();
            Client.Tick -= (TickHandler)Delegate.CreateDelegate(typeof(TickHandler), mod, type.GetMethod("OnWindowKeyTick", hidden)!);
            Ui.Screens.Changed -= (Action<GameScreen, GameScreen>)Delegate.CreateDelegate(typeof(Action<GameScreen, GameScreen>), mod,
                type.GetMethod("OnScreenForWindowKey", hidden)!);
            foreach (var binding in KeyBindings.All.Except(beforeKeys).ToArray()) binding.Dispose();
            typeof(Config).GetMethod("Reset", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
            configDir.SetValue(null, previousDir);
            Directory.Delete(root, recursive: true);
        }
        if (failures.Count > 0) throw new Exception(string.Join("; ", failures));
        return n;
    }

    // Supply only Client.Read; never subscribe native callbacks or load/execute a game binary.
    private sealed unsafe class OfflineClient : IDisposable
    {
        private const BindingFlags statics = BindingFlags.Static | BindingFlags.NonPublic;
        private readonly FieldInfo _table = typeof(Client).GetField("_table", statics)!;
        private readonly FieldInfo _subscribed = typeof(Client).GetField("_subscribed", statics)!;
        private readonly object _oldTable;
        private readonly object _oldSubscribed;
        private readonly nint _memory;
        public static ClientState State;

        public OfflineClient()
        {
            _oldTable = _table.GetValue(null)!;
            _oldSubscribed = _subscribed.GetValue(null)!;
            var tableType = _table.FieldType.GetElementType()!;
            _memory = Marshal.AllocHGlobal(Marshal.SizeOf(tableType));
            new Span<byte>((void*)_memory, Marshal.SizeOf(tableType)).Clear();
            Marshal.WriteIntPtr(_memory, (int)Marshal.OffsetOf(tableType, "State"), (nint)(delegate* unmanaged[Cdecl]<NativeState*, int>)&Read);
            _table.SetValue(null, Pointer.Box((void*)_memory, _table.FieldType));
            _subscribed.SetValue(null, -1);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeState
        {
            public uint Size, Side, Session, Generation, LocalPlayer, Flags, ClientSession, ServerSession;
            public ulong ClientSteps, ServerSteps;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static int Read(NativeState* s)
        {
            s->Side = 1;
            s->Session = (uint)State;
            s->LocalPlayer = State == ClientState.Menu ? 0u : 101u;
            s->ClientSession = s->ServerSession = 1;
            return 0;
        }

        public void Dispose()
        {
            _table.SetValue(null, _oldTable);
            _subscribed.SetValue(null, _oldSubscribed);
            Marshal.FreeHGlobal(_memory);
        }
    }
}
