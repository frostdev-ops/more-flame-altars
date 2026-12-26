// SPDX-License-Identifier: MIT
// The messages between the server's part of the mod and the window in a player's game (channel "more-flame-altars:ui").
// Registered in the same order on both sides: AltarsState 0, AltarsRequest 1, AltarsResult 2, AltarsLimits 3. Channel
// version 4 since 0.4.0 (buildArea in the settings, the build area at each altar level in AltarsState); version 3 was
// 0.3.0 (mergeBases). 0.4.1 to 0.5.1 keep this wire format: Note carries the cap warning and, since 0.4.4, what the bases of a
// world with more than 16 altar zones are (merged or the game's 16); build-area sides are capped (239 m since 0.4.2). Since
// 0.5.1 a Refresh with FlameLevel 1 (AltarsRequest.OpenWindow) asks for the window as /altars does; older servers read no
// FlameLevel on a Refresh and answer it as a plain one. Since 0.5.2 placeReach rides after everything 0.4.0 to 0.5.1 read
// (AltarsState: the running and saved placeReach and the reach the server's game runs with; AltarsRequest: the edited
// placeReach): Kiln.Network never checks that a decoder read every byte, so an older peer stops before it, and a 0.5.2 game
// reads its absence as an older peer (the game's 8 m, nothing to edit; a request without it keeps the saved value).
// Since 0.5.3 AltarsState carries the server's merged altar zones after the reach, the same way: 0.5.2 stops before it,
// and a 0.5.3 game reads a state without it as a server that does not say (-1).
using Kiln;

namespace MoreFlameAltars;

/// <summary>Enshrouded's transport pads every single-frame message with 0 to 3 zero bytes to a multiple of 4.</summary>
internal static class TransportPadding
{
    public static bool Is(ReadOnlySpan<byte> rest) => rest.Length <= 3 && rest.IndexOfAnyExcept((byte)0) < 0;

    /// <summary>True when nothing remains except optional 0-to-3-byte zero transport padding (consumed).
    /// Non-zero 1-to-3-byte remainders throw; 4 or more bytes are left untouched so the caller reads the next field.</summary>
    public static bool AtEnd(ref NetReader r, string error)
    {
        if (r.End) return true;
        if (r.Remaining > 3) return false;
        if (!Is(r.Rest())) throw new NetFormatException(error);
        return true;
    }

    /// <summary>Rejects 1 to 3 non-zero trailing bytes after the last known field; 0 to 3 zeros are transport padding
    /// and 4 or more bytes are left alone for forward compatibility with newer peers.</summary>
    public static void CheckTail(ref NetReader r, string error)
    {
        if (r.Remaining is > 0 and <= 3 && !Is(r.Rest())) throw new NetFormatException(error);
    }
}

/// <summary>The settings, in the order the messages carry them.</summary>
internal static class SettingIndex
{
    public const int Altars = 0, ExtraAltars = 1, WaterSources = 2, ExtraWaterSources = 3, BeyondSixteen = 4, MergeBases = 5,
        BuildArea = 6, PlaceReach = 7, Count = 8;

    /// <summary>The settings 0.4.0 to 0.5.1 carry, in place; the rest follow at the end of a message (0.5.2).</summary>
    public const int WireCount = 7;

    /// <summary>A setting a request did not carry (a window before 0.5.2 sends no placeReach): the saved value stays.</summary>
    public const int NotSent = -1;

    public static readonly string[] Paths =
        ["altars", "extraAltars", "waterSources", "extraWaterSources", "beyondSixteen", "mergeBases", "buildArea", "placeReach"];

    /// <summary>The lowest and highest value of each setting, in <see cref="Paths"/> order.</summary>
    public static readonly int[] Minimum = [1, 0, 0, 0, 0, 0, 100, MoreFlameAltarsMod.MinReach],
        Maximum = [MoreFlameAltarsMod.AltarHardCap, MoreFlameAltarsMod.AltarHardCap - 1, MoreFlameAltarsMod.WaterCap,
                   MoreFlameAltarsMod.WaterCap - 1, 1, 1, MoreFlameAltarsMod.BuildAreaCap, MoreFlameAltarsMod.MaxReach];

    /// <summary>A request's settings made whole: the ones it did not carry (seven from a window before 0.5.2, or
    /// <see cref="NotSent"/>) take the saved values. Any other length is left as it is (and refused).</summary>
    public static int[] Complete(IReadOnlyList<int> values, IReadOnlyList<int> saved)
    {
        if (values.Count != WireCount && values.Count != Count) return values.ToArray();
        var whole = new int[Count];
        for (var i = 0; i < Count; i++)
            whole[i] = i >= WireCount && (i >= values.Count || values[i] == NotSent) ? saved[i] : values[i];
        return whole;
    }

    /// <summary>The settings that apply at once once the altar-limit hook is in (the rest wait for the next start).</summary>
    public static readonly int[] AltarSettings = [Altars, ExtraAltars, BeyondSixteen, MergeBases];

    /// <summary>The on/off settings (0 or 1 in the messages, true or false in the file).</summary>
    public static bool IsSwitch(int i) => i is BeyondSixteen or MergeBases;

    public static int[] Of(Settings s) =>
        [s.Altars, s.ExtraAltars, s.WaterSources, s.ExtraWaterSources, s.BeyondSixteen ? 1 : 0, s.MergeBases ? 1 : 0, s.BuildArea, s.PlaceReach];

    public static bool Validate(IReadOnlyList<int> values, out string error)
    {
        error = "";
        if (values.Count != Count) { error = "Wrong number of settings."; return false; }
        for (var i = 0; i < Count; i++)
            if (values[i] < Minimum[i] || values[i] > Maximum[i])
            {
                error = $"{Paths[i]} must be {Minimum[i]} to {Maximum[i]}.";
                return false;
            }
        return true;
    }

    public static Settings From(IReadOnlyList<int> v) => new()
    {
        Altars = v[Altars], ExtraAltars = v[ExtraAltars], WaterSources = v[WaterSources], ExtraWaterSources = v[ExtraWaterSources],
        BeyondSixteen = v[BeyondSixteen] != 0, MergeBases = v[MergeBases] != 0, BuildArea = v[BuildArea],
        PlaceReach = v.Count > PlaceReach ? v[PlaceReach] : MoreFlameAltarsMod.MinReach,
    };
}

/// <summary>Server to client: what the window shows. <see cref="Open"/> asks the window to open (the /altars command);
/// otherwise it only refreshes an open one.</summary>
/// <param name="Running">The settings the server started with (what the world uses now).</param>
/// <param name="Saved">The settings in the server's file (used from its next start). BuildArea keeps the requested
/// percent for compatibility with 0.4.0 settings; the boot patch caps each resulting side at 239 m.</param>
/// <param name="AltarsByLevel">Altars the world allows at each Flame level, as the server's game reads them now.</param>
/// <param name="WaterByLevel">Water sources the world allows at each Flame level.</param>
/// <param name="AreaByAltarLevel">One side of the build area, in whole metres, at altar level 1 and up, as the server's
/// game reads it now (empty when it cannot be read).</param>
/// <param name="Reach">How far from the character the server's game places a Flame Altar now, in metres (0.5.2; the item
/// data it runs with). -1: the server did not say (before 0.5.2: the game's 8 m, and no placeReach to edit).</param>
/// <param name="MergedZones">The altar zones the server's game has merged into one base now (0.5.3): 0 when none is
/// merged; -1: the server did not say (before 0.5.3).</param>
public sealed record AltarsState(
    bool Open, bool CanManage, bool Hosted, bool Active, string Note,
    int FlameLevel, int FlameMax, int Altars, int AltarsAllowed, int Water, int WaterAllowed,
    int[] Running, int[] Saved, byte[] AltarsByLevel, byte[] WaterByLevel, int[] AreaByAltarLevel, float Reach = -1,
    int MergedZones = -1) : INetMessage<AltarsState>
{
    /// <summary>The most altar zones a state may say are merged (the world's list holds at most 255).</summary>
    public const int MaxMergedZones = 4096;

    /// <summary>The server has placeReach (0.5.2 or later): the window shows and edits it.</summary>
    public bool ReachKnown => Reach > 0;

    public void Encode(NetWriter w)
    {
        w.Bool(Open).Bool(CanManage).Bool(Hosted).Bool(Active).String(Note)
         .Int32(FlameLevel).Int32(FlameMax).Int32(Altars).Int32(AltarsAllowed).Int32(Water).Int32(WaterAllowed);
        for (var i = 0; i < SettingIndex.WireCount; i++) w.Int32(Running[i]);
        for (var i = 0; i < SettingIndex.WireCount; i++) w.Int32(Saved[i]);
        w.Bytes(AltarsByLevel).Bytes(WaterByLevel).Byte((byte)AreaByAltarLevel.Length);
        foreach (var v in AreaByAltarLevel) w.Int32(v);
        // 0.5.2, after everything an older game reads: placeReach running and saved, and the reach the game runs with
        if (ReachKnown && Running.Length > SettingIndex.PlaceReach && Saved.Length > SettingIndex.PlaceReach)
        {
            w.Int32(Running[SettingIndex.PlaceReach]).Int32(Saved[SettingIndex.PlaceReach]).Single(Reach);
            // 0.5.3, after the reach (only behind it: a 0.5.2 game reads the reach, if any bytes follow, from there)
            if (MergedZones >= 0) w.Int32(Math.Min(MergedZones, MaxMergedZones));
        }
    }

    public static AltarsState Decode(ref NetReader r)
    {
        bool open = r.Bool(), manage = r.Bool(), hosted = r.Bool(), active = r.Bool();
        var note = r.String(1024);
        int level = r.Int32(), max = r.Int32(), altars = r.Int32(), altarsAllowed = r.Int32(), water = r.Int32(), waterAllowed = r.Int32();
        var running = new int[SettingIndex.Count];
        for (var i = 0; i < SettingIndex.WireCount; i++) running[i] = r.Int32();
        var saved = new int[SettingIndex.Count];
        for (var i = 0; i < SettingIndex.WireCount; i++) saved[i] = r.Int32();
        var altarsBy = r.Bytes(64);
        var waterBy = r.Bytes(64);
        var areaCount = r.Byte();
        if (areaCount > 16) throw new NetFormatException("Invalid altar window state.");
        var area = new int[areaCount];
        for (var i = 0; i < area.Length; i++) area[i] = r.Int32();
        // a server before 0.5.2 sends no reach: its game runs with the game's own 8 m
        var reach = -1f;
        running[SettingIndex.PlaceReach] = saved[SettingIndex.PlaceReach] = MoreFlameAltarsMod.MinReach;
        if (!TransportPadding.AtEnd(ref r, "Invalid altar window state."))
        {
            running[SettingIndex.PlaceReach] = r.Int32();
            saved[SettingIndex.PlaceReach] = r.Int32();
            reach = r.Single();
            if (!PreviewWire.Reach(reach) || reach <= 0) throw new NetFormatException("Invalid altar window state.");
        }
        // a server before 0.5.3 does not say what it merged
        var merged = -1;
        if (!TransportPadding.AtEnd(ref r, "Invalid altar window state."))
        {
            merged = r.Int32();
            if (merged is < 0 or > MaxMergedZones) throw new NetFormatException("Invalid altar window state.");
        }
        TransportPadding.CheckTail(ref r, "Invalid altar window state.");
        if (altarsBy.Length != waterBy.Length || max is < 1 or > 255 || level < -1 || level > max ||
            area.Any(m => m is < 0 or > 100_000) ||
            !SettingIndex.Validate(running, out _) || !SettingIndex.Validate(saved, out _))
            throw new NetFormatException("Invalid altar window state.");
        return new(open, manage, hosted, active, note, level, max, altars, altarsAllowed, water, waterAllowed, running, saved,
            altarsBy, waterBy, area, reach, merged);
    }
}

public enum AltarsAction : byte
{
    /// <summary>Send the state again. With <see cref="AltarsRequest.OpenWindow"/> as the level (0.5.1): and open the window,
    /// as /altars does.</summary>
    Refresh = 0,
    /// <summary>Write the settings into the server's file (most apply at its next start; see the window).</summary>
    SaveSettings = 1,
    /// <summary>Set the world's Flame level.</summary>
    SetFlameLevel = 2,
}

/// <summary>Client to server: an action from the window.</summary>
public sealed record AltarsRequest(AltarsAction Action, int[] Settings, int FlameLevel) : INetMessage<AltarsRequest>
{
    /// <summary>The level of a <see cref="AltarsAction.Refresh"/> that asks for the window, as /altars does (0.5.1: the
    /// window key and the pause menu's entry). The window's own Refresh sends 0. Not a new action: a 0.5.0 server refuses
    /// an action it does not know to a player who may not manage ("Only admins may change this") and answers an admin
    /// nothing, but it answers every Refresh with the state, which then opens the window in the game that asked.</summary>
    public const int OpenWindow = 1;

    /// <summary>A Refresh that asks for the window.</summary>
    public bool OpensWindow => Action == AltarsAction.Refresh && FlameLevel == OpenWindow;

    public void Encode(NetWriter w)
    {
        // the seven of 0.4.0 to 0.5.1 in place, then placeReach (0.5.2): an older server reads the seven and stops
        w.Byte((byte)Action).Int32(FlameLevel);
        foreach (var v in Settings.Take(SettingIndex.Count)) w.Int32(v);
    }

    public static AltarsRequest Decode(ref NetReader r)
    {
        var action = (AltarsAction)r.Byte();
        var level = r.Int32();
        var settings = new int[SettingIndex.Count];
        for (var i = 0; i < SettingIndex.WireCount; i++) settings[i] = r.Int32();
        // a window before 0.5.2 sends seven: the server keeps its saved placeReach (SettingIndex.Complete)
        for (var i = SettingIndex.WireCount; i < settings.Length; i++)
            settings[i] = TransportPadding.AtEnd(ref r, "Invalid altar request.") ? SettingIndex.NotSent : r.Int32();
        TransportPadding.CheckTail(ref r, "Invalid altar request.");
        return new(action, settings, level);
    }
}

/// <summary>Server to client: how an action went, in words.</summary>
public sealed record AltarsResult(bool Ok, string Text) : INetMessage<AltarsResult>
{
    public void Encode(NetWriter w) => w.Bool(Ok).String(Text);
    public static AltarsResult Decode(ref NetReader r) => new(r.Bool(), r.String(1024));
}
