using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using WenJianLu.Core.Data;
using WenJianLu.Core.Encounters;
using WenJianLu.Core.Meta;
using WenJianLu.Core.Persistence;
using WenJianLu.Core.Run;

/// <summary>
/// Pure Control greybox UI for Sprint 5 Temple hub:
/// Currency bar, scrollable 奇经八脉 (Meridians 1–8 + 7/8 Old God Sigil status),
/// and scrollable 藏经阁 / 12-point loadout builder.
/// Strictly one-way presentation over <see cref="MetaSaveData"/> and Core Meta services (zero art generation).
/// </summary>
public partial class TempleGreyboxController : Control
{
    private CardCatalog _starterCards = null!;
    private CardCatalog _mergedCards = null!;
    private CardCatalog _qingChengCards = null!;
    private CardCatalog _commonerCards = null!;
    private EnemyCatalog _act1Enemies = null!;
    private KungFuCatalog _kungFus = null!;
    private EncounterCatalog _act1Encounters = null!;

    private MetaSaveData _meta = new();
    private string _statusMessage = "破庙闭关就绪（纯灰盒模式）。";

    private Label? _currencyLabel;
    private Label? _sigilLabel;
    private Label? _statusLabel;
    private Button? _simulateSettlementButton;
    private VBoxContainer? _meridiansVBox;
    private VBoxContainer? _libraryVBox;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        LoadCatalogs();
        BuildUiHierarchy();
        RefreshView();
    }

    public override void _ExitTree()
    {
        if (_simulateSettlementButton is not null && GodotObject.IsInstanceValid(_simulateSettlementButton))
        {
            _simulateSettlementButton.Pressed -= OnSimulateSettlementPressed;
        }
    }

    /// <summary>
    /// Variant-safe Sprint 5 headless verifier called by TestTempleGreyboxLayout.gd.
    /// Exercises settlement, meridian unlocks, library two-step unlocks, 12-point loadout validation,
    /// and atomic meta_save.json round-trip.
    /// </summary>
    public Godot.Collections.Dictionary RunSprint5TempleDemoAndAssertState()
    {
        var result = new Godot.Collections.Dictionary
        {
            ["ok"] = false,
            ["renTier"] = 0,
            ["chongTier"] = 0,
            ["loadoutPoints"] = 0,
            ["deckSize"] = 0,
            ["sigilRevealed"] = false,
            ["error"] = ""
        };

        string tempDir = Path.Combine(Path.GetTempPath(), "wenjianlu_godot_s5_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDir);
            string metaPath = Path.Combine(tempDir, "meta_save.json");

            _meta = new MetaSaveData();

            // 1. Run a short Act 1 session and settle with high insight
            var run = new RunController(_mergedCards, _qingChengCards, _commonerCards, _act1Enemies, _kungFus, _act1Encounters);
            run.StartNewRun(202605UL, "QINGCHENG", initialInsight: 65);
            IReadOnlyList<string> firstChoices = run.GetSelectableNodeIds();
            if (firstChoices.Count > 0)
            {
                run.SelectMapNode(firstChoices[0]);
                if (run.State.Phase == RunPhase.InCombat)
                {
                    run.RunAutomatedBotCombat();
                }
            }

            TempleSettlementReport report = TempleSettlementService.SettleRun(_meta, run.State);

            // 2. Grant additional currency to test Meridians 1..4 + 5..8 sigil reveal interface
            _meta.Currencies.CombatInsight += 4000;
            _meta.Currencies.MartialScrolls += 100;

            bool m1 = MeridianService.TryUnlockNextTier(_meta, MeridianService.IdRen, out _);
            bool m2 = MeridianService.TryUnlockNextTier(_meta, MeridianService.IdChong, out _);
            bool m3 = MeridianService.TryUnlockNextTier(_meta, MeridianService.IdDu, out _);
            bool m4 = MeridianService.TryUnlockNextTier(_meta, MeridianService.IdDai, out _);
            bool m5 = MeridianService.TryUnlockNextTier(_meta, MeridianService.IdYangQiao, out _);
            bool m6 = MeridianService.TryUnlockNextTier(_meta, MeridianService.IdYinQiao, out _);
            bool m7 = MeridianService.TryUnlockNextTier(_meta, MeridianService.IdYangWei, out _);
            bool m8 = MeridianService.TryUnlockNextTier(_meta, MeridianService.IdYinWei, out _);

            // 3. Two-step unlock + 12-point loadout build
            bool uCard = LibraryLoadoutService.TryUnlockCard(_meta, _mergedCards, "qc_bajian", out _);
            bool uKf = LibraryLoadoutService.TryUnlockKungFu(_meta, _kungFus, "kf_zixia", out _);
            bool uTok = LibraryLoadoutService.TryUnlockToken(_meta, LibraryLoadoutService.TokenQingChengTassel, out _);

            _meta.ActiveLoadout = new ActiveLoadoutConfig
            {
                EquippedKungFuId = "kf_zixia",
                ReplacedCardIds = ["qc_bajian"],
                OriginTokenId = LibraryLoadoutService.TokenQingChengTassel,
            };

            BuiltStartingLoadout built = LibraryLoadoutService.BuildStartingLoadout(
                _meta,
                _meta.ActiveLoadout,
                _starterCards,
                _mergedCards,
                _kungFus,
                budgetOverride: 12);

            // 4. Atomic save & reload verification
            MetaSaveSerializer.SaveToFile(metaPath, _meta);
            SaveLoadOutcome<MetaSaveData> loaded = MetaSaveSerializer.LoadFromFile(metaPath);
            _meta = loaded.Data;

            _statusMessage = $"演示通过：结算感悟+{report.CombatInsightGained}，残卷+{report.MartialScrollsGained}，配装 {built.UsedPoints}/{built.MaxPoints} 点。";
            RefreshView();

            int renTier = _meta.GetMeridianTier(MeridianService.IdRen);
            int chongTier = _meta.GetMeridianTier(MeridianService.IdChong);
            bool sigilRevealed = _meta.SigilReveal.CopperFigureCracked && _meta.SigilReveal.OldGodSigilRevealed;

            result["renTier"] = renTier;
            result["chongTier"] = chongTier;
            result["loadoutPoints"] = built.UsedPoints;
            result["deckSize"] = built.StartingDeck.Count;
            result["sigilRevealed"] = sigilRevealed;

            bool allOk = m1 && m2 && m3 && m4 && m5 && m6 && m7 && m8
                && uCard && uKf && uTok
                && built.StartingDeck.Count == 10
                && built.UsedPoints == 10
                && sigilRevealed
                && !loaded.RecoveredFromBackup;

            result["ok"] = allOk;
            if (!allOk)
            {
                result["error"] = "One or more Sprint 5 Temple demo assertions failed.";
            }

            return result;
        }
        catch (Exception ex)
        {
            result["error"] = $"{ex.GetType().Name}: {ex.Message}";
            return result;
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private void LoadCatalogs()
    {
        _starterCards = JsonDataLoader.LoadCardsFromJson(ReadRequiredJson("res://Data/cards_starter.json"));
        CardCatalog s2 = JsonDataLoader.LoadCardsFromJson(ReadRequiredJson("res://Data/cards_sprint2.json"));
        _qingChengCards = JsonDataLoader.LoadCardsFromJson(ReadRequiredJson("res://Data/cards_qingcheng.json"));
        _commonerCards = JsonDataLoader.LoadCardsFromJson(ReadRequiredJson("res://Data/cards_commoner.json"));
        _mergedCards = JsonDataLoader.MergeCardCatalogs(_starterCards, s2, _qingChengCards, _commonerCards);
        _act1Enemies = JsonDataLoader.LoadEnemiesFromJson(ReadRequiredJson("res://Data/enemies_act1.json"));
        _kungFus = KungFuDataLoader.LoadFromJson(ReadRequiredJson("res://Data/kungfu.json"));
        _act1Encounters = EncounterDataLoader.LoadFromJson(ReadRequiredJson("res://Data/encounters_act1.json"));
    }

    private void BuildUiHierarchy()
    {
        var backdrop = new PanelContainer
        {
            Name = "TempleBackdrop",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 16);
        margin.AddThemeConstantOverride("margin_right", 16);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_bottom", 12);
        backdrop.AddChild(margin);

        var rootVBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        rootVBox.AddThemeConstantOverride("separation", 10);
        margin.AddChild(rootVBox);

        // Top Bar
        var topPanel = new PanelContainer { Name = "TopBarPanel" };
        rootVBox.AddChild(topPanel);

        var topHBox = new HBoxContainer();
        topHBox.AddThemeConstantOverride("separation", 12);
        topPanel.AddChild(topHBox);

        _currencyLabel = new Label
        {
            Name = "CurrencyLabel",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Text = "破庙闭关",
        };
        topHBox.AddChild(_currencyLabel);

        _sigilLabel = new Label
        {
            Name = "SigilLabel",
            Text = "铜人完好",
        };
        topHBox.AddChild(_sigilLabel);

        _simulateSettlementButton = new Button
        {
            Name = "SimulateSettlementButton",
            Text = "模拟局末结算",
        };
        _simulateSettlementButton.Pressed += OnSimulateSettlementPressed;
        topHBox.AddChild(_simulateSettlementButton);

        // Main Split Columns
        var splitHBox = new HBoxContainer
        {
            Name = "ColumnsContainer",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        splitHBox.AddThemeConstantOverride("separation", 12);
        rootVBox.AddChild(splitHBox);

        // Left: Meridians Panel
        var leftPanel = new PanelContainer
        {
            Name = "MeridiansPanel",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        splitHBox.AddChild(leftPanel);

        var leftOuterVBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        leftPanel.AddChild(leftOuterVBox);

        leftOuterVBox.AddChild(new Label { Text = "【奇经八脉】铜人经络养成（1~4脉生效 / 5~8脉与旧日印记接口）" });

        var leftScroll = new ScrollContainer
        {
            Name = "MeridiansScroll",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        leftOuterVBox.AddChild(leftScroll);

        _meridiansVBox = new VBoxContainer
        {
            Name = "MeridiansList",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _meridiansVBox.AddThemeConstantOverride("separation", 6);
        leftScroll.AddChild(_meridiansVBox);

        // Right: Library & Loadout Panel
        var rightPanel = new PanelContainer
        {
            Name = "LibraryPanel",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        splitHBox.AddChild(rightPanel);

        var rightOuterVBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        rightPanel.AddChild(rightOuterVBox);

        rightOuterVBox.AddChild(new Label { Text = "【藏经阁 & 12点悟性配装】两步解锁与起手牌组构建" });

        var rightScroll = new ScrollContainer
        {
            Name = "LibraryScroll",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        rightOuterVBox.AddChild(rightScroll);

        _libraryVBox = new VBoxContainer
        {
            Name = "LibraryList",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _libraryVBox.AddThemeConstantOverride("separation", 6);
        rightScroll.AddChild(_libraryVBox);

        // Bottom Status Bar
        var statusPanel = new PanelContainer { Name = "StatusPanel" };
        rootVBox.AddChild(statusPanel);

        _statusLabel = new Label
        {
            Name = "StatusLabel",
            Text = _statusMessage,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        statusPanel.AddChild(_statusLabel);
    }

    private void RefreshView()
    {
        if (_currencyLabel is null || _sigilLabel is null || _statusLabel is null || _meridiansVBox is null || _libraryVBox is null)
        {
            return;
        }

        MetaRunModifiers mods = MeridianService.ComputeRunModifiers(_meta);
        LoadoutValidationResult loadoutCheck = LibraryLoadoutService.ValidateLoadout(_meta, _meta.ActiveLoadout, _mergedCards, _kungFus);

        _currencyLabel.Text =
            $"实战感悟: {_meta.Currencies.CombatInsight} | 武学残卷: {_meta.Currencies.MartialScrolls} | 初始HP: {mods.BaseMaxHp} | 悟性配装: {loadoutCheck.UsedPoints}/{mods.MaxLoadoutBudget}";

        _sigilLabel.Text = _meta.SigilReveal.OldGodSigilRevealed
            ? "【旧日印记显露】"
            : _meta.SigilReveal.CopperFigureCracked
                ? "【铜人裂纹初现】"
                : "【铜人完好】";

        _statusLabel.Text = _statusMessage;

        ClearChildren(_meridiansVBox);
        foreach (MeridianDefinition meridian in MeridianService.AllMeridians)
        {
            int tier = _meta.GetMeridianTier(meridian.Id);
            bool canUnlock = MeridianService.CanUnlockNextTier(_meta, meridian.Id, out string? reason);
            string nextInfo = tier >= 3
                ? "已圆满 (3/3)"
                : $"下重消耗 {meridian.Tiers[tier].Cost} 感悟：{meridian.Tiers[tier].EffectSummary}";

            var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 8);

            var lbl = new Label
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                Text = $"{meridian.Order}. {meridian.Name} [{tier}/3] - {nextInfo}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            };
            row.AddChild(lbl);

            string capturedId = meridian.Id;
            var btn = new Button
            {
                Text = tier >= 3 ? "圆满" : "打通",
                Disabled = !canUnlock,
                TooltipText = reason ?? "点击消耗实战感悟打通下一重",
            };
            btn.Pressed += () =>
            {
                if (MeridianService.TryUnlockNextTier(_meta, capturedId, out string? err))
                {
                    _statusMessage = $"成功打通「{meridian.Name}」第 {_meta.GetMeridianTier(capturedId)} 重。";
                }
                else
                {
                    _statusMessage = err ?? "无法打通经脉。";
                }
                RefreshView();
            };
            row.AddChild(btn);
            _meridiansVBox.AddChild(row);
        }

        ClearChildren(_libraryVBox);
        _libraryVBox.AddChild(new Label
        {
            Text = $"当前配装校验: {(loadoutCheck.IsValid ? "合法" : "非法")} ({loadoutCheck.UsedPoints}/{loadoutCheck.MaxPoints}) {(loadoutCheck.Error ?? string.Empty)}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        });
        _libraryVBox.AddChild(new Label
        {
            Text = $"已见卡牌: {_meta.Codex.SeenCardIds.Count} | 已解锁卡牌: {_meta.Codex.UnlockedCardIds.Count} | 已见内功: {_meta.Codex.SeenKungFuIds.Count} | 已解锁内功: {_meta.Codex.UnlockedKungFuIds.Count} | 已解锁信物: {_meta.Codex.UnlockedTokenIds.Count}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        });
        _libraryVBox.AddChild(new Label
        {
            Text = $"当前携带内功: {_meta.ActiveLoadout.EquippedKungFuId ?? LibraryLoadoutService.DefaultStarterKungFuId} | 替换卡牌: [{string.Join(", ", _meta.ActiveLoadout.ReplacedCardIds)}] | 信物: {_meta.ActiveLoadout.OriginTokenId ?? "无"}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        });
    }

    private void OnSimulateSettlementPressed()
    {
        var run = new RunController(_mergedCards, _qingChengCards, _commonerCards, _act1Enemies, _kungFus, _act1Encounters);
        run.StartNewRun(202605UL, "QINGCHENG", initialInsight: 65);
        TempleSettlementReport report = TempleSettlementService.SettleRun(_meta, run.State);
        _statusMessage = $"模拟破庙结算完成：感悟 +{report.CombatInsightGained}，残卷 +{report.MartialScrollsGained}。";
        RefreshView();
    }

    private static void ClearChildren(Node container)
    {
        foreach (Node child in container.GetChildren())
        {
            container.RemoveChild(child);
            child.QueueFree();
        }
    }

    private static string ReadRequiredJson(string resPath)
    {
        using Godot.FileAccess? file = Godot.FileAccess.Open(resPath, Godot.FileAccess.ModeFlags.Read);
        if (file is null)
        {
            throw new FileNotFoundException($"Missing Godot resource: {resPath}");
        }
        return file.GetAsText();
    }
}
