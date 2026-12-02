// SPDX-License-Identifier: MIT
// Values read out of the game's own instructions (0.5.4): client build 27063612 moved the base menus' list in the UI
// state (BaseUiGuard) and the world's base zones (BaseMergeHook), and 0.5.3's constants for them no longer held. The mod
// now takes those offsets from the instructions that use them: Kiln's Symbols.Find finds the code exactly once, the mod
// reads its bytes and checks them here against the same pattern, then checks every value it takes before using it.
// Pure functions, checked offline with the bytes of the game builds read (tests/Offline).
namespace MoreFlameAltars;

internal static class GameCode
{
    /// <summary>A named hole: its first byte in the pattern, its width, and whether its value is signed.</summary>
    private readonly record struct Hole(string Name, int Offset, int Width, bool Signed);

    /// <summary>The bytes a pattern covers (sigdb syntax: hex bytes, ?? wildcards, named holes {name:d8|d16|d32|s32|rel32}).</summary>
    internal static int Length(string pattern) => Parse(pattern, out _).Length;

    /// <summary>Whether <paramref name="code"/> starts with bytes that fit <paramref name="pattern"/>, and the value of
    /// every named hole in them (d8/d16/d32 unsigned, s32 signed, rel32 the raw signed displacement). False when it is
    /// shorter than the pattern or any fixed byte differs.</summary>
    internal static bool TryMatch(string pattern, ReadOnlySpan<byte> code, out Dictionary<string, long> holes)
    {
        holes = [];
        var bytes = Parse(pattern, out var named);
        if (code.Length < bytes.Length) return false;
        for (var i = 0; i < bytes.Length; i++)
            if (bytes[i] >= 0 && code[i] != bytes[i]) return false;
        foreach (var h in named)
        {
            long v = 0;
            for (var k = h.Width - 1; k >= 0; k--) v = (v << 8) | code[h.Offset + k];
            if (h.Signed && h.Width == 4) v = (int)(uint)v;
            holes[h.Name] = v;
        }
        return true;
    }

    private static int[] Parse(string pattern, out List<Hole> holes)
    {
        var bytes = new List<int>();
        holes = [];
        foreach (var token in pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.StartsWith('{'))
            {
                var colon = token.LastIndexOf(':');
                if (!token.EndsWith('}') || colon < 2) throw new FormatException($"bad hole '{token}'");
                var (width, signed) = token[(colon + 1)..^1] switch
                {
                    "d8" => (1, false),
                    "d16" => (2, false),
                    "d32" => (4, false),
                    "s32" or "rel32" => (4, true),
                    var kind => throw new FormatException($"unknown hole type '{kind}'"),
                };
                holes.Add(new Hole(token[1..colon], bytes.Count, width, signed));
                bytes.AddRange(Enumerable.Repeat(-1, width));
            }
            else if (token == "??") bytes.Add(-1);
            else bytes.Add(Convert.ToByte(token, 16));
        }
        return [.. bytes];
    }
}
