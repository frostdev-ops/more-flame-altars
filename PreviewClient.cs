// SPDX-License-Identifier: MIT
// The placement preview in a player's game. While the player holds a Flame Altar to place (and the preview is on, the
// default), it draws the new altar's build area where the crosshair points, the nearby altars' areas as dashed outlines
// with their names and sizes, and says whether the new altar would be a separate base or merge with one (now, or after an
// upgrade). The pin key holds the spot and looks at it from above (Kiln.Camera's local view: the picture only, the game's
// own camera and the character stay as they are): the starting and the upgraded areas, zoom steps fitted to each altar
// level's area, the wheel, panning, and moving the altar within 16 m, its height from the server's ground ray. The place
// key places it there through the game's own building input (Kiln.Client's BuildingInput), so the game's placement checks
// apply as for a click. Keyboard, mouse and controller; every key is in the Kiln menu's Keys page.
// Since 0.5.6 (HadToRegister's ask: he carried a spare altar only to see an area), the same view shows a placed altar's
// build area: look at an altar that stands and press the pin key. Its area now, its next levels' areas and the altars
// near it, from the server's zones as for the preview; nothing moves or is placed, and the same keys close it.
// Since 0.5.7 (HadToRegister again: an altar placed from above stood on top of the ground, turned 45 degrees) the pinned
// altar goes half a metre into the ground and faces along the grid as a hand-placed one does, and a card at the side sets
// its height (R/F) and facing (Q/E), drawn as a side view and a compass; the last choice is kept in the player's config.
//
// Threads: key handlers (window and pad threads) only queue gameplay and log missing-world/player refusals; the client
// tick (the game's main thread) decides everything
// and publishes one immutable frame; the render handler (render thread) draws that frame and nothing else of ours.
// The idea of a placement preview with an inspection view is from "Flame Altar Placement Preview" (Nexus 414); this is
// our own design and code, made without opening its files.
using System.Collections.Concurrent;
using System.Numerics;
using Kiln;

namespace MoreFlameAltars;

public sealed partial class MoreFlameAltarsMod
{
    private const string PreviewCategory = "More Flame Altars";
    private const long ZonesEveryMs = 5000;      // the zones are asked again this often while the preview shows

    // ------------------------------------------------------------------------------------------- shared with other threads

    /// <summary>The last zones the server sent, made ready for drawing (swapped whole).</summary>
    private sealed record PvData(PreviewZones Msg, PreviewZone[] Zones, Dictionary<int, string> Names, long At);

    /// <summary>One frame of the preview for the render thread (made on the client tick, swapped whole).</summary>
    /// <param name="FromLevel">The first of <paramref name="Levels"/> drawn, bold (a placed altar's level now; 1 for a new one).</param>
    /// <param name="Placed">A placed altar's build area (0.5.6): nothing moves, no circle to move in.</param>
    /// <param name="Hint">Only the one-line hint that the crosshair is on a placed altar (its headline).</param>
    /// <param name="Sink">A pinned altar's height control (0.5.7): metres under the ground; NaN when it does not show.</param>
    /// <param name="Quarter">The way a pinned altar faces: 0 north, 1 east, 2 south, 3 west; -1 none.</param>
    /// <param name="AimWords">The height and the facing in words; <paramref name="AimKeys"/> their keys, one line each.</param>
    /// <param name="Adjust">The controller's d-pad sets the height and facing now (LS), not the altar's spot.</param>
    private sealed record PvFrame(
        bool Pinned, bool TopDown, WorldPosition Altar, ZoneBox[] Levels, int ZoomLevel, Color Tone,
        string Headline, string Upgrade, string Probe, Color ProbeTone, string Keys, string? Notice,
        PvNear[] Near, bool Outlines, WorldPosition Origin, long Changed, int FromLevel = 1, bool Placed = false, bool Hint = false,
        double Sink = double.NaN, int Quarter = -1, string[]? AimWords = null, string[]? AimKeys = null, bool Adjust = false);

    /// <summary>A nearby altar as drawn: its zone, its label, whether the new altar would merge with its base.</summary>
    private sealed record PvNear(ZoneBox Box, WorldPosition AltarAt, string Label, bool Merges, bool Abandoned);

    /// <summary>Where a metre east and a metre north of the camera's target land on the screen (render thread to tick).</summary>
    private sealed record PvAxes(Vector2 East, Vector2 North);

    private volatile PvData? _pvData;
    private volatile PvFrame? _pvFrame;
    private volatile PvAxes? _pvAxes;
    private volatile int _pvServerHolding = -1;  // the server's word: -1 not said, 0 no, 1 holds a Flame Altar
    private volatile float _pvReach = -1;        // the reach the server said (its zones, its probes); -1: not said
    private volatile bool _pvPinnedNow;          // for the key listener
    private volatile bool _pvPadLast;            // the player's last press was on a controller
    private readonly ConcurrentQueue<PreviewProbe> _pvProbes = new();
    private readonly ConcurrentQueue<bool> _pvActs = new();  // from the key listener: true place, false cancel

    // ------------------------------------------------------------------------------------------- main thread only

    private PvKeys? _pvKeys;
    private KeyListener? _pvListener;
    private EventSubscription? _pvDraw;  // the render handler, only while the preview shows (no overlay frames otherwise)
    // held keys that went down while pinned: a binding switched off while its key was held never sees the release, so
    // its IsDown can stay true; a key counts as held only after a press this pin has seen
    private readonly HashSet<KeyBinding> _pvArmed = [];
    private PinView? _pin;
    private ScreenKind _pvScreen = ScreenKind.None;  // the game's screen at this client tick
    private uint _pvSession, _pvSeq, _pvProbeSeq;
    private int _pvLocalHeld = -1, _pvProbeRev = -1, _pvPinGen;
    private long _pvLastTick, _pvHeldNext, _pvHostAskNext, _pvZonesNext, _pvProbeNext, _pvProbeAsked, _pvChanged, _pvOffScreenSince;
    private uint _pvPinSeq;  // asks through this number predate the pin or its current height
    private WorldPosition _pvFace;  // where the player was when pinning: an altar facing "you" faces there (along the grid)
    private bool _pvAdjust;         // the controller's d-pad sets the height and facing (LS switches), not the spot
    private int _pvProbeAimRev = -1;
    private volatile bool _pvDead;  // the local player's character is dead (a host learns it from its server part)
    private volatile bool _pvInspectIdle;  // a host's server-side combat reading; unknown means no inspection
    private volatile string _pvInspectWhy = "";  // why that reading is not idle, for kiln.log (0.5.8)
    private long _pvInspectAt;
    private volatile bool _pvPinLive;      // the pin keys work now (their Consume): the tick's verdict (0.5.8)
    private long _pvPinNoteAt, _pvPinPadNoteAt;  // last refusal per binding (key callbacks and client tick)
    private (KeyChord Key, KeyChord Pad) _pvPinSaid;  // the pin keys kiln.log last named
    private string _pvLastHeadline = "";
    private bool _pvNoServer;
    private PreviewProbe? _pvProbe;
    private CameraLease? _pvLease;
    private bool _pvCamBusy, _pvCamFailed;
    private string? _pvCamWhy;
    private int _pvCamRev = -1;
    private long _pvCamAt;
    private PvPlacing? _pvPlacing;
    private AimState _pvAim = new(AimRead.Unknown, -1);  // the character's own aim while pinned (PreviewGeometry.Aim)
    private int _pvPlaceNo;                              // pinned place attempts this start, for kiln.log
    private PvPlaced? _pvPlaced;  // a placed altar's build area, open (0.5.6)
    private readonly HashSet<string> _pvShadowSaid = [];
    private readonly Dictionary<string, int> _pvStepErrors = [];

    /// <summary>One place request from the pin, from its submit to the game's answer (main thread).</summary>
    private sealed class PvPlacing
    {
        public required int No;
        public required BuildingInputRequest Request;
        public required WorldPosition At;
        public required long Since;
        public required double Distance;     // the server's metres from the character at the last probe, -1 unknown
        public required double Reach;        // the session's reach at the press (the server's, else the game's 8 m)
        public required AimState Aim;        // the character's own aim at the press
        public long DispatchedAt = -1;
        public bool Asked1, Asked2;
        public BuildingInputState Last = BuildingInputState.Queued;
    }

    /// <summary>A placed altar's build area seen from above (main thread): the altar the crosshair was on when the pin key
    /// was pressed, its zone as the server last sent it, and the camera over that zone (panned and zoomed, never moved).</summary>
    private sealed class PvPlaced
    {
        public required uint Altar;          // the server's id of the altar: its zone is found by it in every answer
        public required PreviewZone Zone;
        public required PinView View;
        public required long Opened;         // an answer that came after this and lacks the altar: it is gone
    }

    private sealed class PvKeys
    {
        public required KeyBinding Toggle, Outlines, Pin, PinPad;
        public required KeyBinding Up, Down, Left, Right, UpPad, DownPad, LeftPad, RightPad;
        public required KeyBinding PanUp, PanDown, PanLeft, PanRight, ZoomIn, ZoomOut, Closer, Farther, CloserPad, FartherPad;
        public required KeyBinding Place, PlacePad, CancelPad, Reset, ResetPad, OutlinesPad;
        public required KeyBinding Raise, Lower, TurnLeft, TurnRight, AdjustPad;

        private KeyBinding[]? _pinned;

        /// <summary>The keys of a pinned altar: on only while it is pinned.</summary>
        public KeyBinding[] Pinned => _pinned ??=
        [
            Up, Down, Left, Right, UpPad, DownPad, LeftPad, RightPad, PanUp, PanDown, PanLeft, PanRight, ZoomIn, ZoomOut,
            Closer, Farther, CloserPad, FartherPad, Place, PlacePad, CancelPad, Reset, ResetPad, OutlinesPad,
            Raise, Lower, TurnLeft, TurnRight, AdjustPad,
        ];

        private HashSet<KeyBinding>? _placed;

        /// <summary>The keys of a placed altar's build area (0.5.6): the pinned keys but placing and the reset; the moves pan.</summary>
        public HashSet<KeyBinding> Placed => _placed ??=
        [
            Up, Down, Left, Right, UpPad, DownPad, LeftPad, RightPad, PanUp, PanDown, PanLeft, PanRight, ZoomIn, ZoomOut,
            Closer, Farther, CloserPad, FartherPad, CancelPad, OutlinesPad,
        ];
    }

    /// <summary>A player's game: the keys, the key listener, the client tick and the drawing.</summary>
    private void StartPreview()
    {
        KeyBinding K(string name, string key, string what, bool pinnedOnly = true)
        {
            var b = KeyBindings.Register($"more-flame-altars.preview.{name}", key, null, what, PreviewCategory);
            b.Enabled = !pinnedOnly;
            return b;
        }
        _pvKeys = new PvKeys
        {
            Toggle = K("toggle", "Ctrl+F5", "Placement preview on or off", pinnedOnly: false),
            Outlines = K("outlines", "Shift+F5", "Placement preview: nearby altars' outlines and names on or off", pinnedOnly: false),
            // on for good (0.5.8): Consume says whether the key works now, so a press that opens nothing reaches the tick, which
            // says why in kiln.log (a switched-off binding's press never reaches the mod: HadToRegister's F5 at a placed altar
            // in Fort Kelvin, 12-05, left no trace)
            Pin = K("pin", "F5", "Placement preview: pin the altar and look from above (again: unpin); at a placed altar: see its build area", pinnedOnly: false),
            PinPad = K("pin.pad", "Pad:RS", "Placement preview: pin and look from above, or a placed altar's build area (controller)", pinnedOnly: false),
            Up = K("move.up", "W", "Pinned altar: move up the screen (build area view: pan)"),
            Down = K("move.down", "S", "Pinned altar: move down the screen (build area view: pan)"),
            Left = K("move.left", "A", "Pinned altar: move left (build area view: pan)"),
            Right = K("move.right", "D", "Pinned altar: move right (build area view: pan)"),
            UpPad = K("move.up.pad", "Pad:Up", "Pinned altar: move up the screen; build area view: pan (controller)"),
            DownPad = K("move.down.pad", "Pad:Down", "Pinned altar: move down the screen; build area view: pan (controller)"),
            LeftPad = K("move.left.pad", "Pad:Left", "Pinned altar: move left; build area view: pan (controller)"),
            RightPad = K("move.right.pad", "Pad:Right", "Pinned altar: move right; build area view: pan (controller)"),
            PanUp = K("pan.up", "Up", "Pinned view: pan up"),
            PanDown = K("pan.down", "Down", "Pinned view: pan down"),
            PanLeft = K("pan.left", "Left", "Pinned view: pan left"),
            PanRight = K("pan.right", "Right", "Pinned view: pan right"),
            ZoomIn = K("zoom.in", "WheelUp", "Pinned view: zoom in"),
            ZoomOut = K("zoom.out", "WheelDown", "Pinned view: zoom out"),
            Closer = K("level.down", "PageUp", "Pinned view: fit the next smaller altar level's area"),
            Farther = K("level.up", "PageDown", "Pinned view: fit the next larger altar level's area"),
            CloserPad = K("level.down.pad", "Pad:LB", "Pinned view: smaller altar level's area (controller)"),
            FartherPad = K("level.up.pad", "Pad:RB", "Pinned view: larger altar level's area (controller)"),
            Place = K("place", "Space", "Pinned altar: place it here (also a left click)"),
            PlacePad = K("place.pad", "Pad:A", "Pinned altar: place it here (controller)"),
            CancelPad = K("cancel.pad", "Pad:B", "Pinned altar or build area view: cancel (controller; Escape or a right click on the keyboard)"),
            Reset = K("reset", "Backspace", "Pinned altar: back to where it was pinned"),
            ResetPad = K("reset.pad", "Pad:X", "Pinned altar: back to where it was pinned (controller)"),
            OutlinesPad = K("outlines.pad", "Pad:Y", "Pinned view: nearby altars' outlines on or off (controller)"),
            Raise = K("raise", "R", "Pinned altar: a quarter metre higher"),
            Lower = K("lower", "F", "Pinned altar: a quarter metre deeper into the ground"),
            TurnLeft = K("turn.left", "Q", "Pinned altar: turn a quarter to the left"),
            TurnRight = K("turn.right", "E", "Pinned altar: turn a quarter to the right"),
            AdjustPad = K("adjust.pad", "Pad:LS", "Pinned altar: the d-pad sets its height and facing, or moves it again (controller)"),
        };
        var keys = _pvKeys;
        keys.Pin.OnPress = () => OnPinKey(false);
        keys.PinPad.OnPress = () => OnPinKey(true);
        SetPinLive(keys, false);
        _pvPinSaid = (_pvKeys.Pin.Key, _pvKeys.PinPad.Key);
        Log.Info($"More Flame Altars: the pin keys are {KeyWords(_pvKeys.Pin.Key)} and {KeyWords(_pvKeys.PinPad.Key)} (Kiln menu > Keys > More Flame Altars)");
        _pvListener = KeyInput.Listen(OnPreviewKey, KeyListenFlags.Own | KeyListenFlags.Pointer | KeyListenFlags.Pad);
        if (!_pvListener.Ok) Log.Info($"More Flame Altars: the placement preview's mouse and Escape keys are off here ({_pvListener.Reason})");
        Client.Tick += OnPreviewTick;
        Camera.Changed += OnPreviewCamera;
    }

    private void StopPreview()
    {
        if (_pvKeys is null) return;  // a dedicated server: never started
        Client.Tick -= OnPreviewTick;
        _pvDraw?.Dispose();
        _pvDraw = null;
        Camera.Changed -= OnPreviewCamera;
        if (_pvLease is { } lease) EndCamera(lease);
        _pvLease = null;
        _pvPinHint = null;
        _pvFrame = null;
    }

    /// <summary>The key listener (window thread, pad thread): while pinned, a left click places, a right click or Escape
    /// cancels, and none of them reaches the game; in a placed altar's build area view each of them closes it. Every press
    /// says which device the player uses.</summary>
    private bool OnPreviewKey(KeyPress p)
    {
        if (p.Down && !p.Owned && !p.Repeat) _pvPadLast = p.IsPad;
        if (!_pvPinnedNow || !p.Down || p.Owned || p.Captured || p.TextInput) return false;
        switch (p.VirtualKey)
        {
            case 0x01 when p.IsPointer: _pvActs.Enqueue(true); return true;   // left button: place
            case 0x02 when p.IsPointer: _pvActs.Enqueue(false); return true;  // right button: cancel
            case 0x1B when !p.IsPad: _pvActs.Enqueue(false); return true;     // Escape: cancel, no pause menu
            default: return false;
        }
    }

    // ------------------------------------------------------------------------------------------- messages (main thread)

    private void OnPreviewZones(PreviewZones m)
    {
        var sizes = m.Sizes;
        var zones = m.Zones.Select(z => new PreviewZone(z.Altar, new ZoneBox(z.Centre.X, z.Centre.Y, z.Centre.Z, z.Half.X, z.Half.Y, z.Half.Z),
            z.Abandoned, z.Base, z.AltarAt, PreviewGeometry.LevelOf(z.Half.X * 2, sizes))).ToArray();
        var names = new Dictionary<int, string>();
        for (var i = 0; i < m.BaseNames.Length; i++)
            if (!string.IsNullOrWhiteSpace(m.BaseNames[i])) names[i] = m.BaseNames[i];
        _pvData = new PvData(m, zones, names, Environment.TickCount64);
        _pvReach = m.Reach;  // -1 from a server before 0.5.2: the game's 8 m
        _pvNoServer = false;
    }

    private void OnPreviewProbe(PreviewProbe m) => _pvProbes.Enqueue(m);

    private void OnPreviewHolding(bool holding) => _pvServerHolding = holding ? 1 : 0;

    private void OnPreviewCamera(CameraChange c)
    {
        if (c.Kind != CameraChangeKind.Ended) return;
        Client.Post(() =>
        {
            if (_pvLease is not { } lease || lease != c.Lease) return;
            _pvLease = null;
            if (_pin is null && _pvPlaced is null) return;
            _pvCamFailed = true;
            _pvCamWhy = CameraEndWords(c.EndReason);
        });
    }

    /// <summary>To the server (a joined game), or to this game's own server part (a world it hosts).</summary>
    private bool PreviewAskServer(PreviewAsk ask)
    {
        if (Client.IsHosting)
        {
            var player = Client.LocalPlayer;
            if (player.IsNone) return false;
            var session = Client.ServerWorldSession;
            Context.Scheduler.Post(() =>
            {
                if (IsLocalHost(player) && session == Client.ServerWorldSession) OnPreviewAsk(ask, player);
            });
            return true;
        }
        var sent = _preview?.SendToServer(ask) ?? false;
        if (!sent) _pvNoServer = true;
        return sent;
    }

    // ------------------------------------------------------------------------------------------- the client tick

    private void OnPreviewTick(in TickInfo tick)
    {
        try { PreviewStep(); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // each different failure is said (up to 3 times each, 12 in all), with where it was thrown: 0.5.1 said only the
            // first of a start, so a key that failed later left nothing in kiln.log
            var what = $"{e.GetType().Name}: {e.Message}";
            var seen = _pvStepErrors.GetValueOrDefault(what);
            if (seen >= 3 || _pvStepErrors.Values.Sum() >= 12) return;
            _pvStepErrors[what] = seen + 1;
            var at = e.StackTrace?.Split('\n').FirstOrDefault()?.Trim() ?? "";
            Log.Warn($"More Flame Altars: the placement preview skipped a step ({what}){(at.Length > 0 ? $" {at}" : "")}");
        }
    }

    private void PreviewStep()
    {
        var now = Environment.TickCount64;
        var dt = _pvLastTick == 0 ? 0 : Math.Clamp((now - _pvLastTick) / 1000.0, 0, 0.1);
        _pvLastTick = now;
        var keys = _pvKeys!;
        if (!Client.InGame || Client.LocalPlayer.IsNone)
        {
            if (_pvSession != 0) PreviewReset();
            return;
        }
        if (_pvSession != Client.ClientWorldSession)
        {
            PreviewReset();
            _pvSession = Client.ClientWorldSession;
        }

        // the switches: a key that is also a key working now (the pinned altar's, the pin key) is that key's, not the switch's
        var live = LiveChords(keys);
        if (keys.Toggle.TakePresses() > 0 && !SwitchShadowed(keys.Toggle, "Placement preview on or off", live))
            SetPreviewSetting("placementPreview", s => s.PlacementPreview, on => $"Placement preview {(on ? "on" : "off")} ({Key(keys.Toggle)})");
        var outlines = keys.Outlines.TakePresses() > 0 && !SwitchShadowed(keys.Outlines, "Nearby altars' outlines on or off", live);
        if (outlines | ((_pin is not null || _pvPlaced is not null) && keys.OutlinesPad.TakePresses() > 0))
            SetPreviewSetting("previewOutlines", s => s.PreviewOutlines, on => $"Nearby altars' outlines {(on ? "on" : "off")} ({Key(keys.Outlines)})");
        var cfg = Cfg().Value;

        var holding = cfg.PlacementPreview ? Holding(now) : null;  // switched off: nothing of the player is read
        if (_pin is not null && (!cfg.PlacementPreview || holding == false))
            Unpin(cfg.PlacementPreview ? "You no longer hold a Flame Altar: the pin is gone." : null);
        if (_pvPlaced is not null && (!cfg.PlacementPreview || holding == true)) ClosePlaced(null);  // an altar in hand: the preview's
        if (_pvDead) { Unpin(null); ClosePlaced(null); }  // died while pinned: the game's own view, for the respawn
        var show = cfg.PlacementPreview && holding == true;
        _pvScreen = Ui.Screens.Available ? Ui.Screens.Current.Kind : ScreenKind.None;
        // not holding one: the placed altar the crosshair is on, whose build area the pin key shows (0.5.6); in play only
        var inspectIdle = cfg.PlacementPreview && holding != true && ReadInspectIdle(now);
        if (_pvPlaced is not null && !inspectIdle) ClosePlaced(null);  // combat takes back its camera and right-stick click
        var inspectLive = InspectKeysLive(_pvScreen, _window is { Open: true }, inspectIdle);
        var look = inspectLive && _pvPlaced is null ? LookedAtAltar(now) : null;
        var pinLive = (show && PreviewKeysLive()) || (inspectLive && (look is not null || _pvPlaced is not null));
        var wasLive = _pvPinLive;  // what the key did at the press: kept from the game (live) or left to it
        SetPinLive(keys, pinLive);
        SayPinKeys(keys);
        // every press of the pin keys comes here (0.5.8): one the game got (the key was resting), or one the key no longer
        // works for, opens nothing, and kiln.log says why
        int pinKey = keys.Pin.TakePresses(), pinPad = keys.PinPad.TakePresses();
        var pinPressed = pinKey + pinPad > 0;
        if (pinPressed && !(pinLive && wasLive))
        {
            NotePinRefusals(pinKey, pinPad, now, () => pinLive
                ? "it was pressed just as it started to work (the game had it); press it again"
                : PinRefusal(cfg.PlacementPreview, holding, _pvScreen, _window is { Open: true }, () => InspectBusyNow(now), () => InspectMissNow(now)));
            // at a placed altar, the screen says it too (0.5.10): a press that did nothing there left the player guessing
            if (CanExplainPinRefusal(pinLive, cfg.PlacementPreview, holding, _pvScreen, _window is { Open: true }, _pvDead))
                ExplainPinRefusal(pinKey > 0, pinPad > 0, now);
            pinPressed = false;
        }
        SetPinnedKeys();
        PlacingStep(now);
        if (!show && look is null && _pvPlaced is null)
        {
            ShowIdleHint(cfg.PlacementPreview, now);
            while (_pvActs.TryDequeue(out _)) { }
            return;
        }
        _pvPinHint = null; // aiming at an altar or starting a preview supersedes a refused key press
        _pvDraw ??= Events.On<RenderFrameEvent>(OnPreviewFrame);
        if (!show)
        {
            if (pinPressed)
            {
                if (_pvPlaced is not null) ClosePlaced(null);
                else if (look is not null) OpenPlaced(look, now);
            }
            if (_pvPlaced is not null) PlacedStep(now, dt);
            SetPinnedKeys();
            PublishPlaced(look);
            return;
        }

        WorldPosition? candidate = null;
        if (_pin is null && Crosshair.Available && Crosshair.TryGet(out var hit) && hit.IsHit && hit.Position is { } at) candidate = at;
        var around = _pin?.Origin ?? candidate ?? (Render.Camera.Valid ? Render.Camera.Pivot : (WorldPosition?)null);
        if (around is { } point) AskZones(now, point);

        if (pinPressed)
        {
            if (_pin is not null) Unpin(null);
            else if (candidate is { } c) PinAt(c, now);
            else
            {
                NotePinRefusals(pinKey, pinPad, now, () => "the crosshair has no point to pin; aim at the ground where the Flame Altar should stand");
                Hud.Toast("Aim at the ground where the Flame Altar should stand, then pin it.", ToastKind.Info, 3);
            }
        }
        if (_pin is not null) PinnedStep(now, dt);
        SetPinnedKeys();
        PublishFrame(now, candidate);
    }

    /// <summary>The pinned keys (and the clicks and Escape of the key listener) work only while pinned and in play.</summary>
    private void SetPinnedKeys()
    {
        var live = PreviewKeysLive();
        bool pinned = _pin is not null && live,
            placed = _pvPlaced is not null && InspectKeysLive(_pvScreen, _window is { Open: true }, true);
        // a key held into the chat, a menu or the Flame Altars window never reports its release to its switched-off
        // binding: held keys need a new press
        if ((_pin is not null && !live) || (_pvPlaced is not null && !placed)) _pvArmed.Clear();
        var keys = _pvKeys!;
        foreach (var b in keys.Pinned) b.Enabled = pinned || (placed && keys.Placed.Contains(b));
        _pvPinnedNow = pinned || placed;
    }

    /// <summary>The game's screen lets the pinned keys work: play (the HUD, a screen Kiln does not know, none known). Not the
    /// text chat, whose Escape, Backspace and arrows are the player's typing, nor a menu.</summary>
    internal static bool PinKeysLive(ScreenKind screen) => screen is ScreenKind.InGame or ScreenKind.Other or ScreenKind.None;

    /// <summary>The preview's keys work: in play (<see cref="PinKeysLive"/>) and not while the Flame Altars window is open.
    /// Kiln keeps a mod's key bindings firing while a mod's window has the input, so under the window (its key pressed
    /// while an altar is pinned, or /altars) Space would place the pinned altar, WASD move it and the right stick pan it.</summary>
    internal static bool PreviewKeysLive(ScreenKind screen, bool windowOpen) => PinKeysLive(screen) && !windowOpen;

    private bool PreviewKeysLive() => PreviewKeysLive(_pvScreen, _window is { Open: true });

    // Inspection is stricter than placement: it must never take the game's lock-on button on an unknown screen or
    // while combat/death is unknown. These are Kiln's named states, not game-build offsets or raw flag numbers.
    internal static bool InspectKeysLive(ScreenKind screen, bool windowOpen, bool idle) =>
        screen == ScreenKind.InGame && !windowOpen && idle;

    internal static bool InspectIdle(PlayerSnapshot? state) => state is not null && InspectBusy(state.Check) is null;

    /// <summary>The named states that keep inspection off: each must read false (unknown counts as busy).</summary>
    internal static readonly PlayerStateId[] InspectStates =
    [
        PlayerStateId.Dead, PlayerStateId.Spawning, PlayerStateId.InCombat, PlayerStateId.InRangeCombat, PlayerStateId.Blocking,
        PlayerStateId.Dodging, PlayerStateId.InTargetLockCombatMode,
    ];

    /// <summary>Why the character is not idle for inspection, in words for kiln.log ("InCombat", "Spawning unknown"), or
    /// null when every named state reads false.</summary>
    internal static string? InspectBusy(Func<PlayerStateId, bool?> check)
    {
        var busy = new List<string>();
        foreach (var state in InspectStates)
        {
            var on = check(state);
            if (on != false) busy.Add(on is null ? $"{state} unknown" : state.ToString());
        }
        return busy.Count == 0 ? null : NotIdle + " (" + string.Join(", ", busy) + ")";
    }

    /// <summary>The start of <see cref="InspectBusy"/>'s words: a reading of the character's state said "not idle" (unlike
    /// a reading that is missing, old or unreadable).</summary>
    internal const string NotIdle = "your character is not idle";

    /// <summary>A host's reading from its own server part counts this long (it is asked every 250 ms).</summary>
    internal const long InspectFreshMs = 500;

    private bool ReadInspectIdle(long now)
    {
        if (Client.IsHosting) return _pvInspectIdle && now - _pvInspectAt <= InspectFreshMs;
        try { return InspectIdle(PlayerStates.Read(Client.LocalPlayer)); }
        catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException or NotSupportedException) { return false; }
    }

    /// <summary><see cref="ReadInspectIdle"/>'s "no", in words (only after a refused press); null when idle.</summary>
    private string? InspectBusyNow(long now)
    {
        if (Client.IsHosting)
        {
            if (_pvInspectAt == 0) return "this game's own server part has not said yet whether your character is idle";
            if (now - _pvInspectAt > InspectFreshMs)
                return $"this game's own server part last said whether your character is idle {now - _pvInspectAt} ms ago (it counts for {InspectFreshMs} ms)";
            return _pvInspectIdle ? null : _pvInspectWhy is { Length: > 0 } why ? why : NotIdle;
        }
        try
        {
            return PlayerStates.Read(Client.LocalPlayer) is { } state ? InspectBusy(state.Check) : "your character's state cannot be read here";
        }
        catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException or NotSupportedException)
        {
            return $"your character's state cannot be read here ({e.GetType().Name}: {e.Message})";
        }
    }

    /// <summary>Why the crosshair is on no placed altar (only after a refused press).</summary>
    private string InspectMissNow(long now)
    {
        CrosshairHit? hit = null;
        string? unreadable = null;
        try
        {
            if (Crosshair.Available) hit = Crosshair.Read(out _);
            else unreadable = "the crosshair cannot be read on this game build";
        }
        catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException or NotSupportedException)
        {
            unreadable = $"the crosshair cannot be read ({e.GetType().Name})";
        }
        if (unreadable is not null) return unreadable;
        var d = _pvData;
        var zones = _pvNoServer ? null : d is not null && now - d.At <= ZonesEveryMs * 2 ? d.Zones : null;
        return PreviewGeometry.InspectMiss(zones, _pvNoServer, hit, Client.IsHosting);
    }

    /// <summary>Why a press of the pin key opened nothing, in words for kiln.log (0.5.8). The gates are the ones the client tick
    /// keeps the key live by, in the same order; the last two are read only when asked.</summary>
    internal static string PinRefusal(bool previewOn, bool? holding, ScreenKind screen, bool windowOpen, Func<string?> busy, Func<string> miss)
    {
        if (!previewOn) return "the placement preview is off (placementPreview; its on/off key or the settings switch it on)";
        if (holding == true)
            return windowOpen ? "the Flame Altars window is open"
                : $"the game shows {ScreenWords(screen)}, and the pin works only in play";
        if (screen != ScreenKind.InGame) return $"the game shows {ScreenWords(screen)}, and a placed altar's build area opens only in play";
        if (windowOpen) return "the Flame Altars window is open";
        return busy() ?? miss();
    }

    /// <summary>No client tick runs in the main menu. Only explain missing world/player here; all gameplay stays on the tick.</summary>
    private void OnPinKey(bool pad)
    {
        var why = !Client.InGame ? "no world is running"
            : Client.LocalPlayer.IsNone ? "your character is not in the world yet" : null;
        if (why is not null) NotePinRefusal(pad, Environment.TickCount64, () => why);
    }

    private void NotePinRefusals(int key, int pad, long now, Func<string> why)
    {
        string? reason = null;
        if (key > 0) NotePinRefusal(false, now, () => reason ??= why());
        if (pad > 0) NotePinRefusal(true, now, () => reason ??= why());
    }

    /// <summary>Any thread; keyboard and controller notices have independent atomic 2 s limits. Read reasons only if due.</summary>
    private void NotePinRefusal(bool pad, long now, Func<string> why)
    {
        ref var last = ref (pad ? ref _pvPinPadNoteAt : ref _pvPinNoteAt);
        if (!KeyNoteDue(ref last, now)) return;
        var key = pad ? _pvKeys!.PinPad : _pvKeys!.Pin;
        Log.Info($"More Flame Altars: the pin key ({KeyWords(key.Key)}) was pressed, but nothing opened: {why()}");
    }

    internal static bool CanExplainPinRefusal(bool pinLive, bool previewOn, bool? holding, ScreenKind screen, bool windowOpen, bool dead) =>
        !pinLive && previewOn && holding != true && screen == ScreenKind.InGame && !windowOpen && !dead;

    /// <summary>A refused press of the pin key near a placed altar: a hint says what to do (at most one in
    /// <see cref="PinHintMs"/>). Away from altars a press says nothing on the screen (the key is the game's there), nor while
    /// the character's state is not known (a moment's gap in the reading: kiln.log says it).</summary>
    private void ExplainPinRefusal(bool key, bool pad, long now)
    {
        WorldPosition? at = null;
        try
        {
            if (Crosshair.Available && Crosshair.TryGet(out var hit) && hit.IsHit && hit.Position is { } p) at = p;
        }
        catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException or NotSupportedException) { }
        var d = _pvData;
        var zones = _pvNoServer || d is null || now - d.At > PinHintZonesMs ? null : d.Zones;
        var near = at is { } point ? PreviewGeometry.NearestAltar(zones, point) : null;
        if (near is null) return;
        var busy = InspectBusyNow(now);
        if (busy is not null && !busy.StartsWith(NotIdle, StringComparison.Ordinal)) return;
        var keys = _pvKeys!;
        var binding = pad && !key ? keys.PinPad : keys.Pin;
        // a controller button (the right stick's click by default) is the game's lock-on in combat; a key on either row is not
        var text = PreviewGeometry.PinHint(near, busy, binding.Key.IsPad, Key(binding));
        if (text is null || !PinHintDue(ref _pvPinHintAt, now)) return;
        if (Render.Available)
            _pvPinHint = new PvFrame(false, false, default, [], 0, Neutral, text, "", "", Neutral, "", null, [], false, default, now, Hint: true);
        else Hud.Toast(text, ToastKind.Info, PinHintToastSeconds);
    }

    // A missed press can be the only reason to show a hint. It never enables a binding or takes the camera.
    private PvFrame? _pvPinHint;
    private void ShowIdleHint(bool enabled, long now)
    {
        if (enabled && !_pvDead && _pvScreen == ScreenKind.InGame && _window is not { Open: true } &&
            _pvPinHint is { } hint && now - hint.Changed is >= 0 and < PinHintToastSeconds * 1000L)
        {
            _pvFrame = hint;
            _pvDraw ??= Events.On<RenderFrameEvent>(OnPreviewFrame);
            return;
        }
        _pvPinHint = null;
        _pvFrame = null;
        _pvDraw?.Dispose();
        _pvDraw = null;
    }

    /// <summary>The altars a refused press is measured against may be this old: they stand where they stood.</summary>
    private const long PinHintZonesMs = 30_000;

    /// <summary>How long the hint stays on the screen, and at most one hint in <see cref="PinHintMs"/> (longer, so a player
    /// pressing again and again never stacks them).</summary>
    internal const int PinHintToastSeconds = 4;
    internal const long PinHintMs = 8_000;

    /// <summary>Whether the hint may show now (at most one in <see cref="PinHintMs"/>; the client tick only).</summary>
    internal static bool PinHintDue(ref long last, long now)
    {
        if (last != 0 && now - last is >= 0 and < PinHintMs) return false;
        last = now;
        return true;
    }

    private long _pvPinHintAt;

    /// <summary>The pin keys work now (kept from the game) or rest (the game gets them, the tick says why in kiln.log).</summary>
    private void SetPinLive(PvKeys keys, bool live)
    {
        keys.Pin.Enabled = keys.PinPad.Enabled = true;
        keys.Pin.Consume = keys.PinPad.Consume = live;
        _pvPinLive = live;
    }

    /// <summary>The pin keys' names in kiln.log when the player gives them others (support reports have no keys file).</summary>
    private void SayPinKeys(PvKeys keys)
    {
        if ((keys.Pin.Key, keys.PinPad.Key) == _pvPinSaid) return;
        _pvPinSaid = (keys.Pin.Key, keys.PinPad.Key);
        Log.Info($"More Flame Altars: the pin keys are now {KeyWords(keys.Pin.Key)} and {KeyWords(keys.PinPad.Key)}");
    }

    /// <summary>The game's screen keeps the pin: play, and the text chat (its keys rest meanwhile). A menu ends it.</summary>
    internal static bool PinKept(ScreenKind screen) => PinKeysLive(screen) || screen == ScreenKind.Chat;

    /// <summary>Whether the player holds a Flame Altar in hand: this game's own reading where it has one (a joined game
    /// reads its player on this thread), else the server's word. Null while neither has said.</summary>
    private bool? Holding(long now)
    {
        if (now >= _pvHeldNext)
        {
            _pvHeldNext = now + 250;
            if (!Client.IsHosting)
            {
                try
                {
                    _pvLocalHeld = PlayerStates.EquipmentOf(Client.LocalPlayer) is { } eq ? (eq.Held.Id == PreviewGeometry.FlameAltarItem ? 1 : 0) : -1;
                    _pvDead = PlayerStates.Is(Client.LocalPlayer, PlayerStateId.Dead);
                }
                catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException or NotSupportedException)
                {
                    _pvLocalHeld = -1;
                    _pvDead = false;
                }
            }
            else if (now >= _pvHostAskNext)
            {
                // a world this game hosts: its player is the server world's, read on the server's tick
                _pvHostAskNext = now + 250;
                var player = Client.LocalPlayer;
                Context.Scheduler.Post(() => TellHostHolding(player));
            }
        }
        var v = _pvLocalHeld >= 0 ? _pvLocalHeld : _pvServerHolding;
        return v < 0 ? null : v == 1;
    }

    private void AskZones(long now, WorldPosition point)
    {
        var d = _pvData;
        var stale = d is null || now - d.At > ZonesEveryMs || PreviewGeometry.Horizontal(d.Msg.Point, point) > 150;
        if (!stale || now < _pvZonesNext) return;
        _pvZonesNext = now + 1500;
        PreviewAskServer(new PreviewAsk(PreviewAskKind.Zones, ++_pvSeq, point));
    }

    private void PinAt(WorldPosition at, long now)
    {
        var sizes = _pvData?.Msg.Sizes ?? FallbackSizes();
        _pin = new PinView(at, sizes);
        _pvFace = Render.Camera.Valid ? Render.Camera.Pivot : at;  // the game's own view still: about the character
        var cfg = Cfg().Value;
        _pin.SetAim(cfg.PlaceDepth, cfg.PlaceFacing);  // the player's last choice (0.5.7)
        _pvAdjust = false;
        _pvProbeAimRev = -1;
        if (TryVisual(out var snap)) _pin.SetLens(snap.FieldOfViewDegrees, snap.AspectRatio);
        _pin.SetUp(GameViewUp(cfg.TopView));  // the view from above keeps the way the player looked (0.5.10)
        _pvPinGen++;
        _pvCamFailed = false;
        _pvCamWhy = null;
        _pvCamBusy = false;
        _pvCamRev = -1;
        _pvProbe = null;
        _pvProbeRev = -1;
        _pvProbeNext = 0;
        _pvPinSeq = _pvSeq;  // answers to an earlier pin's probes are not this one's
        while (_pvProbes.TryDequeue(out _)) { }
        while (_pvActs.TryDequeue(out _)) { }
        foreach (var b in _pvKeys!.Pinned) b.TakePresses();
        _pvArmed.Clear();
        _pvAxes = AxesFor(_pin.Up);  // until the next frame measures this view's directions
        _pvChanged = now;
        _pvOffScreenSince = 0;
    }

    /// <summary>The way the game's camera looks now, as the way up of a view from above (north with the topView setting
    /// NorthUp, or when Kiln has no camera).</summary>
    private static Vector3 GameViewUp(TopViewWay way)
    {
        if (way == TopViewWay.NorthUp) return Vector3.UnitZ;
        try
        {
            var cam = Render.Camera;
            return cam.Valid ? PreviewGeometry.TopViewUp(way, cam.Forward, cam.Up) : Vector3.UnitZ;
        }
        catch (KilnUnavailableException) { return Vector3.UnitZ; }
    }

    private static PvAxes AxesFor(Vector3 up)
    {
        var (east, north) = PreviewGeometry.ScreenAxes(up);
        return new PvAxes(east, north);
    }

    private void Unpin(string? why)
    {
        if (_pin is not { } pin) return;
        _pin = null;
        _pvAdjust = false;
        SaveAim(pin.Sink, pin.Facing);
        EndView(why);
    }

    /// <summary>Keeps the pinned altar's height and facing for the next pin (0.5.7): saved in the player's own config when
    /// they changed, on the mods' tick thread as <see cref="SetPreviewSetting"/> does. A kiln.log line, no toast.</summary>
    private void SaveAim(double sink, AltarFacing facing)
    {
        Context.Scheduler.Post(() =>
        {
            var cfg = Cfg();
            var changes = new List<(string Path, object Value)>();
            if (Math.Abs(cfg.Value.PlaceDepth - sink) > 1e-6) changes.Add(("placeDepth", sink));
            if (cfg.Value.PlaceFacing != facing) changes.Add(("placeFacing", facing));
            foreach (var (path, value) in changes)
            {
                bool ok;
                string error;
                _saving = true;
                try { ok = cfg.TrySet(path, value, out error); }
                catch (Exception e) when (e is InvalidOperationException or ArgumentException or IOException)
                {
                    ok = false;
                    error = e.Message;
                }
                finally { _saving = false; }
                if (ok) Log.Info($"More Flame Altars: the pin's {path} kept for next time ({value})");
                else Log.Warn($"More Flame Altars: the pin's {path} was not kept: {error}");
            }
        });
    }

    /// <summary>The view from above ends (a pin, a placed altar's area): the game's own view, the keys rest.</summary>
    private void EndView(string? why)
    {
        _pvPinGen++;
        if (_pvLease is { } lease) EndCamera(lease);
        _pvLease = null;
        _pvCamBusy = false;
        _pvPinnedNow = false;
        foreach (var b in _pvKeys!.Pinned) b.Enabled = false;
        while (_pvActs.TryDequeue(out _)) { }
        _pvChanged = Environment.TickCount64;
        if (why is not null) Hud.Toast(why, ToastKind.Info, 4);
    }

    private void PreviewReset()
    {
        Unpin(null);
        ClosePlaced(null);
        _pvLookAltar = null;
        if (_pvKeys is { } keys)
        {
            SetPinLive(keys, false);
            keys.Pin.TakePresses();  // from before this world (a press in the menu waits for the first tick): not this world's
            keys.PinPad.TakePresses();
        }
        _pvData = null;
        _pvPinHint = null;
        _pvFrame = null;
        _pvDraw?.Dispose();
        _pvDraw = null;
        _pvServerHolding = -1;
        _pvLocalHeld = -1;
        _pvDead = false;
        _pvInspectIdle = false;
        _pvInspectWhy = "";
        _pvInspectAt = _pvHeldNext = _pvHostAskNext = 0;
        if (_pvPlacing is { } open)
            PlaceLog(open.No, $"{open.Request}: left unanswered ({open.Last}): the world ended or changed", warn: true);
        _pvPlacing = null;
        _pvNoServer = false;
        _pvReach = -1;
        _pvSession = 0;
        while (_pvProbes.TryDequeue(out _)) { }
    }

    private static Vector3[] FallbackSizes() => PreviewGeometry.GameSizes.ToArray();

    /// <summary>The reach of this session: the server's word, the game's own 8 m when it said none (a server before 0.5.2)
    /// or has no More Flame Altars.</summary>
    private double SessionReach() => PreviewGeometry.SessionReach(_pvNoServer ? -1 : _pvReach);

    /// <summary>A joined game whose own reach (its placeReach at its start: the game's own cursor) is not the server's:
    /// the words for the hint, null when they agree. The server's decides what is placed.</summary>
    internal static string? ReachMismatch(double own, float serverSaid)
    {
        var server = PreviewGeometry.SessionReach(serverSaid);
        if (Math.Abs(PreviewGeometry.SessionReach(own) - server) < 0.05) return null;
        var whose = serverSaid > 0 ? "" : " (the game's own: its More Flame Altars is older than 0.5.2)";
        return $"Your game's own cursor places within {MoreFlameAltarsMod.ReachWords(own)} (your placeReach), this server within " +
               $"{MoreFlameAltarsMod.ReachWords(server)}{whose}, and the server decides. To match it, set placeReach in your game " +
               "(Kiln menu > Mods > More Flame Altars > Config) and restart it.";
    }

    private void PinnedStep(long now, double dt)
    {
        var pin = _pin!;
        var keys = _pvKeys!;
        // leaving the play screen (inventory, map, a menu) for a moment ends the pin; its keys rest at once (SetPinnedKeys)
        if (!PinKept(_pvScreen))
        {
            if (_pvOffScreenSince == 0) _pvOffScreenSince = now;
            else if (now - _pvOffScreenSince > 300) { Unpin(null); return; }
        }
        else _pvOffScreenSince = 0;
        _pvAim = ReadAim(pin.Pin);

        var placeKey = keys.Place.TakePresses() > 0;
        var placePad = keys.PlacePad.TakePresses() > 0;
        var place = placeKey || placePad;
        var how = placeKey ? Key(keys.Place) : placePad ? Key(keys.PlacePad) : "";
        // the height and the facing (0.5.7): R/F and Q/E; on a controller LS turns the d-pad over to them and back
        if (keys.AdjustPad.TakePresses() % 2 == 1)
        {
            _pvAdjust = !_pvAdjust;
            foreach (var b in (KeyBinding[])[keys.UpPad, keys.DownPad, keys.LeftPad, keys.RightPad]) _pvArmed.Remove(b);
        }
        var sinkSteps = keys.Lower.TakePresses() - keys.Raise.TakePresses();
        var turn = keys.TurnRight.TakePresses() - keys.TurnLeft.TakePresses();
        if (_pvAdjust)
        {
            sinkSteps += keys.DownPad.TakePresses() - keys.UpPad.TakePresses();
            turn += keys.RightPad.TakePresses() - keys.LeftPad.TakePresses();
        }
        if (sinkSteps != 0 && pin.StepSink(sinkSteps))
        {
            // Reach was measured to the old height. Drop its verdict before a place in this tick, and ignore any
            // replies already on the way for it; the next probe measures where the altar goes now.
            _pvProbe = null;
            _pvPinSeq = _pvSeq;
        }
        if (turn != 0) pin.Turn(turn, _pvFace);
        foreach (var b in (KeyBinding[])[keys.Up, keys.Down, keys.Left, keys.Right, keys.UpPad, keys.DownPad, keys.LeftPad, keys.RightPad,
                     keys.PanUp, keys.PanDown, keys.PanLeft, keys.PanRight])
        {
            if (b.TakePresses() > 0) _pvArmed.Add(b);
            else if (!b.IsDown) _pvArmed.Remove(b);
        }
        bool Held(KeyBinding b) => b.IsDown && _pvArmed.Contains(b);
        var cancel = keys.CancelPad.TakePresses() > 0;
        while (_pvActs.TryDequeue(out var act))
            if (act)
            {
                place = true;
                how = how.Length > 0 ? how : "left click";
            }
            else cancel = true;
        if (cancel) { Unpin(null); return; }
        if (place) { PlacePinned(now, how); if (_pin is null) return; }
        if (keys.Reset.TakePresses() + keys.ResetPad.TakePresses() > 0) pin.Reset();
        var steps = keys.Farther.TakePresses() + keys.FartherPad.TakePresses() - keys.Closer.TakePresses() - keys.CloserPad.TakePresses();
        if (steps != 0) pin.Step(Math.Sign(steps) * Math.Min(Math.Abs(steps), PreviewGeometry.Levels));
        var wheel = keys.ZoomIn.TakePresses() - keys.ZoomOut.TakePresses();
        if (wheel != 0) pin.Wheel(wheel);

        var axes = _pvAxes;
        Vector2 east = axes?.East ?? Vector2.Zero, north = axes?.North ?? Vector2.Zero;
        static float Axis(bool neg, bool pos) => (pos ? 1 : 0) - (neg ? 1 : 0);
        var move = new Vector2(Axis(Held(keys.Left) || Held(keys.LeftPad), Held(keys.Right) || Held(keys.RightPad)),
            Axis(Held(keys.Up) || Held(keys.UpPad), Held(keys.Down) || Held(keys.DownPad)));
        if (move != Vector2.Zero)
        {
            var (dx, dz) = PreviewGeometry.ScreenToWorld(east, north, Vector2.Normalize(move));
            pin.Move(dx, dz, PreviewGeometry.PinSpeed * dt);
        }
        var pan = new Vector2(Axis(Held(keys.PanLeft), Held(keys.PanRight)), Axis(Held(keys.PanUp), Held(keys.PanDown)));
        var pad = PreviewKeysLive() && PadInput.Available ? PadInput.Read() : (PadState?)null;
        if (pad is { Connected: true, RightStick: var stick } && stick != Vector2.Zero)
            pan += new Vector2(stick.X, -stick.Y);  // the stick's y grows upwards, the screen's downwards
        // Kiln can't hold the left stick: it still walks the character while pinned, so the reach the last probe measured
        // goes stale; while it is pushed the probes come as for a moving pin (review of 0.5.2)
        var walking = pad is { Connected: true, LeftStick: var walk } && walk.Length() > PreviewGeometry.WalkStick;
        if (pan != Vector2.Zero)
        {
            var strength = Math.Min(1f, pan.Length());
            var (dx, dz) = PreviewGeometry.ScreenToWorld(east, north, Vector2.Normalize(pan));
            var speed = pin.Height * 0.9;  // about a screen's half-height a second
            pin.Pan(dx * speed * dt * strength, dz * speed * dt * strength);
        }

        // the ground under the moved altar, from the server: at most 10 asks a second while it moves (or the character walks),
        // one a second while both stand (the reach and the altar count it shows stay current)
        // a new height asks too: the server's reach is to where the altar goes (0.5.7; an older server measures to the ground)
        if (PreviewGeometry.ProbeDue(pin.MoveRevision != _pvProbeRev || pin.AimRevision != _pvProbeAimRev || walking,
                now - _pvProbeAsked, now, _pvProbeNext))
        {
            _pvProbeNext = now + PreviewGeometry.ProbeEveryMs;
            _pvProbeAsked = now;
            _pvProbeRev = pin.MoveRevision;
            _pvProbeAimRev = pin.AimRevision;
            _pvProbeSeq = ++_pvSeq;
            PreviewAskServer(new PreviewAsk(PreviewAskKind.Probe, _pvProbeSeq, pin.Pin, (float)pin.Sink));
        }
        while (_pvProbes.TryDequeue(out var probe))
        {
            if (probe.Seq <= _pvPinSeq || probe.Seq > _pvProbeSeq || (_pvProbe is { } last && probe.Seq < last.Seq)) continue;  // another pin's, or older
            if (PreviewGeometry.PinLeft(probe))
            {
                Unpin("You are far from the pinned altar now: the pin is gone.");
                return;
            }
            if (PreviewGeometry.Horizontal(probe.At, pin.Pin) > 2) continue;  // for a spot the altar has moved away from
            if (probe.Verdict == ProbeVerdict.Unknown && _pvProbe is { Verdict: not ProbeVerdict.Unknown }) continue;  // a step the server could not look
            _pvReach = probe.Reach;
            _pvProbe = probe with { Verdict = PreviewGeometry.Reread(probe.Verdict, probe.Distance, SessionReach()) };
            // where it was pinned, the crosshair's own hit is the height (a refresh does not move it to the server's ray)
            if (probe.Ground && (pin.Moved > 0.05 || !pin.HeightKnown)) pin.SetGround(probe.At);
        }
        CameraFollow(now);
    }

    // ------------------------------------------------------------------------------------------- a placed altar's build area

    /// <summary>The placed Flame Altar the crosshair is on, from the server's zones near it; null when none or not known.
    /// The zones are asked as for the preview (every few seconds at most), and only while the crosshair is on a thing (a
    /// placed object, a creature), not on the ground.</summary>
    private PreviewZone? LookedAtAltar(long now)
    {
        if (!Crosshair.Available || !Crosshair.TryGet(out var hit) || !hit.IsHit || !hit.HasEntity || hit.Position is not { } at) return null;
        AskZones(now, at);
        if (_pvData is not { } d || _pvNoServer || now - d.At > ZonesEveryMs * 2) return null;
        // a world this game hosts has the server's entity ids; a joined game's ids are its own, so there the position decides
        var look = PreviewGeometry.InspectTarget(d.Zones, hit, Client.IsHosting);
        if (look?.Altar != _pvLookAltar)
        {
            _pvLookAltar = look?.Altar;
            _pvChanged = now;  // the hint fades in
        }
        return look;
    }

    private uint? _pvLookAltar;

    private void OpenPlaced(PreviewZone z, long now)
    {
        var sizes = _pvData?.Msg.Sizes ?? FallbackSizes();
        var view = new PinView(new WorldPosition(z.Box.CX, z.AltarAt.Y, z.Box.CZ), sizes);
        if (TryVisual(out var snap)) view.SetLens(snap.FieldOfViewDegrees, snap.AspectRatio);
        view.SetUp(GameViewUp(Cfg().Value.TopView));  // the way the player looked at it (0.5.10)
        if (z.Level > 1) view.Step(z.Level, absolute: true);  // fitted to its area now
        _pvPlaced = new PvPlaced { Altar = z.Altar, Zone = z, View = view, Opened = now };
        _pvPinGen++;
        _pvCamFailed = false;
        _pvCamWhy = null;
        _pvCamBusy = false;
        _pvCamRev = -1;
        while (_pvActs.TryDequeue(out _)) { }
        foreach (var b in _pvKeys!.Pinned) b.TakePresses();
        _pvArmed.Clear();
        _pvAxes = AxesFor(view.Up);
        _pvChanged = now;
        _pvOffScreenSince = 0;
        Log.Info($"More Flame Altars: the build area of the Flame Altar at {At(z.AltarAt)} from above (level {z.Level}, " +
                 $"{Math.Max(z.Box.HX, z.Box.HZ) * 2:0} m)");
    }

    private void ClosePlaced(string? why)
    {
        if (_pvPlaced is null) return;
        _pvPlaced = null;
        EndView(why);
    }

    /// <summary>A placed altar's build area, open: its keys (nothing moves: the move keys pan as the arrows do), its zone from
    /// the server's answers (an upgrade shows), the camera over it. The pin's rules end it: a game menu, death, an altar in
    /// hand.</summary>
    private void PlacedStep(long now, double dt)
    {
        var placed = _pvPlaced!;
        var view = placed.View;
        var keys = _pvKeys!;
        if (_pvData is not { } current || now - current.At > ZonesEveryMs * 2)
        {
            ClosePlaced("The altar's build area is no longer being updated. Move closer and look at it again.");
            return;
        }
        if (_pvScreen is not (ScreenKind.InGame or ScreenKind.Chat))
        {
            if (_pvOffScreenSince == 0) _pvOffScreenSince = now;
            else if (now - _pvOffScreenSince > 300) { ClosePlaced(null); return; }
        }
        else _pvOffScreenSince = 0;
        var close = keys.CancelPad.TakePresses() > 0;
        while (_pvActs.TryDequeue(out _)) close = true;  // a click or Escape, from the key listener
        if (close) { ClosePlaced(null); return; }
        var steps = keys.Farther.TakePresses() + keys.FartherPad.TakePresses() - keys.Closer.TakePresses() - keys.CloserPad.TakePresses();
        if (steps != 0) view.Step(Math.Sign(steps) * Math.Min(Math.Abs(steps), PreviewGeometry.Levels));
        var wheel = keys.ZoomIn.TakePresses() - keys.ZoomOut.TakePresses();
        if (wheel != 0) view.Wheel(wheel);
        foreach (var b in (KeyBinding[])[keys.Up, keys.Down, keys.Left, keys.Right, keys.UpPad, keys.DownPad, keys.LeftPad, keys.RightPad,
                     keys.PanUp, keys.PanDown, keys.PanLeft, keys.PanRight])
        {
            if (b.TakePresses() > 0) _pvArmed.Add(b);
            else if (!b.IsDown) _pvArmed.Remove(b);
        }
        bool Held(params KeyBinding[] any) => any.Any(b => b.IsDown && _pvArmed.Contains(b));
        static float Axis(bool neg, bool pos) => (pos ? 1 : 0) - (neg ? 1 : 0);
        var pan = new Vector2(Axis(Held(keys.Left, keys.LeftPad, keys.PanLeft), Held(keys.Right, keys.RightPad, keys.PanRight)),
            Axis(Held(keys.Up, keys.UpPad, keys.PanUp), Held(keys.Down, keys.DownPad, keys.PanDown)));
        var pad = PreviewKeysLive() && PadInput.Available ? PadInput.Read() : (PadState?)null;
        if (pad is { Connected: true, RightStick: var stick } && stick != Vector2.Zero)
            pan += new Vector2(stick.X, -stick.Y);  // the stick's y grows upwards, the screen's downwards
        if (pan != Vector2.Zero)
        {
            var axes = _pvAxes;
            var strength = Math.Min(1f, pan.Length());
            var (dx, dz) = PreviewGeometry.ScreenToWorld(axes?.East ?? Vector2.Zero, axes?.North ?? Vector2.Zero, Vector2.Normalize(pan));
            var speed = view.Height * 0.9;  // about a screen's half-height a second
            view.Pan(dx * speed * dt * strength, dz * speed * dt * strength);
        }
        // the altar's zone as the server sends it now; an answer sent after the opening without it: the altar is gone
        AskZones(now, placed.Zone.AltarAt);
        if (_pvData is { } d && d.At > placed.Opened)
        {
            if (d.Zones.FirstOrDefault(z => z.Altar == placed.Altar) is { } zone) placed.Zone = zone;
            else { ClosePlaced("That Flame Altar is gone."); return; }
        }
        CameraFollow(now);
    }

    /// <summary>The frame of a placed altar's build area, or of the hint that the crosshair is on one.</summary>
    private void PublishPlaced(PreviewZone? look)
    {
        var keys = _pvKeys!;
        var d = _pvData;
        if (_pvPlaced is not { } placed)
        {
            var key = Key(_pvPadLast ? keys.PinPad : keys.Pin);
            if (key.Length == 0) key = Key(_pvPadLast ? keys.Pin : keys.PinPad);
            _pvFrame = look is null || key.Length == 0 ? null
                : new PvFrame(false, false, look.AltarAt, [], 0, Neutral, $"{key} · See this altar's build area", "", "", Neutral, "", null,
                    [], false, look.AltarAt, _pvChanged, Hint: true);
            return;
        }
        var me = placed.Zone;
        var view = placed.View;
        var zones = d?.Zones ?? [];
        var (levels, from) = PreviewGeometry.PlacedLevels(me, d?.Msg.Sizes ?? view.Sizes);
        var name = d is not null && d.Names.TryGetValue(me.Base, out var n) ? n : "Flame Altar";
        var merged = d?.Msg.MergedWorld ?? false;
        var baseLine = d is null ? "" : PreviewGeometry.PlacedBase(me, zones, merged, k => PreviewGeometry.BaseName(k, d.Names, zones, me.AltarAt));
        var near = d is null ? [] : zones.Where(z => z.Altar != me.Altar && PreviewGeometry.Horizontal(z.Box.Centre, me.AltarAt) < 400)
            .OrderBy(z => PreviewGeometry.Horizontal(z.Box.Centre, me.AltarAt)).Take(16)
            .Select(z => new PvNear(z.Box, z.AltarAt, NearLabel(z, d, me.AltarAt), !z.Abandoned && !me.Abandoned && (merged || z.Base == me.Base),
                z.Abandoned)).ToArray();
        var notice = _pvCamFailed ? $"The view from above is off here ({_pvCamWhy}); the build area shows in the normal view." : null;
        _pvFrame = new PvFrame(true, _pvLease is not null && !_pvCamFailed, me.AltarAt, levels, view.ZoomLevel, me.Abandoned ? AbandonedTone : SeparateTone,
            PreviewGeometry.PlacedHeadline(name, me), baseLine, "", Neutral, PlacedKeys(keys), notice, near, Cfg().Value.PreviewOutlines,
            view.Origin, _pvChanged, FromLevel: from, Placed: true);
    }

    private string PlacedKeys(PvKeys k) => _pvPadLast
        ? $"D-pad or right stick pan · {Key(k.CloserPad)}/{Key(k.FartherPad)} zoom · {Key(k.CancelPad)} close"
        : $"{Key(k.Up)}{Key(k.Left)}{Key(k.Down)}{Key(k.Right)} or arrows pan · wheel zoom · Esc or {Key(k.Pin)} close";

    // ------------------------------------------------------------------------------------------- the inspection camera

    private static void EndCamera(CameraLease lease)
    {
        try { _ = Camera.End(lease); }
        catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException) { }  // the lease ends with the world anyway
    }

    /// <summary>The camera the newest frame was drawn with (any thread); false while Kiln has none.</summary>
    private static bool TryVisual(out CameraVisualSnapshot snap)
    {
        snap = null!;
        try
        {
            if (Camera.GetVisual() is not { Ok: true, Snapshot: { } s }) return false;
            snap = s;
            return true;
        }
        catch (KilnUnavailableException) { return false; }
    }

    private bool CameraUsable(out string why)
    {
        try
        {
            var caps = Camera.GetCapabilities(CameraEndpoint.Local);
            if ((caps & CameraCapability.LocalPose) == 0) { why = Capabilities.Why("camera.local_pose"); return false; }
            if ((caps & CameraCapability.RenderedSnapshot) == 0) { why = Capabilities.Why("camera.rendered_snapshot"); return false; }
            why = "";
            return true;
        }
        catch (KilnUnavailableException e)
        {
            why = e.Message;
            return false;
        }
    }

    private void CameraFollow(long now)
    {
        var pin = _pin ?? _pvPlaced?.View;
        if (pin is null || _pvCamFailed || _pvCamBusy) return;
        var first = _pvLease is null;
        if (!first && pin.CameraRevision == _pvCamRev && now - _pvCamAt < 90_000) return;
        if (!first && now - _pvCamAt < 50) return;
        if (first && _pvCamRev != -1) return;  // the first request failed or is answered already
        if (first && !CameraUsable(out var why))
        {
            _pvCamFailed = true;
            _pvCamWhy = why;
            return;
        }
        var pose = CameraPose.LookAt(pin.Camera, pin.Target, pin.Up);  // straight down, the way the player looked up (0.5.10)
        var request = new CameraOverride(Path: new CameraPath([new CameraKey(TimeSpan.Zero, pose)]), Duration: TimeSpan.FromSeconds(120),
            Blend: new CameraBlend(TimeSpan.FromSeconds(first ? 0.35 : 0.12), TimeSpan.FromSeconds(0.35)));
        Task<CameraResult> task;
        try { task = _pvLease is { } lease ? Camera.Update(lease, request, CameraUpdateTiming.Restart) : Camera.SetLocal(request); }
        catch (Exception e) when (e is KilnUnavailableException or ArgumentException or InvalidOperationException)
        {
            // the pin goes on in the normal view: the lease's last view from above must not stay
            if (_pvLease is { } held) EndCamera(held);
            _pvLease = null;
            _pvCamFailed = true;
            _pvCamWhy = e.Message;
            return;
        }
        _pvCamBusy = true;
        _pvCamRev = pin.CameraRevision;
        _pvCamAt = now;
        var gen = _pvPinGen;
        var prior = _pvLease;
        task.ContinueWith(t => Client.Post(() => CameraDone(gen, prior, t)), TaskContinuationOptions.ExecuteSynchronously);
    }

    private void CameraDone(int gen, CameraLease? prior, Task<CameraResult> t)
    {
        var r = t.IsCompletedSuccessfully ? t.Result : null;
        if (gen != _pvPinGen)
        {
            // unpinned (or pinned again) while the request was out: let go of what it got, or may have shown
            if (r is { Ok: true } or { MayHaveApplied: true } && r.Lease.Value != 0 && _pvLease != r.Lease) EndCamera(r.Lease);
            return;
        }
        _pvCamBusy = false;
        if (r is { Ok: true })
        {
            _pvLease = r.Lease;
            return;
        }
        if (prior is not null && r is not null && CameraRetries(r.ReasonCode))
        {
            // a full request queue, a snapshot being written: the lease stands as it was; the same view is asked again soon
            _pvCamRev = -2;
            _pvCamAt = Environment.TickCount64 + 250;
            return;
        }
        // a refused update leaves the lease showing its last view, a refused first request may have shown: let go of it,
        // so the game's own view comes back now (and the unpin has nothing left to end)
        if (LeaseToEnd(prior, r) is { } stale) EndCamera(stale);
        _pvLease = null;
        _pvCamFailed = true;
        _pvCamWhy = r is not null ? CameraWords(r.ReasonCode) : "Kiln's camera did not answer";
    }

    /// <summary>The lease to end after a camera answer (any thread; pure): none after an applied request or update; after
    /// a refusal or a fault the lease that was updated (a refused update leaves it as it was), else the lease of a first
    /// request that may have shown.</summary>
    internal static CameraLease? LeaseToEnd(CameraLease? prior, CameraResult? r)
    {
        if (r is { Ok: true }) return prior is { } p && p != r.Lease ? p : null;
        if (prior is { } held) return held;
        return r is { MayHaveApplied: true } && r.Lease.Value != 0 ? r.Lease : null;
    }

    /// <summary>A refusal the same update is sent again for: the moment passes by itself.</summary>
    internal static bool CameraRetries(CameraReason why) => why is CameraReason.RateLimit or CameraReason.SnapshotBusy;

    /// <summary>Why a camera request was refused, for the hint (Kiln's own reason texts are for logs).</summary>
    internal static string CameraWords(CameraReason why) => why switch
    {
        CameraReason.Busy or CameraReason.ResourceBusy => "another mod holds the camera",
        CameraReason.NoCameraFrame or CameraReason.SnapshotStale or CameraReason.FrameFault => "the game did not draw it",
        CameraReason.ClientCapability or CameraReason.RequiresKilnClient => "Kiln's camera can't do this here",
        CameraReason.StaleWorld => "the world changed",
        _ => "Kiln's camera refused it",
    };

    /// <summary>Why a lease of the view from above ended, for the hint.</summary>
    internal static string CameraEndWords(CameraEndReason why) => why switch
    {
        CameraEndReason.Superseded => "another mod's camera took over",
        CameraEndReason.Expired => "its time ran out",
        CameraEndReason.CapabilityLost or CameraEndReason.SafetyRejected => "Kiln's camera stopped it",
        CameraEndReason.OwnerRetired => "the mod was unloaded",
        CameraEndReason.WorldStopped or CameraEndReason.PlayerLeft or CameraEndReason.PeerDisconnected => "the world stopped",
        _ => "Kiln's camera let it go",
    };

    // ------------------------------------------------------------------------------------------- placing

    /// <summary>The character's own aim now, against the pin (Kiln's crosshair: the game's own trace, any thread).</summary>
    private static AimState ReadAim(WorldPosition pin)
    {
        try
        {
            if (!Crosshair.Available || !Crosshair.TryGet(out var hit)) return PreviewGeometry.Aim(false, false, null, pin);
            return PreviewGeometry.Aim(true, hit.IsHit, hit.Position, pin);
        }
        catch (KilnUnavailableException) { return PreviewGeometry.Aim(false, false, null, pin); }
    }

    private static string At(WorldPosition p) => $"({p.X:0.00}, {p.Y:0.00}, {p.Z:0.00})";

    /// <summary>How to keep the character's own aim on the ground while pinned. Kiln reads the controller and holds none
    /// of it, so the right stick that pans the view turns the game's camera, and with it that aim, as the mouse does.</summary>
    private string AimAdvice() => _pvPadLast
        ? "The right stick turns that aim as it pans the view: pan only a little, or pin nearer the spot."
        : "The mouse turns that aim: pan with the arrow keys, not the mouse.";

    private static string AimWords(AimState a) => a.Read switch
    {
        AimRead.OnPin => $"on the pin ({a.Off:0.0} m)",
        AimRead.Off => $"{a.Off:0.0} m from the pin",
        AimRead.None => "on nothing",
        _ => "unknown",
    };

    /// <summary>One kiln.log line of a pinned place attempt (every attempt and outcome has one).</summary>
    private void PlaceLog(int no, string text, bool warn = false)
    {
        var line = $"More Flame Altars: pinned place #{no}: {text}";
        if (warn) Log.Warn(line);
        else Log.Info(line);
    }

    private void PlacePinned(long now, string how)
    {
        var pin = _pin!;
        var no = ++_pvPlaceNo;
        var probe = _pvProbe;
        var distance = probe is { Verdict: not ProbeVerdict.Unknown } ? probe.Distance : -1;
        var reach = SessionReach();
        var aim = _pvAim;
        PlaceLog(no, $"{how} at {At(pin.Pin)} ({PreviewGeometry.SinkWords(pin.Sink).ToLowerInvariant()}, " +
                     $"{PreviewGeometry.FacingWords(pin.Facing, pin.Quarter(_pvFace)).ToLowerInvariant()}), " +
                     $"moved {pin.Moved:0.0} m from the pin; probe {probe?.Verdict.ToString() ?? "none"}" +
                     (distance >= 0 ? $", {distance:0.0} m from the character" : "") + $" (reach {MoreFlameAltarsMod.ReachWords(reach)}); " +
                     $"the character's own aim {AimWords(aim)}; " +
                     $"height {(pin.HeightKnown ? "known" : "not known")}");
        void Refuse(string toast, string log, ToastKind kind = ToastKind.Warning, double seconds = 6)
        {
            PlaceLog(no, "refused by More Flame Altars: " + log);
            Hud.Toast(toast, kind, seconds);
        }
        if (!BuildingInput.Available)
        {
            var why = Capabilities.Why(BuildingInput.Capability);
            Refuse("Placing from the pin needs Kiln's building input, which this game does not have " +
                   $"({why}). Unpin and place the altar yourself.", $"no building input ({why})", seconds: 7);
            return;
        }
        if (probe is { Verdict: ProbeVerdict.NoGround or ProbeVerdict.Limit or ProbeVerdict.TooFar } bad)
        {
            var words = PreviewGeometry.Words(bad.Verdict, _pvData?.Msg.Altars ?? -1, _pvData?.Msg.AltarsAllowed ?? -1, bad.Distance, reach);
            var hint = bad.Verdict == ProbeVerdict.TooFar
                ? $" Move it closer, or unpin ({Key(_pvPadLast ? _pvKeys!.PinPad : _pvKeys!.Pin)}), walk nearer and pin again."
                : "";
            Refuse($"Not placed: {words}.{hint}", $"probe verdict {bad.Verdict} ({words})");
            return;
        }
        if (!pin.HeightKnown)
        {
            // a moved altar has the height of its last ground answer: never placed at a guessed height
            Refuse("The ground under the moved altar isn't known yet: place it again in a moment, or put it back where you " +
                   $"pinned it ({Key(_pvPadLast ? _pvKeys!.ResetPad : _pvKeys!.Reset)}).", "the ground under the moved pin is not known yet",
                ToastKind.Info, 4);
            return;
        }
        if (aim.Read == AimRead.None)
        {
            // the game's server takes "an invalid cursor" from the player's own cursor, which has no spot now: it refuses
            Refuse("Not placed: your character's own aim (hidden under the view from above) is on nothing, and the game " +
                   $"judges a placement with it too. Unpin ({Key(_pvPadLast ? _pvKeys!.PinPad : _pvKeys!.Pin)}), aim at the " +
                   $"ground and pin again. {AimAdvice()}", "the character's own aim is on nothing (the game's cursor has no spot)", seconds: 8);
            return;
        }
        // as the game's own cursor places it: its origin under the ground by the height chosen (half a metre by default, the
        // item's pivot), turned in whole quarters along the world grid (0.5.0 to 0.5.6: at the ground, turned freely toward
        // where the player stood, so a diagonal stance gave a 45-degree altar and a diamond-shaped build area)
        var at = pin.PlaceAt;
        var quarter = pin.Quarter(_pvFace);
        BuildingInputResult r;
        try { r = BuildingInput.Place(at, PreviewGeometry.QuarterRotation(quarter)); }
        catch (Exception e) when (e is KilnUnavailableException or ArgumentException or InvalidOperationException)
        {
            PlaceLog(no, $"Kiln's building input threw {e.GetType().Name}: {e.Message}", warn: true);
            Hud.Toast($"Not placed: {e.Message}", ToastKind.Warning, 5);
            return;
        }
        if (!r.Ok || r.Request is null)
        {
            PlaceLog(no, $"Kiln's building input refused it ({r.Refusal}): {r.Reason}", warn: true);
            Hud.Toast($"Not placed: {r.Reason}", ToastKind.Warning, 5);
            return;
        }
        PlaceLog(no, $"{r.Request} submitted at {At(at)}, {pin.Sink:0.##} m under the ground at {pin.Pin.Y:0.00}, facing " +
                     $"{PreviewGeometry.QuarterName(quarter)} ({quarter * 90} deg)");
        // a dispatched one still waiting for the zones (Kiln refuses a new place while one is queued or pressed) ends here
        // with its own line: every attempt has an outcome in kiln.log
        if (_pvPlacing is { } open)
            PlaceLog(open.No, $"{open.Request}: no answer yet ({open.Last}) when place #{no} was sent; not followed further", warn: true);
        _pvPlacing = new PvPlacing { No = no, Request = r.Request, At = at, Since = now, Distance = distance, Reach = reach, Aim = aim };
        Unpin(null);
    }

    /// <summary>After a place: Kiln's request until the game took it, then the game's answer: the new altar's zone in the
    /// server's next zones, or none. Every step it takes is a kiln.log line.</summary>
    private void PlacingStep(long now)
    {
        if (_pvPlacing is not { } p) return;
        var state = p.Request.State;
        if (state != p.Last)
        {
            PlaceLog(p.No, $"{p.Request}: {state} after {now - p.Since} ms");
            p.Last = state;
        }
        if (state == BuildingInputState.Dispatched && p.DispatchedAt < 0) p.DispatchedAt = now;
        // the zones are asked again 0.8 s and 2.5 s after the game took the input (or after the submit, when Kiln can't say)
        var from = p.DispatchedAt >= 0 ? p.DispatchedAt : state == BuildingInputState.Unknown ? p.Since : -1;
        if (from >= 0 && !_pvNoServer)
        {
            if (!p.Asked1 && now - from >= 800) { PreviewAskServer(new PreviewAsk(PreviewAskKind.Zones, ++_pvSeq, p.At)); p.Asked1 = true; }
            if (!p.Asked2 && now - from >= 2500) { PreviewAskServer(new PreviewAsk(PreviewAskKind.Zones, ++_pvSeq, p.At)); p.Asked2 = true; }
        }
        var zone = from >= 0 && _pvData is { } d && d.At > from + 300 &&
                   d.Zones.Any(z => !z.Abandoned && PreviewGeometry.Horizontal(z.AltarAt, p.At) < 2.5);
        var outcome = PreviewGeometry.Outcome(state, now - p.Since, p.DispatchedAt >= 0 ? now - p.DispatchedAt : -1, _pvNoServer, zone);
        if (outcome == PlaceOutcome.Wait) return;
        _pvPlacing = null;
        var took = p.DispatchedAt >= 0 ? $"{p.DispatchedAt - p.Since} ms after the submit" : "never seen taken";
        switch (outcome)
        {
            case PlaceOutcome.Placed:
                PlaceLog(p.No, $"placed: the server lists a new altar zone at {At(p.At)} (the game took the input {took})");
                Hud.Toast("Flame Altar placed.", ToastKind.Success, 3);
                break;
            case PlaceOutcome.NotPlaced:
            {
                var words = PreviewGeometry.NotPlacedWords(p.Distance, p.Aim, p.Reach);
                PlaceLog(p.No, $"not placed: the game took the input {took}, and {PreviewGeometry.ConfirmMs} ms later the server lists no " +
                               $"new altar zone within 2.5 m of {At(p.At)}; {(p.Distance >= 0 ? $"{p.Distance:0.0} m" : "an unknown distance")} from the " +
                               $"character at the last check (reach {MoreFlameAltarsMod.ReachWords(p.Reach)}), " +
                               $"the character's own aim {AimWords(p.Aim)}", warn: true);
                Hud.Toast(words, ToastKind.Warning, 9);
                break;
            }
            case PlaceOutcome.Unconfirmed:
                PlaceLog(p.No, $"sent, not confirmed: the game took the input {took}; this server sends no zones (no More Flame Altars 0.5.0 or later)");
                Hud.Toast("Placed through the game's own building input; this server can't confirm it (it has no More Flame Altars 0.5.0).",
                    ToastKind.Info, 5);
                break;
            case PlaceOutcome.TimedOut:
                PlaceLog(p.No, "not placed: Kiln's building input timed out before the game took it (5 s)", warn: true);
                Hud.Toast("Not placed: the game did not take Kiln's building input within 5 s (it waits while your own building " +
                          "button is held).", ToastKind.Warning, 6);
                break;
            case PlaceOutcome.Cancelled:
                PlaceLog(p.No, "not placed: Kiln's building input was cancelled (the world changed, or the mod unloaded)", warn: true);
                Hud.Toast("Not placed: Kiln's building input was cancelled (the world changed).", ToastKind.Warning, 5);
                break;
            default:
                PlaceLog(p.No, $"not placed: Kiln lost track of the request (state {state} {now - p.Since} ms after the submit; another " +
                               "mod's building input may have replaced it), and no altar zone came", warn: true);
                Hud.Toast("Not placed: Kiln's building input lost track of the request (another mod's building input may have " +
                          "replaced it). Pin and place again.", ToastKind.Warning, 6);
                break;
        }
    }

    // ------------------------------------------------------------------------------------------- what the frame shows

    private void PublishFrame(long now, WorldPosition? candidate)
    {
        var d = _pvData;
        var cfg = Cfg().Value;
        var pin = _pin;
        var keys = _pvKeys!;
        var altar = pin?.Pin ?? candidate;
        string? notice = !Crosshair.Available && pin is null ? $"The preview follows Kiln's crosshair, which is off here ({Capabilities.Why("client.crosshair")})."
            : _pvNoServer ? "This server has no More Flame Altars 0.5.0: the preview shows only the new altar's area."
            : pin is not null && _pvCamFailed ? $"The view from above is off here ({_pvCamWhy}); the pin works in the normal view."
            : pin is not null && _pvAim.Read == AimRead.None
                ? $"Your character's own aim (hidden under this view) left the ground, and the game places only while it rests " +
                  $"on the ground: unpin ({Key(_pvPadLast ? keys.PinPad : keys.Pin)}), aim and pin again. {AimAdvice()}"
            : pin is null && d is not null && !Client.IsHosting ? ReachMismatch(ReachNow(), _pvReach)
            : null;
        if (altar is not { } a)
        {
            _pvFrame = new PvFrame(false, false, default, [], 0, Neutral, "Aim at the ground where the Flame Altar should stand", "", "",
                Neutral, KeysLine(keys, false), notice, [], cfg.PreviewOutlines, default, _pvChanged);
            return;
        }
        var sizes = d?.Msg.Sizes ?? FallbackSizes();
        var offset = d?.Msg.Offset ?? Vector3.Zero;
        // the zone is centred off the altar's origin, which goes under the ground: by the pin's height, or as the game's own
        // cursor puts it (half a metre) for the altar in hand
        var origin = pin?.PlaceAt ?? PreviewGeometry.Sunk(a, PreviewGeometry.HandSink);
        var centre = new WorldPosition(origin.X + offset.X, origin.Y + offset.Y, origin.Z + offset.Z);
        var zones = d?.Zones ?? [];
        var verdict = PreviewGeometry.Predict(centre, sizes, zones, d?.Msg.MergedWorld ?? false);
        string Name(int key) => PreviewGeometry.BaseName(key, d?.Names ?? [], zones, a);
        var headline = d is not null ? PreviewGeometry.Headline(verdict, Name)
            : _pvNoServer ? "Build area only: the server does not say where its bases are"
            : "Checking the bases nearby...";
        var upgrade = d is null ? "" : PreviewGeometry.Upgrade(verdict, Name);
        if (headline != _pvLastHeadline) { _pvLastHeadline = headline; _pvChanged = now; }
        var tone = d is null ? Neutral : verdict.Kind switch
        {
            MergeKind.Merge or MergeKind.Joins or MergeKind.MergedWorld => MergeTone,
            MergeKind.Edge => EdgeTone,
            _ => SeparateTone,
        };
        var levels = Enumerable.Range(1, PreviewGeometry.Levels).Select(l => ZoneBox.Around(centre, sizes[l - 1])).ToArray();
        var merging = verdict.Kind == MergeKind.MergedWorld ? zones.Select(z => z.Base).ToHashSet() : verdict.Bases.ToHashSet();
        var near = zones.Where(z => PreviewGeometry.Horizontal(z.Box.Centre, a) < 400)
            .OrderBy(z => PreviewGeometry.Horizontal(z.Box.Centre, a)).Take(16)
            .Select(z => new PvNear(z.Box, z.AltarAt, NearLabel(z, d!, a), !z.Abandoned && merging.Contains(z.Base), z.Abandoned)).ToArray();
        var probeText = "";
        var probeTone = Neutral;
        if (pin is not null)
        {
            var allowed = d?.Msg.AltarsAllowed ?? -1;
            var count = d?.Msg.Altars ?? -1;
            var v = _pvProbe?.Verdict ?? ProbeVerdict.Unknown;
            if (v == ProbeVerdict.Unknown && d is not null && count >= 0 && allowed > 0 && count >= allowed) v = ProbeVerdict.Limit;
            var distance = _pvProbe is { Verdict: not ProbeVerdict.Unknown } p ? p.Distance : -1;
            var reach = SessionReach();
            probeText = v == ProbeVerdict.Valid
                ? $"Looks placeable here (the game checks it when you place)" +
                  PreviewGeometry.ReachHint(distance, reach) +
                  (pin.Moved > 0.05 ? $" · moved {pin.Moved:0.0} m" : "")
                : PreviewGeometry.Words(v, count, allowed, distance, reach);
            probeTone = v switch { ProbeVerdict.Valid => SeparateTone, ProbeVerdict.Unknown => Neutral, _ => BadTone };
            if (v is ProbeVerdict.NoGround or ProbeVerdict.Limit or ProbeVerdict.TooFar) tone = BadTone;
        }
        var quarter = pin?.Quarter(_pvFace) ?? -1;
        _pvFrame = new PvFrame(pin is not null, pin is not null && _pvLease is not null && !_pvCamFailed, a, levels, pin?.ZoomLevel ?? 0,
            tone, headline, upgrade, probeText, probeTone, KeysLine(keys, pin is not null), notice, near, cfg.PreviewOutlines,
            pin?.Origin ?? a, _pvChanged,
            Sink: pin?.Sink ?? double.NaN, Quarter: quarter,
            AimWords: pin is null ? null : [PreviewGeometry.SinkWords(pin.Sink), PreviewGeometry.FacingWords(pin.Facing, quarter)],
            AimKeys: pin is null ? null : AimKeys(keys), Adjust: pin is not null && _pvAdjust);
    }

    /// <summary>The height and facing card's keys (0.5.7), one line each; a key without a binding is left out.</summary>
    private string[] AimKeys(PvKeys k)
    {
        static string Join(params (string Key, string What)[] parts) =>
            string.Join(" · ", parts.Where(p => p.Key.Length > 0).Select(p => $"{p.Key} {p.What}"));
        if (!_pvPadLast)
            return [Join((Key(k.Raise), "higher"), (Key(k.Lower), "deeper")), Join((Key(k.TurnLeft), "turn left"), (Key(k.TurnRight), "turn right"))];
        var adjust = Key(k.AdjustPad);
        if (adjust.Length == 0) return ["Bind a controller key to \"set height and facing\"", "(Kiln menu > Keys)"];
        return _pvAdjust
            ? ["D-pad up/down: height · left/right: turn", $"{adjust}: back to moving the altar"]
            : [$"{adjust}: height and facing", "with the d-pad"];
    }

    private static string NearLabel(PreviewZone z, PvData d, WorldPosition from)
    {
        var name = d.Names.TryGetValue(z.Base, out var n) ? n : "Flame Altar";
        var side = Math.Max(z.Box.HX, z.Box.HZ) * 2;
        var level = z.Level > 0 ? $" · level {z.Level}" : "";
        var state = z.Abandoned ? " · abandoned" : "";
        return $"{name} · {side:0} m{level}{state} · {PreviewGeometry.Horizontal(z.AltarAt, from):0} m away";
    }

    private string KeysLine(PvKeys k, bool pinned)
    {
        if (!pinned)
            return _pvPadLast
                ? $"{Key(k.PinPad)} pin and look from above"
                : $"{Key(k.Pin)} pin and look from above · {Key(k.Outlines)} outlines · {Key(k.Toggle)} preview off";
        return _pvPadLast
            ? $"{(_pvAdjust ? "D-pad height and facing" : "D-pad move")} · right stick pan · {Key(k.CloserPad)}/{Key(k.FartherPad)} level · {Key(k.PlacePad)} place · {Key(k.ResetPad)} reset · {Key(k.OutlinesPad)} outlines · {Key(k.CancelPad)} cancel"
            : $"{Key(k.Up)}{Key(k.Left)}{Key(k.Down)}{Key(k.Right)} move · arrows pan · wheel zoom · {Key(k.Closer)}/{Key(k.Farther)} level · " +
              $"{Key(k.Place)} or click place · {Key(k.Reset)} reset · Esc or {Key(k.Pin)} cancel";
    }

    /// <summary>A binding's key as the player reads it: "F5", "RS", "LB"; empty when it has none.</summary>
    private static string Key(KeyBinding b)
    {
        var s = b.Key.ToString();
        if (s is "None" or "") return "";
        return s.StartsWith("Pad:", StringComparison.Ordinal) ? s[4..] : s;
    }

    /// <summary>Switches one of the preview's settings, saved. Kiln writes a mod's config only on the mods' tick thread:
    /// in a game that hosts its world (single player too) that is the server world's thread, not this client tick's, so
    /// 0.5.0 and 0.5.1 threw here (TrySet: "This must run on the tick thread") and the key did nothing. The change is made
    /// there now, flipped from the value it has then; the toast and a kiln.log line say what happened.</summary>
    private void SetPreviewSetting(string path, Func<Settings, bool> current, Func<bool, string> say)
    {
        Context.Scheduler.Post(() =>
        {
            var value = !current(Cfg().Value);
            bool ok;
            string error;
            _saving = true;
            try { ok = Cfg().TrySet(path, value, out error); }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or IOException)
            {
                ok = false;
                error = e.Message;
            }
            finally { _saving = false; }
            var text = ok ? say(value) : $"Not saved: {error}";
            if (ok) Log.Info($"More Flame Altars: {text}, saved ({path} = {(value ? "true" : "false")})");
            else Log.Warn($"More Flame Altars: {path} was not switched: {error}");
            try { Client.Post(() => Hud.Toast(text, ok ? ToastKind.Info : ToastKind.Warning, 2.5)); }
            catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException) { }  // no game client here
        });
    }

    /// <summary>The keys that work at this client tick besides the switches: the pin keys while the preview shows (or the
    /// crosshair is on a placed altar), and the pinned altar's keys while one is pinned (or a placed altar's area is open).</summary>
    private List<KeyChord> LiveChords(PvKeys k)
    {
        var live = new List<KeyChord>();
        if (_pvPinLive) live.Add(k.Pin.Key);
        if (_pvPinLive) live.Add(k.PinPad.Key);
        if (_pin is not null || _pvPlaced is not null) live.AddRange(k.Pinned.Where(b => b.Enabled && b != k.OutlinesPad).Select(b => b.Key));
        return live;
    }

    /// <summary>A switch pressed on a key another working key has: the other key wins (a toast and a kiln.log line once per
    /// key). True when the switch rests.</summary>
    private bool SwitchShadowed(KeyBinding sw, string what, List<KeyChord> live)
    {
        if (!PreviewGeometry.Shadowed(sw.Key, live)) return false;
        var other = _pvKeys!.Pinned.Append(_pvKeys.Pin).Append(_pvKeys.PinPad)
            .FirstOrDefault(b => (b == _pvKeys.Pin || b == _pvKeys.PinPad ? _pvPinLive : b.Enabled) && b.Key == sw.Key);
        if (_pvShadowSaid.Add($"{sw.Id}={sw.Key}"))
        {
            var text = $"\"{what}\" is on {Key(sw)}, which is also \"{other?.Description ?? "another key"}\" here: that one wins. " +
                       "Give one of them another key (Kiln menu > Keys > More Flame Altars).";
            Log.Warn($"More Flame Altars: {text}");
            Hud.Toast(text, ToastKind.Warning, 6);
        }
        return true;
    }

    /// <summary>The preview's own settings (each player's own; a server ignores them): the switches, the pin's height and
    /// facing (0.5.7), and the way up of the view from above (0.5.10).</summary>
    internal static readonly string[] PreviewSettings = ["placementPreview", "previewOutlines", "placeDepth", "placeFacing", "topView"];

    /// <summary>A config change that touched only the preview's switches (and at least one): nothing to apply.</summary>
    internal static bool OnlyPreviewSettings(IEnumerable<string> paths)
    {
        var list = paths.ToList();
        return list.Count > 0 && list.All(p => PreviewSettings.Contains(p, StringComparer.OrdinalIgnoreCase));
    }

    // ------------------------------------------------------------------------------------------- drawing (render thread)

    private static readonly Color SeparateTone = new(72, 214, 255), MergeTone = new(255, 178, 64), EdgeTone = new(255, 226, 120),
        BadTone = new(255, 86, 86), Neutral = new(225, 232, 240), NearTone = new(160, 196, 255), AbandonedTone = new(150, 150, 150);

    private void OnPreviewFrame(RenderFrameEvent e)
    {
        var f = _pvFrame;
        if (f is null || e.MenuOpen || HintScale(e) <= 0) return;
        if (f.Hint && !InspectKeysLive(e.Screen.Kind, _window is { Open: true }, true)) return; // the render screen can advance before the next client tick
        if (e.Screen.Kind is not (ScreenKind.InGame or ScreenKind.Chat or ScreenKind.None or ScreenKind.Other)) return;
        var t = Environment.TickCount64 / 1000.0;
        if (f.Levels.Length > 0)
        {
            if (f.TopDown && TryVisual(out var snap)) DrawTopDown(e, f, snap, t);
            else if (e.World.Ready) DrawInWorld(e, f, t);
        }
        var panelTop = DrawPanel(e, f);
        if (f.Pinned && !f.Placed && f.AimWords is { Length: 2 } words && f.AimKeys is { } aimKeys)
            DrawAimCard(e, f, words, aimKeys, panelTop);
    }

    /// <summary>A quarter's way on this screen, one pixel long: north, east, south or west as the view shows them (the view
    /// from above has the player's way up since 0.5.10; unmeasured, north up).</summary>
    private Vector2 QuarterOnScreen(int quarter)
    {
        var axes = _pvAxes;
        var east = axes is { } a && a.East.LengthSquared() > 1e-6f ? Vector2.Normalize(a.East) : new Vector2(1, 0);
        var north = axes is { } b && b.North.LengthSquared() > 1e-6f ? Vector2.Normalize(b.North) : new Vector2(0, -1);
        return (((quarter % 4) + 4) % 4) switch { 1 => east, 2 => -north, 3 => -east, _ => north };
    }

    /// <summary>A quarter's way in the world, one metre long (x east, z north).</summary>
    private static (double X, double Z) QuarterInWorld(int quarter) =>
        (((quarter % 4) + 4) % 4) switch { 1 => (1, 0), 2 => (0, -1), 3 => (-1, 0), _ => (0, 1) };

    private static string SinkPresetLabel(double mark) =>
        mark == 0 ? "ground" : mark == PreviewGeometry.HandSink ? "as by hand" : $"{mark:0.#} m down";

    /// <summary>Shown on the height and facing card while pinned: Q/E turns our arrow, not the game's own see-through
    /// placement ghost, and the altar is placed as the arrow points.</summary>
    internal const string FacingArrowHint = "Places facing the arrow (game's ghost won't turn)";

    /// <summary>The pinned altar's height and facing (0.5.7), at the right of the screen: a side view of the altar and the
    /// ground with the height's marks (on the ground, as by hand, 1 m down), and a compass of the four ways it can face,
    /// turned as the view is, the chosen one lit. The keys under it.</summary>
    private void DrawAimCard(RenderFrameEvent e, PvFrame f, string[] words, string[] aimKeys, float panelTop)
    {
        var d = e.Draw;
        var baseScale = HintScale(e);
        if (baseScale <= 0 || !float.IsFinite(panelTop) || panelTop <= 0) return;
        const double above = 3.8, below = 2.4;  // metres of the side view over and under the ground
        const float pixelsPerMetre = 34, radius = 30, labelStep = 22, valueStep = 27, keyStep = 23, hintStep = 21;
        const float gauge = (float)(above + below) * pixelsPerMetre;
        var rawKeys = aimKeys.Where(k => !string.IsNullOrWhiteSpace(k)).ToArray();

        static float Units(int hRows, int fRows, int kRows, int nRows) =>
            10 + 2 * labelStep + (hRows + fRows) * valueStep + gauge + 12 + 2 * radius + 48 + kRows * keyStep + nRows * hintStep + 8;

        // Leave a gap above the bottom panel even after a long merge message or key list wraps.
        var s = Math.Min(baseScale, panelTop / (Units(1, 1, rawKeys.Length, 2) + 24));
        if (s <= 0) return;

        List<string> heightLines = [], facingLines = [], keyLines = [], hintLines = [];
        float textW = 0;
        void Layout(float scale)
        {
            heightLines.Clear();
            facingLines.Clear();
            keyLines.Clear();
            hintLines.Clear();
            var pad = 14 * scale;
            // Stay clear of the screen centre (the pinned altar) and the right edge.
            var maxText = e.Width / 2 - 48 * scale - 2 * pad;
            textW = Math.Max(d.MeasureText("Height", 17 * scale).Width, d.MeasureText("Facing", 17 * scale).Width);
            textW = Math.Max(textW, WrapText(d, words[0], 20 * scale, maxText, 2, heightLines.Add));
            textW = Math.Max(textW, WrapText(d, words[1], 20 * scale, maxText, 2, facingLines.Add));
            foreach (var k in rawKeys)
                textW = Math.Max(textW, WrapText(d, k, 17 * scale, maxText, 2, keyLines.Add));
            var noteMax = Math.Min(maxText, Math.Max(264 * scale - 2 * pad, textW));
            textW = Math.Max(textW, WrapText(d, FacingArrowHint, 16 * scale, noteMax, 3, hintLines.Add));
        }

        Layout(s);
        var units = Units(Math.Max(1, heightLines.Count), Math.Max(1, facingLines.Count), keyLines.Count, hintLines.Count);
        var fitted = Math.Min(baseScale, panelTop / (units + 24));
        if (fitted < s - 1e-4f)
        {
            s = fitted;
            if (s <= 0) return;
            Layout(s);
            units = Units(Math.Max(1, heightLines.Count), Math.Max(1, facingLines.Count), keyLines.Count, hintLines.Count);
        }

        float ppm = pixelsPerMetre * s, gaugeH = gauge * s, compassR = radius * s, pad = 14 * s;
        var half = (float)(1.25 * ppm);
        var presetMax = PreviewGeometry.SinkPresets.Max(mark => d.MeasureText(SinkPresetLabel(mark), 15 * s).Width);
        // Reserve room for the preset labels, a clear gap, the altar plinth and the right-side foot arrow.
        var gaugeMin = 11 * s + presetMax + 14 * s + 2 * half + 18 * s;
        var width = Math.Max(264 * s, Math.Max(gaugeMin, textW) + 2 * pad);
        var height = units * s;
        var x1 = e.Width - 24 * s;
        var x0 = x1 - width;
        var y0 = Math.Max(12 * s, Math.Min((e.Height - height) / 2, panelTop - height - 12 * s));
        var lit = f.Adjust ? EdgeTone : SeparateTone;
        d.FillRect(x0, y0, x1, y0 + height, new Color(10, 14, 20, 190), 10 * s);
        d.Rect(x0, y0, x1, y0 + height, f.Adjust ? EdgeTone : Alpha(Neutral, 0.22), (f.Adjust ? 2f : 1f) * s, 10 * s);
        var y = y0 + 10 * s;
        d.Text(x0 + pad, y, "Height", Alpha(Neutral, 0.7), 17 * s, TextAlign.Left, TextStyle.Shadow);
        y += labelStep * s;
        foreach (var line in heightLines)
        {
            d.Text(x0 + pad, y, line, lit, 20 * s, TextAlign.Left, TextStyle.Shadow);
            y += valueStep * s;
        }
        if (heightLines.Count == 0) y += valueStep * s;

        // the side view: the altar sunk by the height chosen, the earth over its buried part
        float gx0 = x0 + pad, gx1 = x1 - pad, gy1 = y + gaugeH, ground = y + (float)(above * ppm);
        var sink = Math.Clamp(PreviewGeometry.SinkOrHand(f.Sink), -(above - 2.7), below - 0.15);  // drawn within the view
        var foot = ground + (float)(sink * ppm);
        float minCx = gx0 + 11 * s + presetMax + 14 * s + half + 4 * s, maxCx = gx1 - half - 14 * s;
        var cx = minCx >= maxCx ? (minCx + maxCx) / 2 : Math.Clamp(gx0 + (gx1 - gx0) * 0.66f, minCx, maxCx);
        DrawAltarSide(d, cx, foot, ppm);
        d.FillRect(gx0, ground, gx1, gy1, new Color(84, 64, 44, 175), 3 * s);
        d.Line(gx0, ground, gx1, ground, new Color(176, 146, 104), 2 * s);
        foreach (var mark in PreviewGeometry.SinkPresets)
        {
            var my = ground + (float)(mark * ppm);
            var on = Math.Abs(PreviewGeometry.SinkOrHand(f.Sink) - mark) < 0.005;
            var col = on ? lit : Alpha(Neutral, 0.6);
            d.Line(gx0, my, gx0 + 8 * s, my, col, 1.4f * s);
            d.Text(gx0 + 11 * s, my, SinkPresetLabel(mark), col, 15 * s, TextAlign.Left, TextStyle.Outline, middle: true);
        }
        // the altar's foot, where the height is measured
        d.Line(cx - half - 4 * s, foot, cx + half + 4 * s, foot, lit, 1.6f * s);
        d.Arrow(new Vector2(cx + half + 5 * s, foot), MathF.PI, 9 * s, lit);
        y = gy1 + 12 * s;

        // the compass, turned as the view is
        d.Text(x0 + pad, y, "Facing", Alpha(Neutral, 0.7), 17 * s, TextAlign.Left, TextStyle.Shadow);
        y += labelStep * s;
        foreach (var line in facingLines)
        {
            d.Text(x0 + pad, y, line, lit, 20 * s, TextAlign.Left, TextStyle.Shadow);
            y += valueStep * s;
        }
        if (facingLines.Count == 0) y += valueStep * s;
        var c = new Vector2((x0 + x1) / 2, y + compassR + 22 * s);
        d.Circle(c.X, c.Y, compassR, Alpha(Neutral, 0.28), 1.2f * s, 48);
        for (var q = 0; q < 4; q++)
        {
            var dir = QuarterOnScreen(q);
            var chosen = q == f.Quarter;
            var col = chosen ? lit : Alpha(Neutral, 0.35);
            var tip = c + dir * compassR;
            d.Line(c + dir * (chosen ? 0 : 9 * s), tip - dir * 6 * s, col, (chosen ? 3f : 1.4f) * s);
            d.Arrow(tip, MathF.Atan2(dir.Y, dir.X), (chosen ? 12 : 8) * s, col);
            var letter = c + dir * (compassR + 13 * s);
            d.Text(letter.X, letter.Y, "NESW"[q].ToString(), chosen ? lit : Alpha(Neutral, 0.65), 16 * s, TextAlign.Center,
                TextStyle.Outline, middle: true);
        }
        d.FillCircle(c.X, c.Y, 3 * s, lit);
        y = c.Y + compassR + 26 * s;
        foreach (var line in keyLines)
        {
            d.Text((x0 + x1) / 2, y, line, Alpha(Neutral, 0.9), 17 * s, TextAlign.Center, TextStyle.Shadow);
            y += keyStep * s;
        }
        foreach (var line in hintLines)
        {
            d.Text((x0 + x1) / 2, y, line, Alpha(Neutral, 0.78), 16 * s, TextAlign.Center, TextStyle.Shadow);
            y += hintStep * s;
        }
    }

    /// <summary>A Flame Altar from the side, its foot at (<paramref name="cx"/>, <paramref name="foot"/>),
    /// <paramref name="ppm"/> pixels a metre: a plinth, a column, a bowl, the flame.</summary>
    private static void DrawAltarSide(RenderDraw d, float cx, float foot, float ppm)
    {
        var stone = new Color(150, 158, 172);
        var dark = new Color(112, 120, 134);
        float M(double m) => (float)(m * ppm);
        d.FillRect(cx - M(1.25), foot - M(0.45), cx + M(1.25), foot, dark, M(0.06));        // the plinth
        d.FillRect(cx - M(0.5), foot - M(1.55), cx + M(0.5), foot - M(0.45), stone, 0);     // the column
        Span<Vector2> bowl =
        [
            new(cx - M(1.05), foot - M(1.95)), new(cx + M(1.05), foot - M(1.95)),
            new(cx + M(0.6), foot - M(1.55)), new(cx - M(0.6), foot - M(1.55)),
        ];
        d.FillPolygon(bowl, stone);                                                          // the bowl
        d.FillCircle(cx, foot - M(2.15), M(0.28), MergeTone);                                // the flame
        d.FillTriangle(new Vector2(cx, foot - M(2.7)), new Vector2(cx + M(0.27), foot - M(2.1)), new Vector2(cx - M(0.27), foot - M(2.1)),
            MergeTone);
        d.FillCircle(cx, foot - M(2.12), M(0.13), EdgeTone);
    }

    private static Color Alpha(Color c, double k) => new(c.R, c.G, c.B, (byte)Math.Clamp(c.A * k, 0, 255));

    /// <summary>The pinned view from above, projected with the camera the frame was drawn with.</summary>
    private void DrawTopDown(RenderFrameEvent e, PvFrame f, CameraVisualSnapshot snap, double t)
    {
        var size = new Vector2(e.Width, e.Height);
        bool P(WorldPosition p, out Vector2 px)
        {
            var pr = snap.Project(p, Vector2.Zero, size);
            px = pr.Pixel ?? default;
            return pr.WithinDepth && pr.Pixel is not null;
        }
        var s = e.Scale;
        var hs = HintScale(e);
        var y = f.Altar.Y;
        // which way east and north go on this screen, for the move and pan keys
        if (P(f.Origin, out var o) && P(new WorldPosition(f.Origin.X + 1, f.Origin.Y, f.Origin.Z), out var ox) &&
            P(new WorldPosition(f.Origin.X, f.Origin.Y, f.Origin.Z + 1), out var oz))
            _pvAxes = new PvAxes(ox - o, oz - o);

        // the corner at the top right of the screen, whichever way the view is turned: the level's label goes inside it
        // (turned 45 degrees, the top and the right corner tie: the top one, every frame, so the label never jumps)
        bool TopRight(WorldPosition[] c, out Vector2 px)
        {
            Span<Vector2> seen = stackalloc Vector2[4];
            var count = 0;
            foreach (var corner in c)
                if (count < seen.Length && P(corner, out var q)) seen[count++] = q;
            return PreviewGeometry.TopRightCorner(seen[..count], out px);
        }

        void Rect(WorldPosition[] c, Color col, float th, bool dashed)
        {
            Span<(float A, float B)> dash = stackalloc (float, float)[33];
            for (var i = 0; i < 4; i++)
            {
                if (!P(c[i], out var a) || !P(c[(i + 1) % 4], out var b)) continue;
                if (!dashed) { e.Draw.Line(a, b, col, th); continue; }
                var n = PreviewGeometry.Dashes(c[i].DistanceTo(c[(i + 1) % 4]), 2.5, 32, t * 0.6, dash);
                for (var k = 0; k < n; k++) e.Draw.Line(Vector2.Lerp(a, b, dash[k].A), Vector2.Lerp(a, b, dash[k].B), col, th);
            }
        }

        if (f.Outlines)
            foreach (var n in f.Near)
            {
                var col = n.Abandoned ? AbandonedTone : n.Merges ? MergeTone : NearTone;
                Rect(PreviewGeometry.Footprint(n.Box, y), Alpha(col, 0.9), 1.6f * s, dashed: true);
                if (P(n.AltarAt, out var la))
                {
                    e.Draw.FillCircle(la.X, la.Y, 3.5f * s, col);
                    e.Draw.Text(la.X, la.Y + 6 * s, n.Label, col, 18 * hs, TextAlign.Center, TextStyle.Outline);
                }
            }
        // the altar's area at each level: the first one (a placed altar's: its level now) bold, the upgrades lighter, the
        // zoomed one labelled
        for (var l = f.Levels.Length; l >= f.FromLevel; l--)
        {
            var box = f.Levels[l - 1];
            var first = l == f.FromLevel;
            var col = first ? f.Tone : Alpha(f.Tone, l == f.ZoomLevel ? 0.85 : 0.45);
            var corners = PreviewGeometry.Footprint(box, y);
            Rect(corners, col, (first ? 3f : l == f.ZoomLevel ? 2f : 1.2f) * s, dashed: false);
            var side = $"{Math.Max(box.HX, box.HZ) * 2:0} m";
            if ((first || l == f.ZoomLevel || f.ZoomLevel == 0) && TopRight(corners, out var ne))
                e.Draw.Text(ne.X - 4 * s, ne.Y + 4 * s, f.Levels.Length == 1 && f.Placed ? side : $"Level {l} · {side}", col, 17 * hs,
                    TextAlign.Right, TextStyle.Outline);
        }
        // how far the altar may move, where it was pinned (a placed altar moves not), and the altar itself
        if (!f.Placed && P(f.Origin, out var oc) && P(new WorldPosition(f.Origin.X + PreviewGeometry.MoveRadius, f.Origin.Y, f.Origin.Z), out var oe))
        {
            var r = Vector2.Distance(oc, oe);
            e.Draw.Circle(oc.X, oc.Y, r, Alpha(Neutral, 0.35), 1.2f * s, 64);
            e.Draw.Line(oc.X - 5 * s, oc.Y, oc.X + 5 * s, oc.Y, Alpha(Neutral, 0.6), 1.2f * s);
            e.Draw.Line(oc.X, oc.Y - 5 * s, oc.X, oc.Y + 5 * s, Alpha(Neutral, 0.6), 1.2f * s);
        }
        if (P(f.Altar, out var pa))
        {
            var pulse = f.Placed ? 1f : (float)(1 + 0.18 * Math.Sin(t * 5));
            e.Draw.FillCircle(pa.X, pa.Y, 6 * s * pulse, Alpha(f.Tone, 0.9));
            e.Draw.Circle(pa.X, pa.Y, 11 * s * pulse, f.Tone, 2 * s, 32);
            // the way it faces (0.5.7): 4 m on the map, at least a short arrow out of the ring
            var (fx, fz) = QuarterInWorld(f.Quarter);
            if (f.Quarter >= 0 && P(new WorldPosition(f.Altar.X + 4 * fx, y, f.Altar.Z + 4 * fz), out var pf) && Vector2.Distance(pa, pf) > 0.5f)
            {
                var dir = Vector2.Normalize(pf - pa);
                var tip = pa + dir * Math.Clamp(Vector2.Distance(pa, pf), 30 * s, 90 * s);
                e.Draw.Line(pa + dir * 13 * s, tip - dir * 8 * s, f.Tone, 2.4f * s);
                e.Draw.Arrow(tip, MathF.Atan2(dir.Y, dir.X), 12 * s, f.Tone);
            }
        }
    }

    /// <summary>The normal view (and a pin whose view from above is off): the new altar's first-level area as a box, the
    /// upgrades' outlines on the ground when pinned, the nearby altars' areas dashed.</summary>
    private void DrawInWorld(RenderFrameEvent e, PvFrame f, double t)
    {
        var w = e.World;
        var s = e.Scale;
        var hs = HintScale(e);
        var first = f.Levels[f.FromLevel - 1];
        var y = f.Altar.Y;
        // which way east and north go on this screen, for the move and pan keys of a pin without the view from above
        if (f.Pinned && w.ToScreen(f.Altar, out var o) && w.ToScreen(new WorldPosition(f.Altar.X + 1, y, f.Altar.Z), out var ox) &&
            w.ToScreen(new WorldPosition(f.Altar.X, y, f.Altar.Z + 1), out var oz))
            _pvAxes = new PvAxes(ox - o, oz - o);
        Span<(float A, float B)> dash = stackalloc (float, float)[25];
        w.Box(new WorldPosition(first.MinX, first.MinY, first.MinZ), new WorldPosition(first.MaxX, first.MaxY, first.MaxZ), f.Tone, 2.4f * s);
        if (f.Pinned)
            for (var l = f.FromLevel + 1; l <= f.Levels.Length; l++)
            {
                var c = PreviewGeometry.Footprint(f.Levels[l - 1], y);
                for (var i = 0; i < 4; i++) w.Line(c[i], c[(i + 1) % 4], Alpha(f.Tone, 0.45), 1.2f * s);
            }
        if (f.Outlines)
            foreach (var n in f.Near)
            {
                var col = n.Abandoned ? AbandonedTone : n.Merges ? MergeTone : NearTone;
                var c = PreviewGeometry.Footprint(n.Box, y);
                for (var i = 0; i < 4; i++)
                {
                    var (a, b) = (c[i], c[(i + 1) % 4]);
                    var count = PreviewGeometry.Dashes(a.DistanceTo(b), 2.5, 24, t * 0.6, dash);
                    for (var k = 0; k < count; k++) w.Line(Lerp(a, b, dash[k].A), Lerp(a, b, dash[k].B), Alpha(col, 0.85), 1.6f * s);
                    w.Line(new WorldPosition(a.X, n.Box.MinY, a.Z), new WorldPosition(a.X, n.Box.MaxY, a.Z), Alpha(col, 0.35), 1f * s);
                }
                w.Label(new WorldPosition(n.AltarAt.X, n.AltarAt.Y + 3, n.AltarAt.Z), n.Label, col, 18 * hs);
            }
        if (f.Pinned && !f.Placed)
        {
            w.Circle(f.Origin, PreviewGeometry.MoveRadius, Alpha(Neutral, 0.35), 1.2f * s);
            w.Marker(f.Altar, f.Tone, 12 * s * (float)(1 + 0.15 * Math.Sin(t * 5)), MarkerShape.Diamond);
            if (f.Quarter >= 0)
            {
                var (fx, fz) = QuarterInWorld(f.Quarter);
                w.Line(f.Altar, new WorldPosition(f.Altar.X + 3 * fx, y, f.Altar.Z + 3 * fz), f.Tone, 2.4f * s);
            }
        }
        else w.Marker(f.Altar, f.Tone, 9 * s, MarkerShape.Diamond);
    }

    private static WorldPosition Lerp(WorldPosition a, WorldPosition b, float k) =>
        new(a.X + (b.X - a.X) * k, a.Y + (b.Y - a.Y) * k, a.Z + (b.Z - a.Z) * k);

    private const int MaxMeasureChars = 512;

    // DPI can be high on a small display. Keep at least a 1280 x 720 canvas for the two cards.
    private static float HintScale(RenderFrameEvent e)
    {
        if (!float.IsFinite(e.Scale) || !float.IsFinite(e.Width) || !float.IsFinite(e.Height) ||
            e.Scale <= 0 || e.Width <= 0 || e.Height <= 0) return 0;
        return Math.Min(e.Scale, Math.Min(e.Width / 1280f, e.Height / 720f));
    }

    /// <summary>Splits <paramref name="text"/> into rows within <paramref name="maxWidth"/> pixels at <paramref name="size"/>,
    /// measuring at most <see cref="MaxMeasureChars"/> UTF-16 units per call and breaking only on complete text elements.</summary>
    private static float WrapText(RenderDraw d, string? text, float size, float maxWidth, int maxRows, Action<string> emit)
    {
        if (string.IsNullOrWhiteSpace(text) || !float.IsFinite(size) || size <= 0 || !float.IsFinite(maxWidth) || maxWidth <= 0 || maxRows <= 0)
            return 0;
        var remaining = text.ReplaceLineEndings(" ").Trim();
        if (remaining.Length == 0) return 0;
        var widest = 0f;
        List<int>? ends = null;
        for (var row = 1; remaining.Length > 0; row++)
        {
            // Up to 128 names can arrive at once. Only measure a line's worth on the render thread.
            if (remaining.Length <= MaxMeasureChars)
            {
                var fullW = d.MeasureText(remaining, size).Width;
                if (fullW <= maxWidth)
                {
                    emit(remaining);
                    return Math.Max(widest, fullW);
                }
            }

            // Prefer word breaks, but even one 128-byte name can be wider than the screen.
            var suffix = row == maxRows ? "…" : "";
            var limit = Math.Min(remaining.Length, MaxMeasureChars - suffix.Length);
            ends ??= new List<int>(64);
            ends.Clear();
            var pos = 0;
            while (pos < limit)
            {
                var step = System.Globalization.StringInfo.GetNextTextElementLength(remaining.AsSpan(pos));
                if (step <= 0 || pos + step > limit) break;
                pos += step;
                ends.Add(pos);
            }
            if (ends.Count == 0) return widest;

            int low = -1, high = ends.Count;
            while (low + 1 < high)
            {
                var mid = (low + high) / 2;
                if (d.MeasureText(remaining[..ends[mid]] + suffix, size).Width <= maxWidth) low = mid;
                else high = mid;
            }
            if (low < 0) return widest;

            var fit = ends[low];
            var split = fit < remaining.Length && remaining[fit] == ' ' ? fit : remaining.LastIndexOf(' ', fit - 1);
            if (split <= 0) split = fit;
            var piece = remaining[..split].TrimEnd();
            if (piece.Length == 0) { split = fit; piece = remaining[..fit].TrimEnd(); }
            if (piece.Length == 0) return widest;
            var line = piece + suffix;
            emit(line);
            widest = Math.Max(widest, d.MeasureText(line, size).Width);
            if (suffix.Length != 0) return widest;
            remaining = remaining[split..].TrimStart();
        }
        return widest;
    }

    /// <summary>Draw the hint at the bottom and return its top edge for the height and facing card.</summary>
    private static float DrawPanel(RenderFrameEvent e, PvFrame f)
    {
        var d = e.Draw;
        var s = HintScale(e);
        if (s <= 0) return 0;
        var fade = Math.Clamp((Environment.TickCount64 - f.Changed) / 250.0, 0.35, 1);
        var lines = new List<(string Text, Color Color, float Size)>(6);
        float maxText = e.Width - 84 * s, widest = 0;
        void Add(string? text, Color color, float units, int maxRows = 4)
        {
            var size = units * s;
            widest = Math.Max(widest, WrapText(d, text, size, maxText, maxRows, line => lines.Add((line, color, size))));
        }

        Add(f.Headline, f.Hint ? Alpha(Neutral, 0.95) : f.Tone, f.Hint ? 22 : 26, maxRows: 4);
        Add(f.Upgrade, Alpha(Neutral, 0.9), 20, maxRows: 2);
        Add(f.Probe, f.ProbeTone, 20, maxRows: 4);
        Add(f.Notice, Alpha(EdgeTone, 0.95), 19, maxRows: 4);
        Add(f.Keys, Alpha(Neutral, 0.9), 18, maxRows: 4);
        if (lines.Count == 0) return e.Height;
        var width = widest + 36 * s;
        var height = lines.Sum(l => l.Size * 1.35f) + 20 * s;
        var x0 = e.Width / 2 - width / 2;
        var y0 = Math.Max(12 * s, e.Height - height - (f.Pinned ? 40 : 120) * s);
        d.FillRect(x0, y0, x0 + width, y0 + height, new Color(10, 14, 20, (byte)(185 * fade)), 10 * s);
        d.FillRect(x0, y0, x0 + 4 * s, y0 + height, Alpha(f.Tone, fade), 2 * s);
        var y = y0 + 10 * s;
        foreach (var (text, color, size) in lines)
        {
            d.Text(e.Width / 2, y, text, Alpha(color, fade), size, TextAlign.Center, TextStyle.Shadow);
            y += size * 1.35f;
        }
        return y0;
    }
}
