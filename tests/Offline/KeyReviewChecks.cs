// SPDX-License-Identifier: MIT
// Drive the real registration, key callbacks, client step and server-state handling with no game or native library.
using System.Collections;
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

            // A real AskWindow queues the request the host's OnRequest will receive. Replay its server response
            // after expiry, including the Open bit OnRequest derives from that exact request.
            var window = (UiWindow)Activator.CreateInstance(typeof(UiWindow), hidden, null,
                ["key-review", (Action<UiDraw>)(_ => { }), new UiWindowOptions { StartOpen = false }, null], null)!;
            Set("_window", window);
            Call("StartWindowAccess");
            Call("AskWindow");
            var pending = (IEnumerable)typeof(ModContext).GetField("Pending", hidden)!.GetValue(context)!;
            var queued = pending.Cast<Action>().Last().Target!;
            // a Debug build keeps the request in an outer closure the lambda's closure links to; Release merges them
            static IEnumerable<object?> Captured(object? closure, int depth) =>
                closure is null || depth > 3 ? [] : closure.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                    .Select(f => f.GetValue(closure))
                    .SelectMany(v => v is not null && v.GetType().IsDefined(typeof(CompilerGeneratedAttribute), false)
                        ? Captured(v, depth + 1) : [v]);
            var request = Captured(queued, 0).OfType<AltarsRequest>().Single();
            Check(!request.OpensWindow, "a key ask leaves opening to the client's expiring pending ask, not the server's unconditional Open bit");
            var asked = Environment.TickCount64 - 5000;
            Set("_openAskedAt", asked);
            var queuedBefore = pending.Cast<Action>().Count();
            Call("AskWindow");
            Check(Get<long>("_openAskedAt") == asked, "a repeated ask does not restart the 10 s timeout");
            Check(pending.Cast<Action>().Count() == queuedBefore, "a repeated ask does not send a duplicate request");
            Set("_openAskedAt", Environment.TickCount64 - MoreFlameAltarsMod.OpenAskMs - 1);
            Call("OnWindowKeyTick", default(TickInfo));
            var response = new AltarsState(request.OpensWindow, true, false, true, "", 1, 20, 1, 16, 0, 1,
                [16, 0, 0, 0, 0, 1, 100], [16, 0, 0, 0, 0, 1, 100], [16, 16], [1, 1], [40, 80, 120, 160, 160]);
            Call("OnState", response);
            Check(!window.Open, "a late response to the actual key request cannot open the timed-out window");
            Call("OnState", response with { Open = true });
            Check(window.Open, "an explicit /altars response still opens the window without a pending key ask");
            window.Hide();
            Set("_openAskedAt", 0L);
            Call("AskWindow");
            Call("OnState", response);
            Check(window.Open && Get<long>("_openAskedAt") == 0, "an on-time answer opens the window and uses the ask once");
            window.Hide();
            Set("_windowKeyNoteAt", 0L);
            log.GetStringBuilder().Clear();
            for (var i = 0; i < 100; i++)
            {
                Call("OnWindowKey");
                Call("OnState", response);
                Call("OnWindowKey");  // close it again
            }
            Check(log.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Count(line => line.Contains("window key")) == 1,
                "successful window-key asks are rate-limited too");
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
