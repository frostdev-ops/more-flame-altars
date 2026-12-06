// SPDX-License-Identifier: MIT
// A UI screen change must not be overwritten by the client tick finishing an older screen read.
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Kiln;
using MoreFlameAltars;

internal static unsafe class WindowScreenChecks
{
    public static int Run()
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var type = typeof(MoreFlameAltarsMod);
        var mod = new MoreFlameAltarsMod();
        var key = (KeyBinding)typeof(KeyBinding).GetConstructors(hidden).Single()
            .Invoke(["screen-review.window", KeyChord.Parse("Alt+5"), null, "window", "review", null]);
        type.GetField("_windowKey", hidden)!.SetValue(mod, key);
        type.GetField("_windowKeySaid", hidden)!.SetValue(mod, key.Key);
        var tick = type.GetMethod("OnWindowKeyTick", hidden)!;
        var changed = type.GetMethod("OnScreenForWindowKey", hidden)!;
        var play = new GameScreen(GameUiState.Play, HudScreen.InGame, ScreenKind.InGame, 0, null, 0, 1);
        var chat = new GameScreen(GameUiState.Play, HudScreen.TextChat, ScreenKind.Chat, 0, null, 0, 2);
        using var screens = new OfflineScreens();
        Task? ticking = null, changing = null;
        try
        {
            ticking = Task.Run(() => tick.Invoke(mod, [default(TickInfo)]));
            if (!Sampled.Wait(TimeSpan.FromSeconds(5))) throw new Exception("screen review: the tick never sampled its screen");
            changing = Task.Run(() => changed.Invoke(mod, [play, chat]));
            // Before the fix, the UI update completes while the tick still holds its old play reading. With the
            // fix, it waits for the tick's read+write, then applies the newer chat screen last.
            changing.Wait(TimeSpan.FromMilliseconds(250));
            Release.Set();
            Task.WaitAll(ticking, changing);
            if (key.Consume) throw new Exception("the tick's stale play reading overwrote the chat event and stole the window key from chat");
            if (!key.Enabled) throw new Exception("a chat screen must leave the diagnostic binding enabled");
            return 2;
        }
        finally
        {
            Release.Set();
            if (ticking is not null) ticking.GetAwaiter().GetResult();
            if (changing is not null) changing.GetAwaiter().GetResult();
        }
    }

    private static readonly ManualResetEventSlim Sampled = new(), Release = new();
    private static int _reads;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeScreen
    {
        public uint Size;
        public byte UiState, HudScreen, Crafting, Available;
        public uint Interaction, Station, Workshop, Recipe, Language, UiThread;
        public ulong Frame;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int Read(NativeScreen* s)
    {
        // ScreenNow reads Available first, then Current. Freeze the latter with the old play screen.
        if (Interlocked.Increment(ref _reads) == 2)
        {
            Sampled.Set();
            Release.Wait(TimeSpan.FromSeconds(5));
        }
        s->UiState = (byte)GameUiState.Play;
        s->HudScreen = (byte)HudScreen.InGame;
        s->Available = 1;
        return 0;
    }

    private sealed class OfflineScreens : IDisposable
    {
        private readonly FieldInfo _table;
        private readonly object _oldTable;
        private readonly nint _memory;

        public OfflineScreens()
        {
            Sampled.Reset();
            Release.Reset();
            _reads = 0;
            var native = typeof(Ui).Assembly.GetType("Kiln.UiNative")!;
            _table = native.GetField("_table", BindingFlags.Static | BindingFlags.NonPublic)!;
            _oldTable = _table.GetValue(null)!;
            var tableType = _table.FieldType.GetElementType()!;
            var size = Marshal.SizeOf(tableType);
            _memory = Marshal.AllocHGlobal(size);
            new Span<byte>((void*)_memory, size).Clear();
            Marshal.WriteInt32(_memory, size);  // ServiceHeader.Size: enable the GetScreen slot
            Marshal.WriteIntPtr(_memory, (int)Marshal.OffsetOf(tableType, "GetScreen"), (nint)(delegate* unmanaged[Cdecl]<NativeScreen*, int>)&Read);
            _table.SetValue(null, Pointer.Box((void*)_memory, _table.FieldType));
        }

        public void Dispose()
        {
            _table.SetValue(null, _oldTable);
            Marshal.FreeHGlobal(_memory);
        }
    }
}
