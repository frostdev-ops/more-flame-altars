// SPDX-License-Identifier: MIT
// The base menus' room for Flame Altars (0.4.4, Katzen_Opa's report). A player's game, and only a player's game (the
// dedicated server has no base menus), keeps the Flame Altars of each base for its base menus: an array of up to 32
// base infos at +0x44b810 of its UI state, each with a list of the base's altars at +0x28 that has room for 32 and no
// allocator (client build 26430625: emptied and set up by 0x31cf20, filled per altar by the system at 0x31a240, whose
// per-altar step at 0x31a318 asks the game's base query in which base the altar stands). The game's own numbers never
// put more than 16 altars in the world. When one base holds a 33rd, the fill grows that list without may-fail, and the
// game's list code stops the game ("No allocator set in BaseDynamicArray", a deliberate write to address 0):
//   - with the game's own 16 bases (beyondSixteen or mergeBases off, or a game without the merge) when more than 32
//     altars stand in the zones of one base, as when altars were placed inside each other's zones;
//   - in a merged world (mergeBases), where every altar is in base 0, at the 33rd altar zone. 0.3.0 to 0.4.3 gave that
//     list storage of the mod's own (no allocator) instead, and then the game's copies of a base's menu info
//     (0xd65150, 0xd65f00, 0xd3e8e0) freed their copy through the list's allocator, null, past 32: the game crashed.
// The guard is a mid hook on that step's base check (cmp r15, [r13+0x44b818]): when the altar's base has a full list and
// no allocator, it hands the game a base index the game's own check skips, so that altar is left out of the menus
// (they list 32 of the base's altars). Nothing else changes: comfort, storage and the rest come from the game's
// base system, not from this list. Installed on every player's game, whatever its settings.
using Kiln;

namespace MoreFlameAltars;

internal static unsafe class BaseUiGuard
{
    /// <summary>The per-altar step from its base check to the push (client build 26430625, 0x31a318): the offsets the guard
    /// reads are in it (the UI state's array at +0x44b810 and its count at +0x44b818, objects of 0xbc8 bytes, the altar
    /// list at +0x28 with its count at +0x30, capacity at +0x38 and grow callback at +0x40, the push without may-fail).</summary>
    internal const string Pattern =
        "44 0F B6 7D ?? 41 8B C7 4D 3B BD 18 B8 44 00 0F 83 ?? ?? ?? ?? 4D 8B B5 10 B8 44 00 48 69 F0 C8 0B 00 00 49 8B 54 36 30 " +
        "49 8D 3C 36 48 FF C2 4C 8D 47 38 48 89 55 ?? 49 3B 10 76 ?? 48 8B 47 40 48 85 C0 0F 84 ?? ?? ?? ?? 48 F7 DA 48 8D 4F 28 " +
        "45 33 C0 FF D0";

    /// <summary>The base check (cmp r15, [r13+0x44b818], 7 bytes, nothing rip-relative) from the pattern's start.</summary>
    internal const int Site = 8;

    private const int UiArray = 0x44b810, UiCount = 0x44b818, UiObject = 0xbc8, AltarList = 0x28;
    private const int VecCount = 8, VecCapacity = 0x10, VecAllocator = 0x20;

    private static HookHandle? _hook;
    private static long _skipped;

    public static bool Installed => _hook is not null;
    /// <summary>How often the fill left an altar out of a full base menu list since the start (each time the game fills
    /// the list again, the same altar counts again).</summary>
    public static long Skipped => Interlocked.Read(ref _skipped);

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
            _hook = Hooks.Mid(Symbols.Find(Pattern) + Site, Fill);  // Find throws unless the fill is there exactly once
            return true;
        }
        catch (Exception e)
        {
            why = e.Message;
            return false;
        }
    }

    /// <summary>The base check of the base menus' fill: r13 the UI state, r15 the base the altar stands in. Runs on the
    /// game's thread for every altar in a base each time the game fills the list: plain reads of what the game itself
    /// reads right after.</summary>
    internal static void Fill(ref Registers r)
    {
        var ui = r.R13;
        if (ui == 0) return;
        var count = *(ulong*)(ui + UiCount);
        if ((ulong)r.R15 >= count) return;  // no base info for it: the game's own check skips it
        var list = *(nuint*)(ui + UiArray) + (nuint)((ulong)r.R15 * UiObject) + AltarList;
        if (*(ulong*)(list + VecCount) < *(ulong*)(list + VecCapacity) || (*(ulong*)(list + VecAllocator) & ~1UL) != 0) return;
        r.R15 = (nuint)count;  // full and no allocator: the game's own check (jae) now skips this altar
        Interlocked.Increment(ref _skipped);
    }
}
