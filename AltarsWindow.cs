// SPDX-License-Identifier: MIT
// The window in a player's game: opened by the server's answer to /altars, to the window key (Kiln menu > Keys, no key by
// default) or to the pause menu's "Flame Altars" entry, for a player without the chat. It shows the world's Flame level, altars and
// water sources, the build area, the numbers at every level, and the mod's settings; an admin can change the settings
// (saved on the server; the window says when each applies) and the world's Flame level. It draws on the render thread
// from the last state the server sent; every change goes to the server, which checks the permission and answers.
using Kiln;

namespace MoreFlameAltars;

public sealed partial class MoreFlameAltarsMod
{
    // The game's own lists, Flame level 0 to 20 (game data 1287369): the "game" column and the preview of new settings.
    // A game update with another number of levels hides both.
    private static readonly int[] GameAltars = [1, 2, 4, 6, 8, 10, 11, 12, 13, 14, 15, 16, 16, 16, 16, 16, 16, 16, 16, 16, 16];
    private static readonly int[] GameWater = [1, 1, 1, 1, 5, 10, 20, 30, 40, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50];

    /// <summary>The game's own number of Flame Altars at <paramref name="level"/> (the last one above the list).</summary>
    internal static int GameAltarsAt(uint level) => GameAltars[(int)Math.Min(level, (uint)GameAltars.Length - 1)];

    private UiWindow? _window;
    private volatile AltarsState? _state;
    private int[]? _edit;                      // the settings being edited (render thread)
    private int _flameEdit = -1;
    private bool _flameSure;
    private volatile string _result = "";
    private volatile bool _resultOk = true;
    private int[]? _booted;                    // the settings this game started with (its own table)
    private readonly object _uiLock = new();
    private bool _resetEdits;
    private uint _uiSession;
    private long _openAskedAt;      // when the window key or the pause menu asked the server for the window; 0: no ask (_uiLock)
    private uint _openAskedSession;

    internal const string WindowKeyId = "more-flame-altars.window";

    /// <summary>The window key has no key by default: the letters the game leaves free (G, K, T, Y) are taken by mods many
    /// players run (Quick Deposit, Town Portals, Busy Hands), and a Kiln binding takes its key from the game and from them.
    /// The pause menu's entry needs no key.</summary>
    internal const string WindowKeyDefault = "None";

    /// <summary>An ask for the window the server has not answered within this time opens nothing any more.</summary>
    internal const long OpenAskMs = 10_000;

    private KeyBinding? _windowKey;
    private readonly object _windowKeyLock = new();  // serialize a tick's screen read+write with UI screen changes
    private KeyChord _windowKeySaid;   // the window key kiln.log last named (client tick)
    private long _windowKeyNoteAt;     // the last press kiln.log told of (any thread)

    /// <summary>A press of the window key or the pin key that opens nothing is told in kiln.log at most this often per key.</summary>
    internal const long KeyNoteMs = 2000;

    /// <summary>The window's options. ClassicLook: the window is a fixed 580 x 720 pixels times the display's scale, so it keeps the
    /// look and the room it had up to 0.5.7. Kiln draws a window of a mod made for mod API 0.2.35 or later in the game look, with
    /// larger text at the game's UI scale: 0.5.8, built on Kiln 0.2.0-dev.32.24 (API 0.2.48), drew about 1.8 times the text in the
    /// same space, and its tables were cramped.</summary>
    internal static UiWindowOptions WindowOptions() =>
#pragma warning disable KILNX033 // the redesign's option: this window stays as it was
        new() { StartOpen = false, Width = 580, Height = 720, ClassicLook = true };
#pragma warning restore KILNX033

    private void OpenWindow()
    {
        _booted = SettingIndex.Of(Cfg().Value);
        _window = Ui.Window("Flame Altars", Draw, WindowOptions());
        if (!Client.IsDedicatedServer) StartWindowAccess();
    }

    /// <summary>A player's game: the window without the chat (single-player has none). A key, rebindable in the Kiln menu's
    /// Keys page (no key by default), and an entry in the game's pause menu (Kiln lists it under Kiln menu > Mods > Menu
    /// entries when the pause menu has no room for it). Each failure leaves /altars as it was.
    /// Since 0.5.8 the key's binding stays switched on: Kiln drops a press of a switched-off binding before the mod sees it,
    /// so a key that stayed off said nothing anywhere (HadToRegister, 12-04: L, Alt+5 and PrtSc did nothing, and kiln.log had
    /// no line). The screen now decides only whether the key is kept from the game (<see cref="KeyBinding.Consume"/>: in
    /// play), and a press that opens nothing says why in kiln.log.</summary>
    private void StartWindowAccess()
    {
        try
        {
            _windowKey = KeyBindings.Register(WindowKeyId, WindowKeyDefault, OnWindowKey,
                "Flame Altars window: open it, as /altars does (again: close it)", PreviewCategory);
            SetWindowKeyLive(ScreenNow());
            Ui.Screens.Changed += OnScreenForWindowKey;
            Client.Tick += OnWindowKeyTick;
            _windowKeySaid = _windowKey.Key;
            Log.Info($"More Flame Altars: the Flame Altars window key is {KeyWords(_windowKey.Key)} (Kiln menu > Keys > More Flame Altars)");
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Log.Warn($"More Flame Altars: no key for the Flame Altars window in this start ({e.GetType().Name}: {e.Message}); /altars opens it");
        }
        try
        {
            if (Ui.Menus.Add(MenuLocation.PauseMenu, "Flame Altars", OnPauseMenuEntry) is null)
                Log.Info("More Flame Altars: the game's pause menu takes no entries on this build; /altars or the window key opens the window");
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Log.Warn($"More Flame Altars: no pause menu entry for the Flame Altars window in this start ({e.GetType().Name}: {e.Message}); /altars opens it");
        }
    }

    private static ScreenKind ScreenNow() => Ui.Screens.Available ? Ui.Screens.Current.Kind : ScreenKind.None;

    /// <summary>The window key works in play (the HUD, a screen Kiln does not know, none known), as the placement preview's
    /// pinned keys do: not in the text chat, whose keys are the player's typing, nor in a menu.</summary>
    internal static bool WindowKeyLive(ScreenKind screen) => PinKeysLive(screen);

    /// <summary>The game's UI thread: while the chat or a menu is up the key is left to them (not kept from the game).</summary>
    private void OnScreenForWindowKey(GameScreen before, GameScreen now)
    {
        lock (_windowKeyLock) SetWindowKeyLive(now.Kind);
    }

    /// <summary>The key stays on; in play it is kept from the game, elsewhere the game gets it as if the key were unbound.</summary>
    private void SetWindowKeyLive(ScreenKind screen)
    {
        if (_windowKey is not { } key) return;
        key.Enabled = true;
        key.Consume = WindowKeyLive(screen);
    }

    /// <summary>The client tick: the screen again (a missed screen change cannot leave the key wrong for longer than a
    /// tick), the key's name in kiln.log when the player gives it another one (support reports have no keys file), and an
    /// ask for the window that the server never answered.</summary>
    private void OnWindowKeyTick(in TickInfo tick)
    {
        if (_windowKey is not { } key) return;
        lock (_windowKeyLock) SetWindowKeyLive(ScreenNow());
        if (key.Key != _windowKeySaid)
        {
            _windowKeySaid = key.Key;
            Log.Info($"More Flame Altars: the Flame Altars window key is now {KeyWords(key.Key)}");
        }
        long asked;
        lock (_uiLock)
        {
            asked = _openAskedAt;
            if (asked == 0 || Environment.TickCount64 - asked < OpenAskMs) return;
            _openAskedAt = 0;
        }
        Log.Warn($"More Flame Altars: the Flame Altars window was asked for (window key or pause menu), but no answer came from " +
                 $"the server within {OpenAskMs / 1000} s, so it did not open");
    }

    /// <summary>The window key (the game's window thread): opens the window as /altars does; again, closes it. A press
    /// that opens nothing says why in kiln.log.</summary>
    private void OnWindowKey()
    {
        var why = WindowKeyRefusal(ScreenNow(), Client.InGame, !Client.LocalPlayer.IsNone);
        if (why is null && _windowKey is { Consume: false })
            why = "the screen had just changed and the game had the key; press it again";  // set again within a tick
        if (why is null && _window is { Open: true } w)
        {
            w.Hide();
            return;
        }
        why ??= AskWindow();
        if (!KeyNoteDue(ref _windowKeyNoteAt, Environment.TickCount64)) return;
        if (why is null) Log.Info($"More Flame Altars: the window key ({KeyWords(_windowKey?.Key ?? KeyChord.None)}) asked the server for the Flame Altars window");
        else Log.Info($"More Flame Altars: the window key ({KeyWords(_windowKey?.Key ?? KeyChord.None)}) was pressed, but the Flame Altars window did not open: {why}");
    }

    /// <summary>The pause menu's entry.</summary>
    private void OnPauseMenuEntry()
    {
        if (AskWindow() is { } why) Log.Info($"More Flame Altars: the pause menu's Flame Altars entry opened nothing: {why}");
    }

    /// <summary>Why the window key opens nothing now (in words for kiln.log), or null: it asks for the window.</summary>
    internal static string? WindowKeyRefusal(ScreenKind screen, bool inGame, bool hasPlayer) =>
        !inGame ? "no world is running"
        : !hasPlayer ? "your character is not in the world yet"
        : !WindowKeyLive(screen) ? $"the game shows {ScreenWords(screen)}, and the key opens the window only in play"
        : null;

    /// <summary>A game screen in words for kiln.log.</summary>
    internal static string ScreenWords(ScreenKind screen) => screen switch
    {
        ScreenKind.InGame => "play",
        ScreenKind.Chat => "the text chat",
        ScreenKind.PauseMenu => "the pause menu",
        ScreenKind.MainMenu => "the main menu",
        ScreenKind.None => "an unknown screen",
        ScreenKind.Other => "a screen Kiln does not name",
        _ => $"a menu ({screen})",
    };

    /// <summary>A key as kiln.log names it ("L", "Alt+5", "Pad:RS"; "no key" when unbound).</summary>
    internal static string KeyWords(KeyChord key) => key.IsNone ? "no key" : key.ToString();

    /// <summary>Whether a refused press may go to kiln.log now (at most one in <see cref="KeyNoteMs"/>); any thread.</summary>
    internal static bool KeyNoteDue(ref long last, long now)
    {
        var before = Volatile.Read(ref last);
        if (before != 0 && now - before is >= 0 and < KeyNoteMs) return false;
        return Interlocked.CompareExchange(ref last, now, before) == before;
    }

    /// <summary>The window key and the pause menu's entry: ask the server for the window, the same answer /altars gets
    /// (on a world this game hosts, its own server part answers). A 0.5.0 server answers this ask as a plain Refresh:
    /// the window opens here when that state comes (<see cref="TakeOpenAsk"/>). Null when it asked (or the window is open
    /// already), else why not.</summary>
    private string? AskWindow()
    {
        if (_window is null) return "the window could not be made in this start";
        if (_window.Open) return null;
        if (!Client.InGame) return "no world is running";
        if (Client.LocalPlayer.IsNone) return "your character is not in the world yet";
        lock (_uiLock)
        {
            var now = Environment.TickCount64;
            var session = Client.ClientWorldSession;
            if (OpenAskLive(_openAskedAt, now, _openAskedSession, session)) return "still waiting for the server's answer";
            _openAskedAt = now;
            _openAskedSession = session;
        }
        // Opening belongs to the pending ask here, not an unconditional Open=true from the server: a late answer must
        // not open the window after the 10 s timeout. A plain Refresh works with every server since 0.5.0.
        if (Send(AltarsAction.Refresh)) return null;
        lock (_uiLock) _openAskedAt = 0;
        Hud.Toast("The Flame Altars window needs More Flame Altars on the server too.", ToastKind.Warning);
        return "the server did not take the ask (it needs More Flame Altars too)";
    }

    /// <summary>Whether this state answers this game's own ask for the window; the ask is used up by the first state after it.</summary>
    private bool TakeOpenAsk()
    {
        var at = _openAskedAt;
        _openAskedAt = 0;
        return OpenAskLive(at, Environment.TickCount64, _openAskedSession, Client.ClientWorldSession);
    }

    /// <summary>An ask for the window still opens it: made, in this world, less than <see cref="OpenAskMs"/> ago.</summary>
    internal static bool OpenAskLive(long askedAt, long now, uint askedSession, uint session) =>
        askedAt != 0 && now - askedAt is >= 0 and < OpenAskMs && askedSession == session;

    /// <summary>Client: a new state from the server (main thread).</summary>
    private void OnState(AltarsState s)
    {
        lock (_uiLock) ApplyState(s);
    }

    private void ApplyState(AltarsState s)
    {
        if (_joinLogPending && !s.Hosted)
        {
            _joinLogPending = false;
            var cfg = Cfg().Value;
            Log.Info(JoinLine(ServerDecides(s.Running, s.Reach, s.MergedZones),
                YourGame(_booted ?? SettingIndex.Of(cfg), cfg.PlacementPreview, cfg.PreviewOutlines, ReachNow(), MergedZonesNow())));
        }
        var open = TakeOpenAsk() | s.Open;  // the ask is used up either way
        var first = _state is null || open || _resetEdits;
        _uiSession = Client.ClientWorldSession;
        _state = s;
        if (first)
        {
            _resetEdits = false;
            _edit = (int[])s.Saved.Clone();
            _flameEdit = s.FlameLevel;
            _flameSure = false;
        }
        if (open && _window is not null)
        {
            _result = "";
            _window.Show();
        }
    }

    private void OnResult(AltarsResult r)
    {
        lock (_uiLock) ApplyResult(r);
    }

    private void ApplyResult(AltarsResult r)
    {
        _resultOk = r.Ok;
        _result = r.Text;
        if (r.Ok) _resetEdits = true;  // reset only when the next state brings the new saved values
        if (!_window?.Open ?? true) Hud.Toast(r.Text, r.Ok ? ToastKind.Success : ToastKind.Warning);
    }

    private void ResetWindow()
    {
        lock (_uiLock)
        {
            _window?.Hide();
            _state = null;
            _edit = null;
            _flameEdit = -1;
            _flameSure = false;
            _resetEdits = false;
            _result = "";
            _openAskedAt = 0;
        }
    }

    /// <summary>To the server (a joined game), or to this game's own server part (a world it hosts). False when the
    /// server did not take it.</summary>
    private bool Send(AltarsAction action, int[]? settings = null, int level = 0)
    {
        var request = new AltarsRequest(action, settings ?? new int[SettingIndex.Count], level);
        if (Client.IsHosting && !Client.LocalPlayer.IsNone)
        {
            var player = Client.LocalPlayer;
            var session = Client.ServerWorldSession;
            Context.Scheduler.Post(() =>
            {
                if (IsLocalHost(player) && session == Client.ServerWorldSession) OnRequest(request, player);
            });
            return true;
        }
        if (_ch is null || !_ch.SendToServer(request))
        {
            _resultOk = false;
            _result = "The server did not take the request (not connected to a server with More Flame Altars).";
            return false;
        }
        return true;
    }

    private void Draw(UiDraw ui)
    {
        lock (_uiLock)
        {
            if (!Client.InGame || _uiSession != Client.ClientWorldSession) { ResetWindow(); return; }
            DrawWindow(ui);
        }
    }

    private void DrawWindow(UiDraw ui)
    {
        var s = _state;
        if (s is null)
        {
            ui.Text("Waiting for the server. Type /altars in the chat.");
            return;
        }
        var edit = _edit ??= (int[])s.Saved.Clone();
        var restart = s.Hosted ? "when the host starts the game again" : "when the server starts again";

        // ---- this world
        ui.Separator("This world");
        if (s.FlameLevel < 0) ui.Text("No world is running.");
        else
        {
            ui.Text($"Flame level {s.FlameLevel} of {s.FlameMax}");
            ui.Text($"Flame Altars: {s.Altars} placed, {s.AltarsAllowed} allowed");
            ui.Text($"Water sources: {s.Water} placed, {s.WaterAllowed} allowed");
            ui.Text($"Build area: {AreaText(s.AreaByAltarLevel, s.Running[SettingIndex.BuildArea])}");
            ui.Text($"Placing reach: {ReachText(s.Reach)}");
            var next = s.FlameLevel + 1;
            if (next < s.AltarsByLevel.Length)
                ui.TextDisabled($"At Flame level {next}: {s.AltarsByLevel[next]} altars, {s.WaterByLevel[next]} water sources");
        }
        if (!s.Active) ui.Text(Color.Orange, "The mod's numbers are not active in this start.");
        if (s.Note.Length > 0) ui.TextWrapped(s.Note);
        if (!s.Hosted) DrawJoined(ui, s);
        // with the hook in, this game follows the server's altar numbers: only the other settings can differ then
        if (_booted is { } mine && !Client.IsHosting && Differs(mine, s.Running, AltarLimitHook.Installed))
            ui.TextWrapped("Your game started with other settings than the server's (yours: " + Describe(SettingIndex.From(mine)) +
                           "). Your game may then show or allow other numbers than the server. Set the same settings in your game " +
                           "(Kiln menu > Mods > More Flame Altars > Config) and restart it.");

        // ---- every level
        if (ui.CollapsingHeader("Every Flame level") && ui.BeginTable("levels", "Flame level", "Altars", "Game's altars", "Water sources", "Game's water"))
        {
            var known = s.AltarsByLevel.Length == GameAltars.Length;
            for (var level = 0; level < s.AltarsByLevel.Length; level++)
                ui.Row(level == s.FlameLevel ? $"{level} (now)" : $"{level}", $"{s.AltarsByLevel[level]}", known ? $"{GameAltars[level]}" : "?",
                    $"{s.WaterByLevel[level]}", known ? $"{GameWater[level]}" : "?");
            ui.EndTable();
        }
        if (ui.CollapsingHeader("Build area at every altar level") && ui.BeginTable("areas", "Altar level", "Build area", "Game's"))
        {
            for (var level = 1; level < GameBuildArea.Length; level++)
                ui.Row($"{level}", level - 1 < s.AreaByAltarLevel.Length ? $"{s.AreaByAltarLevel[level - 1]} m" : "?", $"{GameBuildArea[level]} m");
            ui.EndTable();
        }

        // ---- settings
        if (!s.CanManage)
        {
            ui.Separator("Settings");
            ui.TextWrapped(Describe(SettingIndex.From(s.Running)) is { Length: > 0 } d ? d + "." : "The game's own numbers.");
            ui.TextDisabled("Only admins can change the settings.");
        }
        else
        {
            var beyond = edit[SettingIndex.BeyondSixteen] != 0;
            var cap = beyond ? AltarHardCap : AltarCap;
            edit[SettingIndex.Altars] = Math.Min(edit[SettingIndex.Altars], cap);
            edit[SettingIndex.ExtraAltars] = Math.Min(edit[SettingIndex.ExtraAltars], cap - 1);

            ui.Separator("Flame Altars");
            ui.Slider("At least this many altars", ref edit[SettingIndex.Altars], 1, cap);
            ui.Tooltip("Every Flame level allows at least this many altars. A level where the game allows more keeps the game's number.");
            ui.Slider("Altars added to the game's", ref edit[SettingIndex.ExtraAltars], 0, cap - 1);
            ui.Tooltip("Added to the game's own number at every Flame level: the game's progression with more room.");
            ui.TextDisabled(AltarLimitHook.Installed ? "Applies at once." : $"Applies {restart}.");

            ui.Separator("Water sources");
            ui.Slider("At least this many water sources", ref edit[SettingIndex.WaterSources], 0, WaterCap);
            ui.Tooltip("0 leaves the game's numbers.");
            ui.Slider("Water sources added to the game's", ref edit[SettingIndex.ExtraWaterSources], 0, WaterCap - 1);
            ui.TextDisabled($"Applies {restart}.");

            ui.Separator("Build area");
            ui.Slider("Build area, percent of the game's", ref edit[SettingIndex.BuildArea], 100, BuildAreaCap);
            ui.Tooltip("Every Flame Altar's build area, scaled on all three sides, then capped at 239 m. 100 keeps the game's sizes.");
            ui.TextWrapped("Each side is capped at 239 m: levels 4-5 stop growing at 149%; levels 1-3 can scale up to 200%.");
            ui.TextDisabled($"One side: {BuildAreaAt(GameBuildArea[1], edit[SettingIndex.BuildArea]):0.#} m at altar level 1, " +
                            $"{BuildAreaAt(GameBuildArea[^1], edit[SettingIndex.BuildArea]):0.#} m at levels 4 and 5 " +
                            $"(the game's: {GameBuildArea[1]} and {GameBuildArea[^1]} m).");
            ui.TextDisabled($"Applies to new and placed altars {restart}.");
            if (edit[SettingIndex.BuildArea] < s.Running[SettingIndex.BuildArea])
                ui.TextWrapped("Smaller than now: terrain and building blocks outside the smaller areas are no longer base " +
                               "terrain, and they are gone after the next save and restart. Furniture and other placed items stay.");

            ui.Separator("Placing reach");
            if (!s.ReachKnown)
            {
                edit[SettingIndex.PlaceReach] = s.Saved[SettingIndex.PlaceReach];  // an older server keeps no placeReach
                ui.TextWrapped("This server's More Flame Altars is older than 0.5.2: it has no placeReach, and a Flame Altar is " +
                               $"placed within the game's {MinReach} m of your character. Update the server's mod to change it.");
            }
            else
            {
                ui.Slider("Reach, metres from your character", ref edit[SettingIndex.PlaceReach], MinReach, MaxReach);
                ui.Tooltip($"How far from your character a Flame Altar is placed. {MinReach} is the game's own. The default 32 leaves " +
                           "room to move a pinned altar (F5) its full 16 m from a spot up to 15 m away.");
                ui.TextWrapped("The game's own crosshair reaches at most 31 m whatever this says: farther spots are for the pin. " +
                               "Every player's game sets its own cursor from its own placeReach at its start, so set the same in " +
                               "every player's game; the server's value decides what is placed. Kiln compares it when a " +
                               "player joins: another value warns, or is refused on a server set to refuse other mod settings.");
                ui.TextDisabled($"Applies {restart}.");
            }

            ui.Separator("Experimental");
            if (ui.Checkbox($"Allow more than 16 altars, up to {AltarHardCap}", ref beyond))
                edit[SettingIndex.BeyondSixteen] = beyond ? 1 : 0;
            if (beyond)
            {
                ui.Text(Color.Orange, "Experimental: may crash your game.");
                ui.TextWrapped("The game is built for 16 bases. Past 16 nobody has tested it in a real game with this " +
                               "mod, and other mods' \"unlimited altars\" are reported to crash the game past about 36. Back up " +
                               "your save first. Every player needs the mod.");
                var merge = edit[SettingIndex.MergeBases] != 0;
                if (ui.Checkbox("Past 16 altar zones, make all altars one base", ref merge))
                    edit[SettingIndex.MergeBases] = merge ? 1 : 0;
                ui.TextWrapped(merge
                    ? "With more than 16 altar zones every altar is part of ONE base: comfort, base chests, beds and the rest work " +
                      "at every altar, but the journal lists one base and every base chest is shared by all altars."
                    : "The game's 16 bases stay. Altars 17 and up only let you build: no comfort, no crafting from base chests, " +
                      "no survivor beds, no animals, no journal entry, and which altars those are can change after a reload.");
                ui.TextDisabled("While more than 16 altar zones are merged, the server keeps both switches on (see the note above).");
            }
            else ui.TextDisabled("Off: the game's own limit of 16 altars.");

            ui.Separator();
            var preview = SettingIndex.From(edit);
            ui.TextWrapped("With these: " + (Describe(preview) is { Length: > 0 } p ? p : "the game's own numbers") + ".");
            if (s.AltarsByLevel.Length == GameAltars.Length && s.FlameLevel >= 0 && s.FlameLevel < GameAltars.Length)
                ui.TextDisabled($"At Flame level {s.FlameLevel}: {Effective(GameAltars[s.FlameLevel], preview.Altars, preview.ExtraAltars, CapOf(preview))} altars, " +
                                $"{Effective(GameWater[s.FlameLevel], preview.WaterSources, preview.ExtraWaterSources, WaterCap)} water sources");
            var changed = !edit.SequenceEqual(s.Saved);
            if (ui.Button("Save")) Send(AltarsAction.SaveSettings, (int[])edit.Clone());
            ui.SameLine();
            if (ui.Button("Undo")) _edit = (int[])s.Saved.Clone();
            ui.SameLine();
            if (ui.Button("Defaults")) _edit = SettingIndex.Of(new Settings());
            if (changed) ui.TextDisabled("Not saved yet.");
        }

        // ---- Flame level
        if (s.CanManage && s.FlameLevel >= 0)
        {
            ui.Separator("Flame level");
            ui.Slider("Flame level", ref _flameEdit, 1, Math.Max(1, s.FlameMax));
            ui.Checkbox("I know this changes the world's progress for everyone", ref _flameSure);
            if (ui.Button("Set the Flame level") && _flameSure && _flameEdit != s.FlameLevel)
            {
                Send(AltarsAction.SetFlameLevel, level: _flameEdit);
                _flameSure = false;
            }
            ui.TextDisabled("Lowering it is allowed; altars already placed stay, and the game decides what else follows.");
        }

        // ---- footer
        ui.Separator();
        if (_result.Length > 0) ui.Text(_resultOk ? Color.Green : Color.Orange, _result);
        if (ui.Button("Refresh")) Send(AltarsAction.Refresh);
        ui.SameLine();
        if (ui.Button("Close")) _window!.Open = false;
    }

    /// <summary>A joined game (0.5.3): what the server decides, with its values, and what is this game's own, with this game's
    /// merge state next to the server's.</summary>
    private void DrawJoined(UiDraw ui, AltarsState s)
    {
        var cfg = Cfg().Value;
        var mergedHere = MergedZonesNow();
        ui.Separator("Server decides");
        DrawRows(ui, "server", ServerDecides(s.Running, s.Reach, s.MergedZones));
        ui.TextDisabled(ServerDecidesNote);
        ui.Separator("Your game");
        DrawRows(ui, "mine", YourGame(_booted ?? SettingIndex.Of(cfg), cfg.PlacementPreview, cfg.PreviewOutlines, ReachNow(), mergedHere));
        ui.TextDisabled(YourGameNote);
        var rejoin = RejoinNote(_serverMerges, BaseMergeHook.Enabled, BaseMergeHook.KnownSystems, WatchLateNow);
        if ((MergeMismatch(s.MergedZones, mergedHere, rejoin, BaseMergeHook.Installed) ?? rejoin) is { } differs)
        {
            ui.Text(Color.Orange, "Your game's bases differ from the server's.");
            ui.TextWrapped(differs);
        }
    }

    private static void DrawRows(UiDraw ui, string id, IReadOnlyList<(string Name, string Value)> rows)
    {
        if (!ui.BeginTable(id, "Setting", "Value")) return;
        foreach (var (name, value) in rows) ui.Row(name, value);
        ui.EndTable();
    }

    /// <summary>The reach the server's game runs with, in words (the server's live item data; -1: a server before 0.5.2).</summary>
    internal static string ReachText(float reach) => reach <= 0
        ? $"within {MinReach} m of your character, the game's own (the server's More Flame Altars is older than 0.5.2)"
        : $"within {ReachWords(reach)} of your character" + (Math.Abs(reach - MinReach) < 0.01 ? " (the game's own)" : $" (the game's: {MinReach} m)") +
          (reach > PreviewGeometry.ReachMetres && reach < PreviewGeometry.UnlimitedReach
              ? $"; the game's own crosshair reaches {PreviewGeometry.ReachMetres:0} m, farther only from the pin" : "");

    /// <summary>The build area in words: one side at altar level 1 and at the top level, and the percent.</summary>
    private static string AreaText(int[] byLevel, int percent) =>
        byLevel.Length == 0 ? $"{percent}% requested, capped at {SafeBuildAreaMetres} m (sizes unavailable)"
        : $"{byLevel[0]} to {byLevel[^1]} m by altar level" + (percent == 100 ? " (the game's)" : $" ({percent}% requested, capped at {SafeBuildAreaMetres} m)");

    /// <summary>Whether this game's own start-up settings differ from the server's in a way that matters: with the hook
    /// in, the altar settings follow the server, so only the others count.</summary>
    internal static bool Differs(int[] mine, int[] server, bool hooked)
    {
        for (var i = 0; i < Math.Min(SettingIndex.Count, Math.Min(mine.Length, server.Length)); i++)
            if (!(hooked && SettingIndex.AltarSettings.Contains(i)) && mine[i] != server[i]) return true;
        return false;
    }

    /// <summary>What a level allows with these settings (the boot patch's rule).</summary>
    internal static int Effective(int game, int atLeast, int extra, int cap) =>
        Math.Max(game, Math.Clamp(Math.Max(game + Math.Max(0, extra), atLeast), 0, cap));
}
