// SPDX-License-Identifier: MIT
// The base menus' room for Flame Altars (0.4.4, Katzen_Opa's report). A player's game, and only a player's game (the
// dedicated server has no base menus), keeps the Flame Altars of each base for its base menus: an array of up to 32
// base infos in its UI state (G38UiPlayData), each with a list of the base's altars at +0x28 that has room for 32 and no
// allocator (client build 26430625: the array at +0x44b810, emptied and set up by 0x31cf20 "update_ui_bases_info",
// filled per altar by the system at 0x31a240 "ui_base_name", whose per-altar step at 0x31a318 asks the game's base query
// in which base the altar stands). The game's own numbers never put more than 16 altars in the world. When one base
// holds a 33rd, the fill grows that list without may-fail, and the game's list code stops the game ("No allocator set in
// BaseDynamicArray", a deliberate write to address 0):
//   - with the game's own 16 bases (beyondSixteen or mergeBases off, or a game without the merge) when more than 32
//     altars stand in the zones of one base, as when altars were placed inside each other's zones;
//   - in a merged world (mergeBases), where every altar is in base 0, at the 33rd altar zone. 0.3.0 to 0.4.3 gave that
//     list storage of the mod's own (no allocator) instead, and then the game's copies of a base's menu info
//     (0xd65150, 0xd65f00, 0xd3e8e0) freed their copy through the list's allocator, null, past 32: the game crashed.
// The guard is a mid hook on that step's base check (cmp r15, [r13+count]): when the altar's base has a full list and
// no allocator, it hands the game a base index the game's own check skips, so that altar is left out of the menus
// (they list 32 of the base's altars). Nothing else changes: comfort, storage and the rest come from the game's
// base system, not from this list. Installed on every player's game, whatever its settings.
//
// Client build 27063612 (0.5.4) moved the array to +0x44ede0 (fill 0x31d6b0, step 0x31d788, setup 0x320c10, copies
// 0xd7df10, 0xd7ecc0, 0xd57050; read statically: every one of them the same code as on 26430625 but for the array's
// offset), and 0.5.3's pattern, which spelled +0x44b810 out, found nothing there: no guard, so the crash could return.
// The guard now reads the offsets from the step's own instructions (the cmp's and the mov's displacements, the imul's
// size, the altar list's displacements) and checks them before it goes in.
using Kiln;

namespace MoreFlameAltars;

internal static unsafe class BaseUiGuard
{
    /// <summary>The per-altar step from its base check to the push (client 26430625 at 0x31a318, 27063612 at 0x31d788):
    /// movzx r15d, [rbp-x] (the base the altar stands in); cmp r15, [r13+count]; jae skip; mov r14, [r13+array];
    /// imul rsi, rax, size; mov rdx, [r14+rsi+altars+8] (its count); lea rdi, [r14+rsi]; inc rdx;
    /// lea r8, [rdi+altars+0x10] (its capacity); ...; mov rax, [rdi+altars+0x18] (its grow callback); ...;
    /// lea rcx, [rdi+altars]; xor r8d, r8d (no may-fail); call rax. The holes are the offsets the guard reads.</summary>
    internal const string Pattern =
        "44 0F B6 7D ?? 41 8B C7 4D 3B BD {count:d32} 0F 83 ?? ?? ?? ?? 4D 8B B5 {array:d32} 48 69 F0 {size:d32} " +
        "49 8B 54 36 {altarCount:d8} 49 8D 3C 36 48 FF C2 4C 8D 47 {altarCapacity:d8} 48 89 55 ?? 49 3B 10 76 ?? " +
        "48 8B 47 {altarGrow:d8} 48 85 C0 0F 84 ?? ?? ?? ?? 48 F7 DA 48 8D 4F {altars:d8} 45 33 C0 FF D0";

    /// <summary>The base check (cmp r15, [r13+count], 7 bytes, nothing rip-relative) from the pattern's start.</summary>
    internal const int Site = 8;

    /// <summary>Where the fill finds a base's altar list, as its own instructions say: the UI state's array of base infos
    /// (its pointer at +<see cref="Array"/>, its count at +<see cref="Count"/>), infos of <see cref="Size"/> bytes, each
    /// with its altar list at +<see cref="Altars"/>.</summary>
    internal sealed record Layout(int Array, int Count, int Size, int Altars);

    // the game's lists: pointer, count, capacity, grow callback, allocator (its low bit a flag), then the inline room
    private const int VecCount = 8, VecCapacity = 0x10, VecGrow = 0x18, VecAllocator = 0x20, VecHeader = 0x28;
    // what the guard accepts: the UI state's array within its first 16 MB, a base info of at most 64 KB
    private const long MaxUiOffset = 0x100_0000, MaxInfo = 0x1_0000;

    private static HookHandle? _hook;
    private static Layout? _layout;
    private static long _skipped;

    public static bool Installed => _hook is not null;
    /// <summary>The offsets the installed guard reads (null until it is installed).</summary>
    internal static Layout? Current => _layout;
    /// <summary>How often the fill left an altar out of a full base menu list since the start (each time the game fills
    /// the list again, the same altar counts again).</summary>
    public static long Skipped => Interlocked.Read(ref _skipped);

    /// <summary>The offsets in the step's bytes (<paramref name="code"/>, read where <see cref="Pattern"/> matched), or
    /// null with the reason when the bytes do not fit the pattern or a value is not what the game's lists look like: the
    /// count right after the array's pointer, the altar list's count, capacity and grow callback right after its pointer
    /// (all four displacements positive bytes), 8-byte aligned, and within the UI state and a base info.</summary>
    internal static Layout? Read(ReadOnlySpan<byte> code, out string why)
    {
        why = "";
        if (!GameCode.TryMatch(Pattern, code, out var h))
        {
            why = "the base menus' fill changed on this game build";
            return null;
        }
        long array = h["array"], count = h["count"], size = h["size"], altars = h["altars"];
        if (array <= 0 || array % 8 != 0 || array + VecHeader > MaxUiOffset || count != array + VecCount)
            why = $"the base menus' list is not where it should be on this game build (+0x{array:x}, count +0x{count:x})";
        else if (altars % 8 != 0 || altars + VecGrow >= 0x80 || h["altarCount"] != altars + VecCount ||
                 h["altarCapacity"] != altars + VecCapacity || h["altarGrow"] != altars + VecGrow)
            why = $"a base's altar list is not where it should be on this game build (+0x{altars:x})";
        else if (size % 8 != 0 || size < altars + VecHeader || size > MaxInfo)
            why = $"a base's menu info has a size the guard does not expect on this game build (0x{size:x})";
        return why.Length > 0 ? null : new Layout((int)array, (int)count, (int)size, (int)altars);
    }

    /// <summary>Installs the mid hook once (OnLoad, a player's game). False with the reason when Kiln or this game build
    /// cannot.</summary>
    public static bool Install(out string why)
    {
        why = "";
        if (_hook is not null) return true;
        try
        {
            if (!Hooks.Available) { why = "Kiln's hooks are not available on this game build"; return false; }
            if (!Capabilities.Is("kiln.hooks")) { why = "Kiln's hooks are off"; return false; }
            var at = Symbols.Find(Pattern);  // throws unless the fill is there exactly once
            if (Read(Memory.ReadBytes(at, GameCode.Length(Pattern)), out why) is not { } layout) return false;
            _layout = layout;  // before the hook: the hook never runs without it
            _hook = Hooks.Mid(at + Site, Fill);
            return true;
        }
        catch (Exception e)
        {
            why = e.Message;
            return false;
        }
    }

    /// <summary>The offsets <see cref="Fill"/> reads (the offline checks; the game's come from <see cref="Install"/>).</summary>
    internal static void Use(Layout? layout) => _layout = layout;

    /// <summary>The base check of the base menus' fill: r13 the UI state, r15 the base the altar stands in. Runs on the
    /// game's thread for every altar in a base each time the game fills the list: plain reads of what the game itself
    /// reads right after.</summary>
    internal static void Fill(ref Registers r)
    {
        var at = _layout;
        var ui = r.R13;
        if (at is null || ui == 0) return;
        var count = *(ulong*)(ui + (nuint)at.Count);
        if ((ulong)r.R15 >= count) return;  // no base info for it: the game's own check skips it
        var list = *(nuint*)(ui + (nuint)at.Array) + (nuint)((ulong)r.R15 * (ulong)at.Size) + (nuint)at.Altars;
        if (*(ulong*)(list + VecCount) < *(ulong*)(list + VecCapacity) || (*(ulong*)(list + VecAllocator) & ~1UL) != 0) return;
        r.R15 = (nuint)count;  // full and no allocator: the game's own check (jae) now skips this altar
        Interlocked.Increment(ref _skipped);
    }
}
