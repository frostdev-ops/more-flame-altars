// SPDX-License-Identifier: MIT
using Kiln;

namespace MoreFlameAltars;

/// <summary>Settings, in the mod's config file. The game's table is changed once, before the game starts, so a change
/// applies at the next start; with beyondSixteen on (the hook), a change to the Flame Altar settings applies at once.</summary>
public sealed class Settings
{
    [Comment("Flame Altars a world may have at every Flame level: at least this many. The game's own numbers grow with the " +
             "Flame level: 1, 2, 4, 6, 8, 10, 11, 12, 13, 14, 15, then 16 from Flame level 11 on. A level where the game " +
             "already allows more keeps the game's number. At most 16, or 128 with beyondSixteen."),
     Range(1, 128), RequiresRestart]
    public int Altars { get; set; } = 16;

    [Comment("Flame Altars added to the game's own number at every Flame level, up to 16 (128 with beyondSixteen). With " +
             "Altars at 1 and this at 2, Flame level 0 allows 3, a new world (level 1) allows 4, level 2 allows 6: the game's progression " +
             "with a little more room. 0 adds none."),
     Range(0, 127), RequiresRestart]
    public int ExtraAltars { get; set; }

    internal const string VoxelWarning = "Back up your world before adding more altars. Even empty zones can use terrain storage. " +
        "Watch World Capacity Info > Voxels. New blocks can disappear before 100%. If they do, stop building and keep older backups.";

    [Comment("EXPERIMENTAL, may crash your game. Allow more than 16 Flame Altars (up to 128). " + VoxelWarning +
             " With mergeBases off, altars 17 and up only let you build (no comfort, base chests, survivor " +
             "beds, animals, journal entry). Every player needs the mod. Your world, your call. While more than 16 altar " +
             "zones are merged into one base, it cannot be switched off while the world runs."),
     RequiresRestart]
    public bool BeyondSixteen { get; set; }

    [Comment("EXPERIMENTAL, with beyondSixteen. When the world has more than 16 altar zones, the mod makes all altars " +
             "ONE base (XHL's technique), so altars past 16 get comfort, base chests and the rest too. The price: one " +
             "base in the journal, every base chest shared by all altars, one base's comfort and beds. Off: the game's 16 " +
             "bases, altars past 16 build-only. While more than 16 altar zones are merged, it cannot be switched off " +
             "while the world runs. Not tested in a real game yet."),
     RequiresRestart]
    public bool MergeBases { get; set; } = true;

    [Comment("Water sources a world may have at every Flame level: at least this many. The game's own numbers: 1 up to " +
             "Flame level 3, then 5, 10, 20, 30, 40, and 50 from Flame level 9 on. 0 leaves the game's numbers."),
     Range(0, 50), RequiresRestart]
    public int WaterSources { get; set; }

    [Comment("Water sources added to the game's own number at every Flame level, up to 50. 0 adds none."),
     Range(0, 49), RequiresRestart]
    public int ExtraWaterSources { get; set; }

    [Comment("The build area of every Flame Altar, in percent of the game's own: 100 keeps the game's sizes, up to " +
             "200 for levels 1-3. Every side is capped at 239 metres: levels 4-5 stop growing at 149%. Larger build " +
             "areas lose saved building blocks in the game. Applies to new and placed altars from the next start."),
     Range(100, MoreFlameAltarsMod.BuildAreaCap), RequiresRestart]
    public int BuildArea { get; set; } = 100;

    [Comment("How far from your character a Flame Altar can be placed, in metres: 8 is the game's own, up to 64. The default " +
             "32 leaves room to move a pinned altar (F5) its full 16 m from a spot up to 15 m away. The game's own crosshair reaches at " +
             "most 31 m whatever this says, so farther spots are for the pin. Applies from the next start. On a server the " +
             "server's value decides what it places; every player's game sets its own cursor from its own value at its " +
             "start, so keep them the same (Kiln compares them when a player joins, as for buildArea: a warning, or a " +
             "refusal on a server set to refuse other mod settings)."),
     Range(MoreFlameAltarsMod.MinReach, MoreFlameAltarsMod.MaxReach), RequiresRestart]
    public int PlaceReach { get; set; } = 32;

    [Comment("Your game only. While you hold a Flame Altar to place, shows its build area where you aim, the build areas of " +
             "the altars near it, and whether it would be a separate base or merge with one (also after an upgrade). F5 " +
             "pins it and looks from above. Looking at a Flame Altar that stands, F5 shows its build area from above. " +
             "Ctrl+F5 switches both (keys: Kiln menu > Keys).")]
    public bool PlacementPreview { get; set; } = true;

    [Comment("Your game only. The placement preview draws the outlines and names of the Flame Altars near it. Shift+F5 " +
             "switches it.")]
    public bool PreviewOutlines { get; set; } = true;

    [Comment("Your game only. How deep a Flame Altar placed from the pin (F5, the view from above) goes into the ground, in " +
             "metres: 0.5 is as deep as the game puts one you place yourself, 0 stands it on top of the ground, a negative " +
             "number lifts it above the ground. While pinned, R and F (controller: LS, then the d-pad) change it, and your " +
             "last choice is kept here. The game still checks the spot when you place."),
     Range(-1, 2, 0.25, SoftMin = true, SoftMax = true)]
    public double PlaceDepth { get; set; } = PreviewGeometry.HandSink;

    [Comment("Your game only. Which way a Flame Altar placed from the pin faces: You (toward your character, the nearest " +
             "of the four directions, as when you place one yourself), North, East, South or West. The game turns altars only " +
             "in quarter turns, so the build area stays a square. While pinned, Q and E (controller: LS, then the d-pad) turn " +
             "it, and your last choice is kept here.")]
    public AltarFacing PlaceFacing { get; set; } = AltarFacing.You;

    [Comment("Your game only. Which way is up in the view from above (F5, pinned or at a placed altar): FaceUp puts what " +
             "was ahead of you at the top, so the mouse moves the game's altar under your aim the same way as the arrow " +
             "keys and WASD; NorthUp keeps north at the top, as up to 0.5.9. Applies the next time the view opens.")]
    public TopViewWay TopView { get; set; } = TopViewWay.FaceUp;
}

/// <summary>Raises the game's lists of Flame Altars and water sources per Flame level (keen::BalancingTable,
/// altarsPerFlameLevel and waterSourcesPerFlameLevel) before the game reads them. The game reads that table once, at its
/// start, so the change is made in the boot phase.</summary>
public sealed partial class MoreFlameAltarsMod : Mod
{
    /// <summary>The game's balancing table: the one resource of its type.</summary>
    internal static readonly Guid BalancingTableId = Guid.Parse("82706b40-61b1-4b8f-8b23-dcec6971bda1");

    /// <summary>The highest number the game's own lists hold: the game's code caps altars at 16, and 50 water sources is
    /// the most its table gives. The mod never goes past either, except altars with beyondSixteen (up to
    /// <see cref="AltarHardCap"/>, see AltarLimitHook.cs).</summary>
    internal const int AltarCap = 16, WaterCap = 50, AltarHardCap = 128;

    internal static int CapOf(Settings s) => s.BeyondSixteen ? AltarHardCap : AltarCap;

    /// <summary>The requested build-area scale, in percent. Each resulting side has a separate safety cap.</summary>
    internal const int BuildAreaCap = 200;

    /// <summary>The largest side that stays within the game's save limit wherever the altar stands: the world save keeps
    /// at most 4,096 chunks of 16 m per base (a 256 m cube) and silently skips the rest, scattered across the base. A side
    /// under 240 m touches at most 16 chunks per axis; exactly 240 m can touch 17 when a face sits on the chunk grid.</summary>
    internal const int SafeBuildAreaMetres = 239;

    /// <summary>The game's build area (one side of its cube, metres) at altar level 0 to 5 (game data 1287369).</summary>
    internal static readonly int[] GameBuildArea = [0, 40, 80, 120, 160, 160];

    /// <summary>The Flame Altar the player places: Prop_Building_T0_FlameAltar_Small_Build_Base (item id 0xebb93c94), the
    /// only item of the game data that places an altar (every keen::ItemInfo scanned for the altar templates' GUIDs; the
    /// upgraded altars are templates swapped in place, not items).</summary>
    internal static readonly Guid AltarItemId = Guid.Parse("85ad0843-7f32-4026-95d2-96c8e54e2899");

    internal const string AltarItemType = "keen::ItemInfo";

    /// <summary>placeReach's bounds, in metres: 8 is the game's own (the item's maxDistance).</summary>
    internal const int MinReach = 8, MaxReach = 64;

    /// <summary>The item's reach fields (EquipmentSetup at ItemInfo +0x104): maxDistance (+0x3ac), the straight-line
    /// distance the game's cursor checks test while directionalDistances is off, as it is for the altar, and
    /// maxHorizontalDistance (+0x3b0), which they test instead when it is on. Both are 8 m in the game's data, on the client
    /// (build 26430625) and the dedicated server (26430253); restrictDistance stays on.</summary>
    internal static readonly string[] ReachFields = ["equipment.maxDistance", "equipment.maxHorizontalDistance"];

    /// <summary>One side of the build area at an altar level, in metres, with <paramref name="percent"/>.</summary>
    internal static double BuildAreaAt(int gameMetres, int percent) =>
        Math.Min(SafeBuildAreaMetres, gameMetres * Math.Clamp(percent, 100, BuildAreaCap) / 100.0);

    internal static string BuildAreaWarning(int percent) => GameBuildArea[^1] * Math.Clamp(percent, 100, BuildAreaCap) / 100.0 > SafeBuildAreaMetres
        ? $"levels 4-5 are capped at {SafeBuildAreaMetres} m; larger build areas lose saved building blocks in the game" : "";

    private bool _buildAreaCapWarned;

    private void WarnBuildAreaCap(int percent)
    {
        if (_buildAreaCapWarned || BuildAreaWarning(percent) is not { Length: > 0 } warning) return;
        _buildAreaCapWarned = true;
        Log.Warn("More Flame Altars: " + warning);
    }

    public override void OnBoot(BootContext boot)
    {
        var s = Config.Register<Settings>().Value;
        WarnBuildAreaCap(s.BuildArea);
        var block = Patch(s);
        var reach = ReachPatch(s);
        if (block is null && reach is null)
        {
            Log.Info("More Flame Altars: every setting leaves the game's numbers, nothing to change");
            return;
        }
        var definitions = BootDefinitions.For(boot);
        if (block is not null)
        {
            var staged = definitions.Define("altars", block);
            if (!staged.Ok) throw new InvalidOperationException($"More Flame Altars: the change was not accepted: {staged.Reason}");
        }
        if (reach is not null)
        {
            // a document of its own: the Flame Altar's item data, read by both cursor programs at every step
            var staged = definitions.Define("reach", reach);
            if (!staged.Ok)
                Log.Warn($"More Flame Altars: the placing reach was not accepted ({staged.Reason}); a Flame Altar is placed within the game's {MinReach} m");
        }
        Log.Info($"More Flame Altars: {Describe(s)}, from this start on");
    }

    /// <summary>The boot patch of the Flame Altar's reach, or null at the game's 8 m: the item data's maxDistance and
    /// maxHorizontalDistance at least <see cref="Settings.PlaceReach"/> (never below the game's own value). The game's
    /// cursor checks read both from the item at every step (client 0x292790 and the cursor checks around it, the hosted
    /// world's server cursor, the dedicated server's inlined check at 0x9ef2b), and the crosshair takes its length from
    /// maxDistance, held within 7 to 31 m (client 0x28cdd0).</summary>
    internal static ResourcePatchBlock? ReachPatch(Settings s)
    {
        var reach = Math.Clamp(s.PlaceReach, MinReach, MaxReach);
        if (reach <= MinReach) return null;
        var block = new ResourcePatchBlock { Resource = AltarItemId, Type = AltarItemType };
        foreach (var field in ReachFields) block.Set[field] = new ResourceValue { Min = reach, RaiseOnly = true };
        return block;
    }

    /// <summary>The reach this start's boot content gave the item (set in OnLoad): placeReach when the boot content is in,
    /// else the game's 8 m. What <see cref="ReachNow"/> answers when the item data can't be read.</summary>
    private double _bootReach = MinReach;

    private double _reachRead = double.NaN;  // the item data's reach, once read (it is boot data: it does not change)
    private long _reachRetryAt;

    /// <summary>The Flame Altar's reach as this side's game runs with it, in metres: the item data Kiln serves to the game
    /// (this start's boot patch in it), <see cref="PreviewGeometry.UnlimitedReach"/> when its restrictDistance is off;
    /// <see cref="_bootReach"/> while the data can't be read. Any thread.</summary>
    internal double ReachNow()
    {
        var known = Volatile.Read(ref _reachRead);
        if (!double.IsNaN(known)) return known;
        var now = Environment.TickCount64;
        if (now >= Interlocked.Read(ref _reachRetryAt))
        {
            if (ReadReach() is { } read)
            {
                Volatile.Write(ref _reachRead, read);
                return read;
            }
            Interlocked.Exchange(ref _reachRetryAt, now + 10_000);
        }
        return _bootReach;
    }

    /// <summary>Reads the Flame Altar's reach from its item data (null when it can't); the offline checks set it.</summary>
    internal static Func<double?> ReadReach = () =>
    {
        try
        {
            if (!Assets.Available || Assets.Reflect(new AssetKey(AltarItemId, AltarItemType)) is not { } item) return null;
            if (item["equipment.restrictDistance"] is false) return PreviewGeometry.UnlimitedReach;
            var metres = Convert.ToDouble(item["equipment.maxDistance"], System.Globalization.CultureInfo.InvariantCulture);
            return double.IsFinite(metres) && metres > 0 ? Math.Min(metres, PreviewGeometry.UnlimitedReach) : null;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return null;
        }
    };

    /// <summary>A reach in words: "32 m", or "any distance" when the item's distance check is off.</summary>
    internal static string ReachWords(double metres) =>
        metres >= PreviewGeometry.UnlimitedReach ? "any distance (the game's distance check for it is off)" : $"{metres:0.#} m";

    public override void OnLoad()
    {
        OpenChannel();
        StartPreviewParts();
        // OnBoot uses a separate instance, and already warned for this start's running setting.
        _buildAreaCapWarned = BuildAreaWarning(Cfg().Value.BuildArea).Length > 0;
        _observedSettings = Saved(Cfg());
        Context.Tick.Pre += CheckSettings;
        if (Ui.Available) OpenWindow();
        const string altarUiGuard = "limits.altar_ui_guard";
        if (Mods.Side == ModSide.Client && !Capabilities.Is(altarUiGuard))
            Log.Warn($"More Flame Altars: Kiln's base menu guard is unavailable ({Capabilities.Why(altarUiGuard)}). " +
                     "This game can crash in a world where one base holds more than 32 Flame Altars.");
        if (TerrainSnapshotHook.Install(out var snapshotWhy))
            Log.Info("More Flame Altars: the terrain of a new or larger base area is copied in pieces, a few milliseconds per step");
        else
            Log.Info($"More Flame Altars: the terrain of a new or larger base area is copied in one step, as in the game ({snapshotWhy})");
        if (WantsMergeWatch(Mods.Side))
        {
            // switched off: the game's own functions run; the first rebuild registers the base system, so a merge this game
            // learns of on joining a server rebuilds the bases its client world built already (0.5.3)
            if (BaseMergeHook.InstallWatch(out var watch))
                _watchLateSession = Client.InGame ? Client.ClientWorldSession : 0;
            else
                Log.Info($"More Flame Altars: this game cannot watch its base rebuilds ({watch}): on a server that merges more than " +
                         "16 altar zones, rejoin if your game shows separate bases");
        }
        if (Cfg().Value.BeyondSixteen)
        {
            if (AltarLimitHook.Install(HookRules(), out var why))
                Log.Info($"More Flame Altars: altars above 16 are on (up to {AltarHardCap}, experimental)" +
                         (Cfg().Value.MergeBases ? "" : ": altars 17 and up are build-only"));
            else
                Log.Warn($"More Flame Altars: altars above 16 could not be switched on ({why}); the game's limit of 16 stays");
        }
        // merging needs the limit hook too: without it the server tells players it has no more than 16 (no merge)
        _mergeWanted = Cfg().Value.BeyondSixteen && Cfg().Value.MergeBases && AltarLimitHook.Installed;
        if (_mergeWanted)
        {
            if (BaseMergeHook.Install(out var why))
                Log.Info("More Flame Altars: more than 16 altar zones become one base (mergeBases, experimental)");
            else
                Log.Warn($"More Flame Altars: mergeBases could not be switched on ({why}); altars 17 and up stay build-only");
            BaseMergeHook.SetEnabled(BaseMergeHook.Installed && Client.IsDedicatedServer);
        }
        if (Patch(Cfg().Value) is null && ReachPatch(Cfg().Value) is null) return;  // OnBoot said so
        var state = Mods.BootState(Context.Info.Id);
        _bootReach = state.State == BootModState.Committed && ReachPatch(Cfg().Value) is not null ? Cfg().Value.PlaceReach : MinReach;
        if (state.State == BootModState.Committed)
            Log.Info($"More Flame Altars: the game started with the mod's data: {Describe(Cfg().Value)}; a Flame Altar is placed " +
                     $"within {ReachWords(ReachNow())} of the character");
        else
            Log.Warn($"More Flame Altars: not active in this start ({state.State}" +
                     (state.Issues.Count > 0 ? $": {state.Issues[0].Reason}" : "") +
                     "). It changes the game's data before the game starts, so it needs a restart after it is switched on " +
                     "or after its settings change.");
    }

    /// <summary>The placement preview's channel, and in a player's game its keys, its client tick and its drawing. A failure
    /// here leaves the altar numbers, management window and base merging active.</summary>
    private void StartPreviewParts()
    {
        try
        {
            OpenPreviewChannel();
            if (Ui.Available && !Client.IsDedicatedServer) StartPreview();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Log.Warn($"More Flame Altars: the placement preview is off in this start ({e.GetType().Name}: {e.Message}); " +
                     "the rest of the mod works as before");
        }
    }

    /// <summary>The hook's rules: this start's table was made with the running settings (what OnBoot read); the answer
    /// follows the settings as they are saved now, with beyondSixteen and mergeBases on while <see cref="_mergeHeld"/>.</summary>
    private AltarLimitHook.Rules HookRules()
    {
        var saved = SettingIndex.From(Saved(Cfg()));
        if (_mergeHeld) saved.BeyondSixteen = saved.MergeBases = true;
        return new(AltarRule.Of(Cfg().Value), AltarRule.Of(saved));
    }

    /// <summary>ApplyNow refused switching the merge off and could not write the switches back: the file says off, but they
    /// count as on until the next start or until the merge ends, so the limit stays above 16 and players keep merging
    /// with the server (every caller of <see cref="HookRules"/>, a player's disconnect too, reads the file again).</summary>
    private bool _mergeHeld;

    /// <summary>After the settings changed (tick thread): with the hook in, or beyondSixteen just switched on, the altar
    /// settings apply at once, here and in every joined Kiln client. Says what applies when.</summary>
    private int[]? _observedSettings;
    private readonly int[] _settingsScratch = new int[SettingIndex.Count];
    private long _nextSettingsCheck;

    // Kiln emits no event when TrySet restores a restart entry to its running value: look at the saved settings once a
    // second only when a restart entry differs from running or a merge is held (otherwise ConfigChangedEvent fires on
    // every change away from running, so idle ticks allocate nothing).
    private void CheckSettings(in TickInfo tick)
    {
        var now = Environment.TickCount64;
        if (now < _nextSettingsCheck || _saving || !IsServerSide) return;
        _nextSettingsCheck = now + 1000;
        // a server, or a game that hosts its world, merges by its own settings (a joined game: by the server's, OnLimits)
        if (BaseMergeHook.Installed && BaseMergeHook.Enabled != _mergeWanted)
            BaseMergeHook.SetEnabled(_mergeWanted);
        var cfg = Cfg();
        if (_observedSettings is { } old)
        {
            if (!_mergeHeld && MatchesRunning(old, cfg.Value)) return;
            SavedInto(cfg, _settingsScratch);
            if (SameSettings(old, _settingsScratch) && !(_mergeHeld && MergedZonesNow() <= AltarCap)) return;
        }
        ApplyNow();
    }

    private static bool MatchesRunning(int[] observed, Settings s) =>
        observed.Length == SettingIndex.Count &&
        observed[SettingIndex.Altars] == s.Altars &&
        observed[SettingIndex.ExtraAltars] == s.ExtraAltars &&
        observed[SettingIndex.WaterSources] == s.WaterSources &&
        observed[SettingIndex.ExtraWaterSources] == s.ExtraWaterSources &&
        observed[SettingIndex.BeyondSixteen] == (s.BeyondSixteen ? 1 : 0) &&
        observed[SettingIndex.MergeBases] == (s.MergeBases ? 1 : 0) &&
        observed[SettingIndex.BuildArea] == s.BuildArea &&
        observed[SettingIndex.PlaceReach] == s.PlaceReach;

    private static bool SameSettings(int[] a, int[] b)
    {
        if (a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++)
            if (a[i] != b[i]) return false;
        return true;
    }

    /// <summary>A dedicated server, or a game that hosts its world: the side whose settings decide the limits.</summary>
    private static bool IsServerSide => ServerSide();
    private static Func<bool> ServerSide = () => Client.IsDedicatedServer || Client.IsHosting;  // the offline checks set it

    private string ApplyNow()
    {
        // a change made elsewhere (Kiln's settings menu, the file while the server runs) that would end a merge in effect:
        // the switches are set back and the merge stays (the window and /altars set refuse before they write)
        var refused = IsServerSide && MergeOffRefusal(Saved(Cfg()), MergedZonesNow()) is { } refusal ? refusal : null;
        if (refused is not null)
        {
            var back = true;
            _saving = true;
            try
            {
                foreach (var i in new[] { SettingIndex.BeyondSixteen, SettingIndex.MergeBases })
                    if (Saved(Cfg())[i] == 0 && !Cfg().TrySet(SettingIndex.Paths[i], true, out _)) back = false;
            }
            finally { _saving = false; }
            refused += back ? " The setting was set back to on. " : " Setting it back in the file failed; the merge stays until the next start. ";
            Log.Warn("More Flame Altars: " + refused.Trim());
        }
        _observedSettings = Saved(Cfg());
        _mergeHeld = refused is not null &&
                     (_observedSettings[SettingIndex.BeyondSixteen] == 0 || _observedSettings[SettingIndex.MergeBases] == 0);
        var saved = SettingIndex.From(_observedSettings);
        if (refused is not null) saved.BeyondSixteen = saved.MergeBases = true;
        WarnBuildAreaCap(saved.BuildArea);
        // kept up to date while this game is joined too, so hosting a world later merges by the settings as they are now
        _mergeWanted = saved.BeyondSixteen && saved.MergeBases && AltarLimitHook.Installed;
        if (!IsServerSide) return "A game that joins a server follows the server's numbers.";
        var running = Cfg().Value;
        var later = LaterWords(saved, running);
        string? failed = null;
        // a failure is in the text, which the window's request and /altars set log and answer
        if (!AltarLimitHook.Installed && saved.BeyondSixteen && !AltarLimitHook.Install(HookRules(), out var why)) failed = why;
        var merge = ApplyMerge(saved.BeyondSixteen && saved.MergeBases && AltarLimitHook.Installed);
        if (!AltarLimitHook.Installed)
            return refused + (failed is null ? AppliesWhen() : $"Altars above 16 could not be switched on now ({failed}). {AppliesWhen()}") + merge;
        AltarLimitHook.SetRules(HookRules());
        var limits = LimitsMessage();
        var sent = limits.ByLevel.Length > 0 ? _ch?.SendToAll(limits) ?? 0 : 0;
        var altarsOnly = new Settings
        {
            Altars = saved.Altars, ExtraAltars = saved.ExtraAltars, BeyondSixteen = saved.BeyondSixteen, MergeBases = saved.MergeBases,
        };
        Log.Info($"More Flame Altars: the Flame Altar limit now: {Describe(altarsOnly)}" + (sent > 0 ? $"; sent to {sent} player(s)" : ""));
        return refused + "The Flame Altar limit applies now." + (later.Length > 0 ? $" {later}: {AppliesWhen()}" : "") + merge;
    }

    /// <summary>The saved settings that wait for the next start, in words ("Water sources, the build area and the placing
    /// reach"), empty when none differs from the running ones.</summary>
    internal static string LaterWords(Settings saved, Settings running)
    {
        var parts = new List<string>();
        if (saved.WaterSources != running.WaterSources || saved.ExtraWaterSources != running.ExtraWaterSources) parts.Add("water sources");
        if (saved.BuildArea != running.BuildArea) parts.Add("the build area");
        if (saved.PlaceReach != running.PlaceReach) parts.Add("the placing reach");
        if (parts.Count == 0) return "";
        var text = parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1];
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    /// <summary>Whether this server (or hosted world) merges bases past 16 zones: the saved settings' wish, set on the
    /// tick thread (CheckSettings applies it once a second).</summary>
    private static volatile bool _mergeWanted;

    /// <summary>Server side: mergeBases as saved, now. Installs the hooks the first time. A sentence for the answer when
    /// something is worth saying.</summary>
    private static string ApplyMerge(bool wanted)
    {
        _mergeWanted = wanted;
        if (!wanted)
        {
            var was = BaseMergeHook.Enabled;
            BaseMergeHook.SetEnabled(false);
            return was ? " Bases are no longer merged: the game's 16 bases return at its next rebuild of them." : "";
        }
        if (!BaseMergeHook.Installed && !BaseMergeHook.Install(out var why))
            return $" mergeBases could not be switched on ({why}): altars 17 and up stay build-only.";
        var on = !BaseMergeHook.Enabled;
        BaseMergeHook.SetEnabled(true);
        return on ? " With more than 16 altar zones, all altars are one base from the game's next rebuild of its bases." : "";
    }

    public override void OnUnload()
    {
        StopPreview();
        TerrainSnapshotHook.Release();
        BaseMergeHook.Release();
    }

    /// <summary>Whether this side installs <see cref="BaseMergeHook.InstallWatch"/> at its start: every player's game (it
    /// may join a server that merges); a dedicated server merges by its own settings, as before.</summary>
    internal static bool WantsMergeWatch(ModSide side) => side == ModSide.Client;

    /// <summary>The client world in which the watch came in while it was running (a mod reloaded in play, or only with the
    /// merge on joining): the bases built before it were not seen. 0: none. Only that world: the next one (the next server
    /// joined, however this game left the last) is built with the watch in.</summary>
    private static uint _watchLateSession;

    /// <summary>The watch came in late in the world <paramref name="session"/> (<see cref="_watchLateSession"/>).</summary>
    internal static bool WatchLate(uint lateSession, uint session) => lateSession != 0 && lateSession == session;

    private static bool WatchLateNow => WatchLate(_watchLateSession, Client.ClientWorldSession);

    /// <summary>The altar zones merged into one base on this side now, 0 when no base system is merged (the offline
    /// checks set it).</summary>
    private static Func<int> MergedZonesNow = () => BaseMergeHook.Enabled && BaseMergeHook.MergedNow > 0 ? BaseMergeHook.MergedZones : 0;

    /// <summary>Why settings that switch beyondSixteen or mergeBases off are refused while <paramref name="mergedZones"/>
    /// altar zones are one merged base, or null when they may be saved. Switching off would split the merged base into
    /// the game's 16 bases while the world runs; at the next start the game makes its own 16 bases from scratch, the path
    /// the lab checked, so the way out names that too.</summary>
    internal static string? MergeOffRefusal(IReadOnlyList<int> next, int mergedZones)
    {
        if (mergedZones <= AltarCap) return null;
        bool beyondOff = next[SettingIndex.BeyondSixteen] == 0, mergeOff = next[SettingIndex.MergeBases] == 0;
        if (!beyondOff && !mergeOff) return null;
        var what = beyondOff && mergeOff ? "beyondSixteen and mergeBases stay on" : beyondOff ? "beyondSixteen stays on" : "mergeBases stays on";
        return $"{what}: this world's {mergedZones} altar zones are one merged base right now, and switching it off while the world " +
               "runs would split them into the game's 16 bases at once (the altars past those 16 would lose comfort, base chests and " +
               "survivor beds). To go back to separate bases: remove Flame Altars until 16 altar zones or fewer are left (the merge " +
               "ends by itself), then switch it off. Or stop the server, set it in kiln/config/more-flame-altars.json and " +
               "start it again (a world you host: close it, set it in Kiln's menu > Mods > More Flame Altars > Config, and " +
               "host it again): the game then makes its own 16 bases.";
    }

    /// <summary>The boot patch for these settings, or null when they leave every number as the game has it.</summary>
    internal static ResourcePatchBlock? Patch(Settings s)
    {
        var block = new ResourcePatchBlock { Resource = BalancingTableId, Type = "keen::BalancingTable" };
        if (Raise(s.Altars, s.ExtraAltars, CapOf(s)) is { } altars) block.Set["altarsPerFlameLevel[*]"] = altars;
        if (Raise(s.WaterSources, s.ExtraWaterSources, WaterCap) is { } water) block.Set["waterSourcesPerFlameLevel[*]"] = water;
        if (Scale(s.BuildArea) is { } area)
            foreach (var axis in BuildAreaAxes) block.Set[$"buildzoneSizesPerAltarLevel[*].{axis}"] = area;
        return block.Set.Count == 0 ? null : block;
    }

    /// <summary>The three sides of the game's build-area cube (BlobArray&lt;float3&gt; buildzoneSizesPerAltarLevel).</summary>
    internal static readonly string[] BuildAreaAxes = ["x", "y", "z"];

    /// <summary>Scale each side independently, then cap it at the safe maximum. Do not use RaiseOnly here: it could
    /// override the safety cap if an original side ever exceeded it. Null at 100, which changes nothing.</summary>
    private static ResourceValue? Scale(int percent)
    {
        percent = Math.Clamp(percent, 100, BuildAreaCap);
        if (percent == 100) return null;
        return new ResourceValue { Mul = percent / 100.0, Max = SafeBuildAreaMetres };
    }

    /// <summary>The game's value plus <paramref name="extra"/>, at least <paramref name="atLeast"/>, at most
    /// <paramref name="cap"/>, and never below the game's own value. Null when it changes nothing.</summary>
    private static ResourceValue? Raise(int atLeast, int extra, int cap)
    {
        atLeast = Math.Clamp(atLeast, 0, cap);
        extra = Math.Clamp(extra, 0, cap);
        if (atLeast <= 1 && extra == 0) return null;  // every level already allows at least 1
        return new ResourceValue
        {
            Add = extra == 0 ? null : extra,
            Min = atLeast <= 1 ? null : atLeast,
            Max = cap,
            RaiseOnly = true,
        };
    }

    internal static string Describe(Settings s)
    {
        var parts = new List<string>();
        if (Raise(s.Altars, s.ExtraAltars, CapOf(s)) is not null)
            parts.Add(Words("Flame Altars", s.Altars, s.ExtraAltars, CapOf(s)) +
                      (!s.BeyondSixteen ? "" : s.MergeBases ? " (above 16: one merged base, experimental)" : " (above 16: build-only, experimental)"));
        if (Raise(s.WaterSources, s.ExtraWaterSources, WaterCap) is not null)
            parts.Add(Words("water sources", s.WaterSources, s.ExtraWaterSources, WaterCap));
        if (Scale(s.BuildArea) is not null)
            parts.Add($"build areas at {Math.Clamp(s.BuildArea, 100, BuildAreaCap)}% requested " +
                      $"({BuildAreaAt(GameBuildArea[1], s.BuildArea):0.#} to {BuildAreaAt(GameBuildArea[^1], s.BuildArea):0.#} m, capped at {SafeBuildAreaMetres} m per side)");
        if (ReachPatch(s) is not null)
            parts.Add($"Flame Altars placed up to {Math.Clamp(s.PlaceReach, MinReach, MaxReach)} m from the character (the game's: {MinReach} m)");
        return string.Join("; ", parts);
    }

    private static string Words(string what, int atLeast, int extra, int cap)
    {
        if (Math.Min(atLeast, cap) >= cap) return $"{cap} {what} at every Flame level";
        var rule = extra > 0 ? $"the game's number + {extra}" : "the game's number";
        if (atLeast > 1) rule += $", but at least {atLeast}";
        return $"{what}: {rule} at every Flame level, at most {cap}";
    }
}
