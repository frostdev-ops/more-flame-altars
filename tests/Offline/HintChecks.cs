// SPDX-License-Identifier: MIT
// Record the mod's actual preview frame with Kiln's managed RenderDraw and a measuring offline render table.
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
    private static readonly List<(string Text, float Size, float Left, float Top, float Right, float Bottom)> Lines = [];

    public static int Run()
    {
        var mod = new MoreFlameAltarsMod();
        var ev = (RenderFrameEvent)Activator.CreateInstance(typeof(RenderFrameEvent), nonPublic: true)!;
        typeof(RenderFrameEvent).GetProperty("ScreenSnapshot", Hidden)!.SetValue(ev, GameScreen.None with { Kind = ScreenKind.InGame });
        var type = mod.GetType();
        var near = Array.CreateInstance(type.GetNestedType("PvNear", BindingFlags.NonPublic)!, 0);
        var frame = type.GetField("_pvFrame", Hidden)!;
        var draw = type.GetMethod("OnPreviewFrame", Hidden)!;
        var native = typeof(RenderDraw).Assembly.GetType("Kiln.RenderNative")!;
        var table = native.GetNestedType("Table")!;
        var field = native.GetField("_tableAddress", BindingFlags.NonPublic | BindingFlags.Static)!;
        var old = field.GetValue(null);
        var address = (nint)NativeMemory.AllocZeroed((nuint)Marshal.SizeOf(table));
        void Set(string slot, nint ptr) => Marshal.WriteIntPtr(address, (int)Marshal.OffsetOf(table, slot), ptr);
        var count = 0;
        var failed = new HashSet<string>();
        void Check(bool ok, string reason) { if (ok) count++; else failed.Add(reason); }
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
            foreach (var (w, h, dpi) in new[] { (1920, 1080, 1f), (1920, 1080, 1.5f), (2560, 1440, 1f), (2560, 1440, 2f) })
            {
                typeof(RenderFrameEvent).GetProperty("Width")!.SetValue(ev, (float)w);
                typeof(RenderFrameEvent).GetProperty("Height")!.SetValue(ev, (float)h);
                typeof(RenderFrameEvent).GetProperty("Scale")!.SetValue(ev, dpi);
                foreach (var mode in new[] { "hint", "pin", "many" })
                {
                    bool hint = mode == "hint", many = mode == "many";
                    var headline = hint ? "F5 · See this altar's build area" : "Would join " + new string('W', 128) + " and Lake into one base";
                    if (many) headline = "Would join " + string.Join(", ", Enumerable.Repeat(new string('W', 115) + "🌄", 64));
                    var keys = hint ? "" : "D-pad height and facing · right stick pan · LB/RB level · A place · X reset · Y outlines · B cancel";
                    var upgrade = hint ? "" : "Upgraded to altar level 3, it would also merge with Lake";
                    var probe = hint ? "" : "Looks placeable here (the game checks it when you place) · 20.3 of 31.5 m from you";
                    var notice = hint ? "" : "Your game's reach is different from the server's.";
                    string[] words = ["Half a metre down (as by hand)", "North"];
                    string[] aim = ["D-pad up/down: height · left/right: turn", "LS: back to moving the altar"];
                    frame.SetValue(mod, Activator.CreateInstance(frame.FieldType,
                        [!hint, false, default(WorldPosition), Array.CreateInstance(type.Assembly.GetType("MoreFlameAltars.ZoneBox")!, 0),
                         0, Color.White, headline, upgrade, probe, Color.White, keys, notice, near, false, default(WorldPosition),
                         0L, 1, false, hint, 0.5d, 0, words, aim, false]));
                    Boxes.Clear();
                    Lines.Clear();
                    _longestMeasure = 0;
                    draw.Invoke(mod, [ev]);
                    Check(_longestMeasure <= 512, "bounded render-thread measurement for many nearby bases");
                    var panel = Boxes[0];
                    Check(panel.Left > 0 && panel.Top > 0 && panel.Right < w && panel.Bottom < h, "hint fully on screen");
                    var bottom = Lines.Where(l => l.Top >= panel.Top).ToArray();
                    Check(bottom[0].Size >= (hint ? 21 : 25), "larger inspection and preview headlines");
                    Check(bottom.All(l => l.Size >= 18 && l.Left >= panel.Left && l.Right <= panel.Right && l.Bottom <= panel.Bottom),
                        "large keys, upgrade, probe and notice inside panel");
                    Check(bottom.Zip(bottom.Skip(1)).All(pair => pair.First.Bottom <= pair.Second.Top), "distinct hint rows");
                    static string Joined(string s) => s.Replace(" ", "");
                    var displayed = Joined(string.Concat(bottom.Select(l => l.Text)));
                    if (many)
                        Check(displayed.EndsWith(Joined("…" + upgrade + probe + notice + keys)) && !displayed.Contains('\ufffd'),
                            "an exceptional merge list is bounded before the other hints");
                    else
                        Check(displayed == Joined(headline + upgrade + probe + notice + keys), "no lost hint text after wrapping");
                    if (hint) { Check(Lines.Count == 1, "short F5 hint stays on one line"); continue; }
                    var card = Boxes[2]; // background and stripe of the bottom panel, then the aim card
                    Check(card.Left > w / 2 && card.Right < w && card.Top > 0 && card.Bottom < panel.Top, "card misses centre and hints");
                    var side = Lines.Where(l => l.Top < panel.Top).ToArray();
                    Check(side.Length == 13 && side.All(l => l.Size >= 14 && l.Left >= card.Left && l.Right <= card.Right &&
                          l.Top >= card.Top && l.Bottom <= card.Bottom), "all labels inside the aim card");
                    Check(aim.All(k => side.Any(l => l.Text == k && l.Size >= 16)), "larger adjustment keys");
                    Check(side.All(a => side.All(b => a == b || a.Right <= b.Left || a.Left >= b.Right ||
                          a.Bottom <= b.Top || b.Bottom <= a.Top)), "no overlapping labels or keys");
                }
            }
        }
        finally
        {
            field.SetValue(null, old);
            NativeMemory.Free((void*)address);
            typeof(RenderDraw).GetMethod("End", Hidden)!.Invoke(ev.Draw, null);
        }

        // The timed explanation has no held altar or target keeping the preview alive. Check the idle tick path.
        var pending = type.GetField("_pvPinHint", Hidden)!;
        var subscription = type.GetField("_pvDraw", Hidden)!;
        var idle = type.GetMethod("ShowIdleHint", Hidden)!;
        var screen = type.GetField("_pvScreen", Hidden)!;
        var help = Activator.CreateInstance(frame.FieldType,
            [false, false, default(WorldPosition), Array.CreateInstance(type.Assembly.GetType("MoreFlameAltars.ZoneBox")!, 0),
             0, Color.White, "Aim at the altar", "", "", Color.White, "", null, near, false, default(WorldPosition),
             1000L, 1, false, true, double.NaN, -1, null, null, false]);
        foreach (var (enabled, kind, now) in new[] { (true, ScreenKind.InGame, 5000L), (false, ScreenKind.InGame, 2000L),
            (true, ScreenKind.Chat, 2000L) })
        {
            screen.SetValue(mod, ScreenKind.InGame);
            pending.SetValue(mod, help);
            idle.Invoke(mod, [true, 1001L]);
            Check(frame.GetValue(mod) == help && subscription.GetValue(mod) != null, "the timed help draws on its own");
            screen.SetValue(mod, kind);
            idle.Invoke(mod, [enabled, now]);
            Check(frame.GetValue(mod) == null && pending.GetValue(mod) == null && subscription.GetValue(mod) == null,
                "timeout, disabling or leaving play removes the help and releases the renderer");
        }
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

    private static float Width(string text, float size) => text.Sum(c => c == 'W' ? 0.95f : 0.58f) * size;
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
        if ((flags & 4) != 0) x -= w / 2;
        if ((flags & 8) != 0) y -= size / 2;
        Lines.Add((text, size, x, y, x + w, y + size));
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Rect(float l, float t, float r, float b, uint color, float radius, float width, int fill)
    { if (fill == 1) Boxes.Add((l, t, r, b)); }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Line(float x, float y, float a, float b, uint c, float w) { }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Circle(float x, float y, float r, uint c, int n, float w, int fill) { }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Triangle(float x, float y, float a, float b, float u, float v, uint c, float w, int fill) { }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Polyline(float* points, uint n, uint color, float width, int closed, int fill) { }
}
