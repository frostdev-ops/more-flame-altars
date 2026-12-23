// SPDX-License-Identifier: MIT
// Record the mod's actual preview frame with Kiln's managed RenderDraw and a measuring offline render table.
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Kiln;
using MoreFlameAltars;

internal static unsafe class HintChecks
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly List<(float Left, float Top, float Right, float Bottom)> Boxes = [];
    private static readonly List<(float X0, float Y0, float X1, float Y1)> Segments = [];
    private static readonly List<(string Text, float Size, float Left, float Top, float Right, float Bottom)> Lines = [];
    private static float _widthFactor = 1f;

    public static int Run()
    {
        var mod = new MoreFlameAltarsMod();
        var ev = (RenderFrameEvent)Activator.CreateInstance(typeof(RenderFrameEvent), nonPublic: true)!;
        typeof(RenderFrameEvent).GetProperty("ScreenSnapshot", Hidden)!.SetValue(ev, GameScreen.None with { Kind = ScreenKind.InGame });
        var type = mod.GetType();
        var nearType = type.GetNestedType("PvNear", BindingFlags.NonPublic)!;
        var zoneBoxType = type.Assembly.GetType("MoreFlameAltars.ZoneBox")!;
        var emptyNear = Array.CreateInstance(nearType, 0);
        var emptyLevels = Array.CreateInstance(zoneBoxType, 0);
        var frame = type.GetField("_pvFrame", Hidden)!;
        var draw = type.GetMethod("OnPreviewFrame", Hidden)!;
        var drawTopDown = type.GetMethod("DrawTopDown", Hidden)!;
        var native = typeof(RenderDraw).Assembly.GetType("Kiln.RenderNative")!;
        var table = native.GetNestedType("Table")!;
        var field = native.GetField("_tableAddress", BindingFlags.NonPublic | BindingFlags.Static)!;
        var old = field.GetValue(null);
        var address = (nint)NativeMemory.AllocZeroed((nuint)Marshal.SizeOf(table));
        void Set(string slot, nint ptr) => Marshal.WriteIntPtr(address, (int)Marshal.OffsetOf(table, slot), ptr);
        var count = 0;
        var failed = new HashSet<string>();
        void Check(bool ok, string reason) { if (ok) count++; else failed.Add(reason); }

        object MakeFrame(bool pinned, bool topDown, WorldPosition altar, Array levels, int zoomLevel, string headline,
            string upgrade, string probe, string keys, string? notice, Array near, bool outlines, bool placed, bool hint,
            double sink, int quarter, string[]? words, string[]? aimKeys) =>
            Activator.CreateInstance(frame.FieldType,
                [pinned, topDown, altar, levels, zoomLevel, Color.White, headline, upgrade, probe, Color.White, keys, notice,
                 near, outlines, altar, 0L, 1, placed, hint, sink, quarter, words, aimKeys, false])!;

        void RenderOne(float w, float h, float dpi, object f)
        {
            typeof(RenderFrameEvent).GetProperty("Width")!.SetValue(ev, w);
            typeof(RenderFrameEvent).GetProperty("Height")!.SetValue(ev, h);
            typeof(RenderFrameEvent).GetProperty("Scale")!.SetValue(ev, dpi);
            frame.SetValue(mod, f);
            Boxes.Clear();
            Segments.Clear();
            Lines.Clear();
            _longestMeasure = 0;
            draw.Invoke(mod, [ev]);
        }

        try
        {
            Set("Rect", (nint)(delegate* unmanaged[Cdecl]<float, float, float, float, uint, float, float, int, void>)&Rect);
            Set("Line", (nint)(delegate* unmanaged[Cdecl]<float, float, float, float, uint, float, void>)&Line);
            Set("Circle", (nint)(delegate* unmanaged[Cdecl]<float, float, float, uint, int, float, int, void>)&Circle);
            Set("Triangle", (nint)(delegate* unmanaged[Cdecl]<float, float, float, float, float, float, uint, float, int, void>)&Triangle);
            Set("Polyline", (nint)(delegate* unmanaged[Cdecl]<float*, uint, uint, float, int, int, void>)&Polyline);
            Set("Text", (nint)(delegate* unmanaged[Cdecl]<float, float, uint, float, uint, Str, void>)&Text);
            Set("TextSize", (nint)(delegate* unmanaged[Cdecl]<Str, float, float*, float*, void>)&Size);
            field.SetValue(null, new Lazy<nint>(() => address));
            typeof(RenderDraw).GetMethod("Begin", Hidden)!.Invoke(ev.Draw, null);

            var viewports = new[]
            {
                (1920, 1080, 1f), (1920, 1080, 1.5f), (1920, 1080, 2f),
                (2560, 1440, 1f), (2560, 1440, 1.5f), (2560, 1440, 2f),
                (1280, 720, 1f), (1280, 720, 1.5f),
            };
            float headlineAt1080_15 = 0, headlineAt1080_20 = 0, headlineAt720_10 = 0, headlineAt720_15 = 0;
            foreach (var (w, h, dpi) in viewports)
            {
                var hd = w >= 1920 && h >= 1080;
                foreach (var mode in new[] { "hint", "help", "placed", "pin", "controller", "keyboard", "many", "custom" })
                {
                    bool hint = mode is "hint" or "help", placed = mode == "placed", many = mode == "many",
                        keyboard = mode == "keyboard", controller = mode == "controller", custom = mode == "custom";
                    var headline = mode switch
                    {
                        "hint" => "F5 · See this altar's build area",
                        "help" => "Point the crosshair at the Flame Altar itself (within 31 m), then press F5 again.",
                        "placed" => "LakeShire · level 3 · 120 m build area",
                        "many" => "Would join " + string.Join(", ", Enumerable.Repeat(new string('W', 115) + "🌄", 64)),
                        "keyboard" => "Would merge with LakeShire into one base",
                        _ => "Would join " + new string('W', 128) + " and Lake into one base",
                    };
                    var upgrade = mode switch
                    {
                        "hint" or "help" => "",
                        "placed" => "One base with 2 more altars (amber)",
                        "many" => "Upgraded to altar level 3, it would also merge with " +
                                  string.Join(", ", Enumerable.Repeat("LongBaseName", 64)),
                        _ => "Upgraded to altar level 3, it would also merge with Lake",
                    };
                    var probe = mode switch
                    {
                        "hint" or "help" or "placed" => "",
                        "keyboard" => "Too far from you (35.2 m): pin a Flame Altar within 31.5 m of your character (this world's 32 m, less a margin)",
                        _ => "Looks placeable here (the game checks it when you place) · 20.3 of 31.5 m from you",
                    };
                    var notice = mode switch
                    {
                        "hint" or "help" or "placed" => null,
                        "keyboard" => "Your character's own aim (hidden under this view) left the ground, and the game places only while it rests on the ground: unpin (F5), aim and pin again. The mouse turns that aim: pan with the arrow keys, not the mouse.",
                        _ => "Your game's reach is different from the server's.",
                    };
                    var keys = mode switch
                    {
                        "hint" or "help" => "",
                        "placed" => "WASD or arrows pan · wheel zoom · Esc or F5 close",
                        "keyboard" => "WASD move · arrows pan · wheel zoom · PageUp/PageDown level · Space or click place · Backspace reset · Esc or F5 cancel",
                        _ => "D-pad height and facing · right stick pan · LB/RB level · A place · X reset · Y outlines · B cancel",
                    };
                    string[]? words = hint || placed ? null
                        : keyboard ? ["On the ground", "Facing north"]
                        : ["Half a metre down (as by hand)", "North"];
                    string[]? aim = hint || placed ? null
                        : keyboard ? ["R higher · F deeper", "Q turn left · E turn right"]
                        : controller ? ["LS: height and facing", "with the d-pad"]
                        : custom ? ["Ctrl+Alt+Shift+PageUp higher · Ctrl+Alt+Shift+PageDown deeper",
                                    "Bind a controller key to \"set height and facing\""]
                        : ["D-pad up/down: height · left/right: turn", "LS: back to moving the altar"];

                    RenderOne(w, h, dpi, MakeFrame(!hint, false, default, emptyLevels, 0, headline, upgrade, probe, keys, notice,
                        emptyNear, false, placed, hint, keyboard ? 0.0 : 0.5, 0, words, aim));
                    Check(_longestMeasure <= 512, "bounded render-thread measurement for many nearby bases");
                    var panel = Boxes[0];
                    Check(panel.Left > 0 && panel.Top > 0 && panel.Right < w && panel.Bottom < h, $"hint fully on screen ({w}x{h}@{dpi} {mode})");
                    var bottom = Lines.Where(l => l.Top >= panel.Top).ToArray();
                    Check(bottom.Length > 0 && bottom.All(l => l.Text.Length > 0 && l.Text == l.Text.Trim()),
                        "no empty or untrimmed hint rows");
                    Check(bottom[0].Size >= (hint ? 21 : 25), "larger inspection and preview headlines");
                    if (mode == "pin")
                    {
                        if (w == 1920 && h == 1080 && dpi == 1.5f) headlineAt1080_15 = bottom[0].Size;
                        if (w == 1920 && h == 1080 && dpi == 2f) headlineAt1080_20 = bottom[0].Size;
                        if (w == 1280 && h == 720 && dpi == 1f) headlineAt720_10 = bottom[0].Size;
                        if (w == 1280 && h == 720 && dpi == 1.5f) headlineAt720_15 = bottom[0].Size;
                    }
                    Check(bottom.All(l => l.Size >= 18 && l.Left >= panel.Left && l.Right <= panel.Right && l.Bottom <= panel.Bottom),
                        "large keys, upgrade, probe and notice inside panel");
                    Check(bottom.Zip(bottom.Skip(1)).All(pair => pair.First.Bottom <= pair.Second.Top), "distinct hint rows");
                    static string Joined(string s) => s.Replace(" ", "");
                    var displayed = Joined(string.Concat(bottom.Select(l => l.Text)));
                    if (many)
                        Check(displayed.EndsWith(Joined("…" + probe + (notice ?? "") + keys)) &&
                              displayed.Contains('…') && !displayed.Contains('\ufffd'),
                            "exceptional merge and upgrade lists are bounded before the verdict and keys");
                    else
                        Check(displayed == Joined(headline + upgrade + probe + (notice ?? "") + keys),
                            $"no lost hint text after wrapping ({mode})");
                    if (mode == "hint") { Check(Lines.Count == 1, "short F5 hint stays on one line"); continue; }
                    if (mode is "help" or "placed")
                    {
                        Check(Boxes.Count == 2 && !Lines.Any(l => l.Text.Contains("ghost", StringComparison.OrdinalIgnoreCase)),
                            $"{mode} draws only the bottom panel without an aim card or facing-arrow note");
                        continue;
                    }
                    var card = Boxes[2]; // background and stripe of the bottom panel, then the aim card
                    Check(card.Left > w / 2 && card.Right < w && card.Top > 0 && card.Bottom < panel.Top,
                        $"card misses centre and hints ({w}x{h}@{dpi} {mode})");
                    var side = Lines.Where(l => l.Top < panel.Top).ToArray();
                    var minSide = hd && !many ? 14f : 10f;
                    var minAimKey = hd && !many ? 16f : 11f;
                    Check(side.All(l => l.Size >= minSide && l.Left >= card.Left && l.Right <= card.Right &&
                          l.Top >= card.Top && l.Bottom <= card.Bottom), $"all labels inside the aim card ({w}x{h}@{dpi} {mode})");
                    var cardText = Joined(string.Concat(side.Select(l => l.Text)));
                    Check(cardText.Contains(Joined(MoreFlameAltarsMod.FacingArrowHint)),
                        $"pinned aim card says the arrow sets facing and the game's ghost does not turn ({w}x{h}@{dpi} {mode})");
                    if (!custom)
                    {
                        Check(side.Length is >= 14 and <= 15, $"all default aim card labels present with facing-arrow note on at most 2 lines ({w}x{h}@{dpi} {mode})");
                        Check(aim!.All(k => side.Any(l => l.Text == k && l.Size >= minAimKey)), "larger adjustment keys");
                    }
                    else
                    {
                        Check(aim!.All(k => cardText.Contains(Joined(k))), "long custom aim keys wrap cleanly without dropping text");
                    }
                    Check(side.All(a => side.All(b => a == b || a.Right <= b.Left || a.Left >= b.Right ||
                          a.Bottom <= b.Top || b.Bottom <= a.Top)), $"no overlapping labels or keys ({w}x{h}@{dpi} {mode})");
                }
            }
            Check(Math.Abs(headlineAt1080_20 - headlineAt1080_15) < 1e-4f && Math.Abs(headlineAt720_15 - headlineAt720_10) < 1e-4f,
                "HintScale caps high DPI on 1080p@2x and 720p@1.5x to keep the 1280x720 design canvas");

            // Wide-font gauge clearance regression: preset labels ("as by hand") must never collide with the altar plinth or foot line.
            _widthFactor = 1.35f;
            try
            {
                foreach (var (w, h, dpi) in new[] { (1280, 720, 1f), (1920, 1080, 1f), (2560, 1440, 1f) })
                {
                    RenderOne(w, h, dpi, MakeFrame(true, false, default, emptyLevels, 0, "Separate base", "", "", "F5 cancel", null,
                        emptyNear, false, false, false, 0.5, 0, ["On the ground", "Facing east"], ["R / F"]));
                    var panel = Boxes[0];
                    var card = Boxes[2];
                    // Boxes[3] is the altar plinth, Boxes[4] is the column, Boxes[5] is the earth fill under the ground line.
                    var plinth = Boxes[3];
                    var presets = Lines.Where(l => l.Text is "ground" or "as by hand" or "1 m down").ToArray();
                    Check(presets.Length == 3 && presets.All(p => p.Right < plinth.Left),
                        $"wide-font gauge preset labels clear the altar plinth ({w}x{h})");
                    var footLine = Segments.Where(seg => Math.Abs(seg.Y0 - seg.Y1) < 1e-3f && seg.X1 - seg.X0 > 40 && seg.X0 > card.Left + 40)
                        .OrderBy(seg => seg.X0).First();
                    Check(presets.All(p => p.Right < footLine.X0) && footLine.X1 < card.Right,
                        $"wide-font gauge preset labels clear the altar foot line and keep the arrow inside the card ({w}x{h})");
                    var wideSide = Lines.Where(l => l.Top < panel.Top).ToArray();
                    Check(wideSide.Length <= 14, $"wide-font facing-arrow note stays on at most 2 lines ({w}x{h})");
                }
            }
            finally { _widthFactor = 1f; }

            // Nearby altar labels and level labels in both top-down and in-world views use enlarged HintScale sizes.
            var box = (ZoneBox)Activator.CreateInstance(zoneBoxType, [0.0, 0.0, 0.0, 20.0, 20.0, 20.0])!;
            var levelsArr = Array.CreateInstance(zoneBoxType, 2);
            levelsArr.SetValue(box, 0);
            levelsArr.SetValue(Activator.CreateInstance(zoneBoxType, [0.0, 0.0, 0.0, 40.0, 40.0, 40.0])!, 1);
            var nearArr = Array.CreateInstance(nearType, 1);
            nearArr.SetValue(Activator.CreateInstance(nearType, [box, new WorldPosition(10, 0, 10), "LakeShire · 40 m · level 1 · 14 m away", false, false])!, 0);
            var snap = new CameraVisualSnapshot(CameraPose.LookAt(new WorldPosition(0, 120, 0), new WorldPosition(0, 0, 0), Vector3.UnitZ),
                60, 16 / 9f, 0.1f, 5000, 1, 0, 1, TimeSpan.Zero);
            foreach (var (w, h, dpi, expectedScale) in new[] { (1920f, 1080f, 1f, 1f), (1920f, 1080f, 2f, 1.5f) })
            {
                typeof(RenderFrameEvent).GetProperty("Width")!.SetValue(ev, w);
                typeof(RenderFrameEvent).GetProperty("Height")!.SetValue(ev, h);
                typeof(RenderFrameEvent).GetProperty("Scale")!.SetValue(ev, dpi);
                var tdFrame = MakeFrame(true, true, new WorldPosition(0, 0, 0), levelsArr, 1, "Separate base", "", "", "", null,
                    nearArr, true, false, false, 0.5, 0, null, null);
                Boxes.Clear();
                Lines.Clear();
                drawTopDown.Invoke(mod, [ev, tdFrame, snap, 0.0]);
                var nearLine = Lines.FirstOrDefault(l => l.Text.Contains("LakeShire"));
                var levelLine = Lines.FirstOrDefault(l => l.Text.StartsWith("Level 1", StringComparison.Ordinal));
                Check(nearLine.Text is not null && Math.Abs(nearLine.Size - 18f * expectedScale) < 1e-3f,
                    $"top-down nearby altar label uses enlarged HintScale ({w}x{h}@{dpi})");
                Check(levelLine.Text is not null && Math.Abs(levelLine.Size - 17f * expectedScale) < 1e-3f,
                    $"top-down level label uses enlarged HintScale ({w}x{h}@{dpi})");

                // In-world view nearby label through OnPreviewFrame + RenderCamera.
                var camProp = typeof(RenderFrameEvent).GetProperty("Camera")!;
                var oldCam = camProp.GetValue(ev);
                try
                {
                    var cam = new RenderCamera(new WorldPosition(0, 10, -25), Quaternion.Identity, MathF.PI / 3f);
                    camProp.SetValue(ev, cam);
                    RenderOne(w, h, dpi, MakeFrame(false, false, new WorldPosition(0, 0, 0), levelsArr, 0, "Separate base", "", "", "", null,
                        nearArr, true, false, false, double.NaN, -1, null, null));
                    var worldNear = Lines.FirstOrDefault(l => l.Text.Contains("LakeShire"));
                    Check(worldNear.Text is not null && Math.Abs(worldNear.Size - 18f * expectedScale) < 1e-3f,
                        $"in-world nearby altar label uses enlarged HintScale ({w}x{h}@{dpi})");
                }
                finally { camProp.SetValue(ev, oldCam); }
            }

            // Wrapping edge cases: trailing spaces, whitespace-only frames, multiline strings, ZWJ emoji across index 512, bad viewports.
            RenderOne(1920, 1080, 1f, MakeFrame(false, false, default, emptyLevels, 0, new string('W', 74) + "     ", "", "", "", null,
                emptyNear, false, false, false, double.NaN, -1, null, null));
            Check(Lines.Count == 1 && Lines[0].Text == new string('W', 74), "trailing spaces past maxWidth never add a phantom blank row");

            RenderOne(1920, 1080, 1f, MakeFrame(false, false, default, emptyLevels, 0, "   \r\n  ", "", "", "", null,
                emptyNear, false, false, true, double.NaN, -1, null, null));
            Check(Boxes.Count == 0 && Lines.Count == 0, "whitespace-only hints draw no empty panel");

            RenderOne(1920, 1080, 1f, MakeFrame(false, false, default, emptyLevels, 0, "First line\r\nSecond line\nThird line", "", "", "", null,
                emptyNear, false, false, true, double.NaN, -1, null, null));
            Check(Lines.Count == 1 && Lines[0].Text == "First line Second line Third line", "line endings collapse to clean spaces");

            // Place a ZWJ family emoji and a surrogate-pair emoji right across UTF-16 code unit 512 with narrow glyph width.
            const string zwj = "👨\u200D👩\u200D👧\u200D👦";
            _widthFactor = 0.05f;
            try
            {
                foreach (var padLen in new[] { 508, 509, 510, 511 })
                {
                    var straddling = new string('i', padLen) + zwj + new string('i', 20) + "🌄";
                    RenderOne(1920, 1080, 1f, MakeFrame(false, false, default, emptyLevels, 0, straddling, "", "", "", null,
                        emptyNear, false, false, false, double.NaN, -1, null, null));
                    Check(_longestMeasure <= 512, $"ZWJ at offset {padLen} still bounds MeasureText to 512 UTF-16 units");
                    Check(Lines.Count == 2 && !Lines.Any(l => l.Text.Contains('\ufffd')) &&
                          Lines.Any(l => l.Text.Contains(zwj, StringComparison.Ordinal)) &&
                          Lines.Any(l => l.Text.Contains("🌄", StringComparison.Ordinal)),
                        $"a ZWJ emoji straddling 512 from offset {padLen} stays intact on one row");
                }
            }
            finally { _widthFactor = 1f; }

            foreach (var (w, h, dpi) in new[] { (0f, 1080f, 1f), (1920f, 0f, 1f), (1920f, 1080f, 0f), (1920f, 1080f, -1f),
                (float.NaN, 1080f, 1f), (1920f, 1080f, float.NaN), (1920f, 1080f, float.PositiveInfinity) })
            {
                RenderOne(w, h, dpi, MakeFrame(true, false, default, emptyLevels, 0, "Separate base", "", "", "F5 cancel", null,
                    emptyNear, false, false, false, 0.5, 0, ["On the ground", "Facing north"], ["R / F"]));
                Check(Boxes.Count == 0 && Lines.Count == 0, $"invalid viewport/scale ({w}x{h}@{dpi}) draws nothing");
            }

            // Open Flame Altars window suppresses a Hint frame immediately on the render thread before the next client tick.
            var uiWindow = (UiWindow)Activator.CreateInstance(typeof(UiWindow), Hidden, null,
                ["hint-check", (Action<UiDraw>)(_ => { }), new UiWindowOptions { StartOpen = true }, null], null)!;
            var windowField = type.GetField("_window", Hidden)!;
            windowField.SetValue(mod, uiWindow);
            try
            {
                RenderOne(1920, 1080, 1f, MakeFrame(false, false, default, emptyLevels, 0, "F5 · See this altar's build area", "", "", "", null,
                    emptyNear, false, false, true, double.NaN, -1, null, null));
                Check(Boxes.Count == 0 && Lines.Count == 0, "an open Flame Altars window suppresses hint drawing immediately");
            }
            finally { windowField.SetValue(mod, null); }
        }
        finally
        {
            field.SetValue(null, old);
            NativeMemory.Free((void*)address);
            typeof(RenderDraw).GetMethod("End", Hidden)!.Invoke(ev.Draw, null);
        }

        // Gate check for timed pin refusal explanations: dead, menus, open window, holding an altar, or disabled preview stay silent.
        Check(MoreFlameAltarsMod.CanExplainPinRefusal(false, true, false, ScreenKind.InGame, false, false) &&
              MoreFlameAltarsMod.CanExplainPinRefusal(false, true, null, ScreenKind.InGame, false, false),
            "refused pin press near an altar in play when alive can show the timed explanation");
        Check(!MoreFlameAltarsMod.CanExplainPinRefusal(false, true, false, ScreenKind.InGame, false, dead: true) &&
              !MoreFlameAltarsMod.CanExplainPinRefusal(false, true, false, ScreenKind.InGame, windowOpen: true, false) &&
              !MoreFlameAltarsMod.CanExplainPinRefusal(false, true, true, ScreenKind.InGame, false, false) &&
              !MoreFlameAltarsMod.CanExplainPinRefusal(false, false, false, ScreenKind.InGame, false, false) &&
              !MoreFlameAltarsMod.CanExplainPinRefusal(true, true, false, ScreenKind.InGame, false, false) &&
              !MoreFlameAltarsMod.CanExplainPinRefusal(false, true, false, ScreenKind.Chat, false, false),
            "dead, open window, holding an altar, disabled preview, live pin or non-play screen never consume the hint cooldown");

        // The timed explanation has no held altar or target keeping the preview alive. Check the idle tick path.
        var pending = type.GetField("_pvPinHint", Hidden)!;
        var subscription = type.GetField("_pvDraw", Hidden)!;
        var idle = type.GetMethod("ShowIdleHint", Hidden)!;
        var screen = type.GetField("_pvScreen", Hidden)!;
        var dead = type.GetField("_pvDead", Hidden)!;
        var window = type.GetField("_window", Hidden)!;
        var helpFrame = Activator.CreateInstance(frame.FieldType,
            [false, false, default(WorldPosition), emptyLevels,
             0, Color.White, "Aim at the altar", "", "", Color.White, "", null, emptyNear, false, default(WorldPosition),
             1000L, 1, false, true, double.NaN, -1, null, null, false]);
        var openWindow = (UiWindow)Activator.CreateInstance(typeof(UiWindow), Hidden, null,
            ["idle-check", (Action<UiDraw>)(_ => { }), new UiWindowOptions { StartOpen = true }, null], null)!;
        foreach (var (enabled, kind, now, isDead, winOpen) in new[]
        {
            (true, ScreenKind.InGame, 5000L, false, false),
            (true, ScreenKind.InGame, 999L, false, false),
            (false, ScreenKind.InGame, 2000L, false, false),
            (true, ScreenKind.Chat, 2000L, false, false),
            (true, ScreenKind.InGame, 2000L, true, false),
            (true, ScreenKind.InGame, 2000L, false, true),
        })
        {
            screen.SetValue(mod, ScreenKind.InGame);
            dead.SetValue(mod, false);
            window.SetValue(mod, null);
            pending.SetValue(mod, helpFrame);
            idle.Invoke(mod, [true, 1001L]);
            Check(frame.GetValue(mod) == helpFrame && subscription.GetValue(mod) != null, "the timed help draws on its own");
            screen.SetValue(mod, kind);
            dead.SetValue(mod, isDead);
            window.SetValue(mod, winOpen ? openWindow : null);
            idle.Invoke(mod, [enabled, now]);
            Check(frame.GetValue(mod) == null && pending.GetValue(mod) == null && subscription.GetValue(mod) == null,
                "timeout, clock jump, disabling, death, open window or leaving play removes the help and releases the renderer");
        }
        dead.SetValue(mod, false);
        window.SetValue(mod, null);

        if (failed.Count > 0) throw new Exception(string.Join(", ", failed));
        return count;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Str
    {
        public byte* Data;
        public nuint Length;
        public override string ToString() => Encoding.UTF8.GetString(Data, (int)Length);
    }

    private static float Width(string text, float size) => text.Sum(c => c == 'W' ? 0.95f : 0.58f) * _widthFactor * size;
    private static int _longestMeasure;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Size(Str text, float size, float* w, float* h)
    {
        var value = text.ToString();
        _longestMeasure = Math.Max(_longestMeasure, value.Length);
        *w = Width(value, size);
        *h = size;
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Text(float x, float y, uint color, float size, uint flags, Str value)
    {
        var text = value.ToString();
        float w = Width(text, size);
        if ((flags & 16) != 0) x -= w;
        else if ((flags & 4) != 0) x -= w / 2;
        if ((flags & 8) != 0) y -= size / 2;
        Lines.Add((text, size, x, y, x + w, y + size));
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Rect(float l, float t, float r, float b, uint color, float radius, float width, int fill)
    { if (fill == 1) Boxes.Add((l, t, r, b)); }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Line(float x, float y, float a, float b, uint c, float w) => Segments.Add((x, y, a, b));
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Circle(float x, float y, float r, uint c, int n, float w, int fill) { }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Triangle(float x, float y, float a, float b, float u, float v, uint c, float w, int fill) { }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Polyline(float* points, uint n, uint color, float width, int closed, int fill) { }
}
