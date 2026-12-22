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
/// Pure Control greybox UI for Sprint 5/5B Temple hub:
/// Currency bar, scrollable 奇经八脉 (Meridians 1–8 + 7/8 Old God Sigil status),
/// interactive 藏经阁 two-step unlock, interactive 12-point loadout editor, and New Run / Resume Run entry points.
/// Zero image/art generation.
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
    private bool _hasSavedRun;
    private Action? _onSaveMeta;
    private Action? _onStartNewRun;
    private Action? _onResumeSavedRun;
    private string _statusMessage = "破庙闭关就绪（纯灰盒模式）。";

    private TextureRect? _templeBackground;
    private TutorialOverlayControl? _tutorialOverlay;
    private Label? _currencyLabel;
    private Label? _sigilLabel;
    private Label? _statusLabel;
    private Button? _simulateSettlementButton;
    private Button? _saveMetaButton;
    private Button? _startRunButton;
    private Button? _resumeRunButton;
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
            _simulateSettlementButton.Pressed -= OnSimulateSettlementPressed;
        if (_saveMetaButton is not null && GodotObject.IsInstanceValid(_saveMetaButton))
            _saveMetaButton.Pressed -= OnSaveMetaPressed;
        if (_startRunButton is not null && GodotObject.IsInstanceValid(_startRunButton))
            _startRunButton.Pressed -= OnStartRunPressed;
        if (_resumeRunButton is not null && GodotObject.IsInstanceValid(_resumeRunButton))
            _resumeRunButton.Pressed -= OnResumeRunPressed;
    }

    public void BindMetaAndCallbacks(
        MetaSaveData meta,
        bool hasSavedRun,
        Action? onSaveMeta,
        Action? onStartNewRun,
        Action? onResumeSavedRun,
        string? bannerMessage = null)
    {
        _meta = meta ?? throw new ArgumentNullException(nameof(meta));
        _hasSavedRun = hasSavedRun;
        _onSaveMeta = onSaveMeta;
        _onStartNewRun = onStartNewRun;
        _onResumeSavedRun = onResumeSavedRun;
        if (!string.IsNullOrWhiteSpace(bannerMessage))
        {
            _statusMessage = bannerMessage;
        }
        RefreshView();
    }

    /// <summary>Variant-safe Sprint 5 headless verifier called by TestTempleGreyboxLayout.gd.</summary>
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
        _templeBackground = new TextureRect
        {
            Name = "TempleBackground",
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            Texture = ArtAssetRegistry.GetBackgroundTexture("bg_temple_hub"),
            Material = ArtAssetRegistry.CreateDualStateMaterial(0f, false),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _templeBackground.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_templeBackground);

        var backdrop = new Control { Name = "TempleBackdrop" };
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        var margin = new MarginContainer();
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_top", 10);
        margin.AddThemeConstantOverride("margin_bottom", 10);
        backdrop.AddChild(margin);

        var rootVBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        rootVBox.AddThemeConstantOverride("separation", 8);
        margin.AddChild(rootVBox);

        // Top Bar
        var topPanel = new PanelContainer { Name = "TopBarPanel" };
        rootVBox.AddChild(topPanel);

        var topHBox = new HBoxContainer();
        topHBox.AddThemeConstantOverride("separation", 8);
        topPanel.AddChild(topHBox);

        _currencyLabel = new Label
        {
            Name = "CurrencyLabel",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            Text = "破庙闭关",
        };
        topHBox.AddChild(_currencyLabel);

        _sigilLabel = new Label { Name = "SigilLabel", Text = "铜人完好" };
        topHBox.AddChild(_sigilLabel);

        _saveMetaButton = new Button { Name = "SaveMetaButton", Text = "保存" };
        _saveMetaButton.Pressed += OnSaveMetaPressed;
        topHBox.AddChild(_saveMetaButton);

        _resumeRunButton = new Button { Name = "ResumeRunButton", Text = "继续征程", Disabled = true };
        _resumeRunButton.Pressed += OnResumeRunPressed;
        topHBox.AddChild(_resumeRunButton);

        _startRunButton = new Button { Name = "StartRunButton", Text = "下山讨薪" };
        _startRunButton.Pressed += OnStartRunPressed;
        topHBox.AddChild(_startRunButton);

        _simulateSettlementButton = new Button { Name = "SimulateSettlementButton", Text = "模拟结算" };
        _simulateSettlementButton.Pressed += OnSimulateSettlementPressed;
        topHBox.AddChild(_simulateSettlementButton);

        var helpBtn = new Button { Name = "TempleHelpButton", Text = "指引[?]" };
        helpBtn.Pressed += () => _tutorialOverlay?.OpenAtStep(0);
        topHBox.AddChild(helpBtn);

        // Main Split Columns
        var splitHBox = new HBoxContainer
        {
            Name = "ColumnsContainer",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        splitHBox.AddThemeConstantOverride("separation", 10);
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
        leftOuterVBox.AddChild(new Label { Text = "【奇经八脉】铜人经络养成（1~4脉局内生效 / 5~8脉与旧日印记）" });

        var leftScroll = new ScrollContainer
        {
            Name = "MeridiansScroll",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        leftOuterVBox.AddChild(leftScroll);

        _meridiansVBox = new VBoxContainer { Name = "MeridiansList", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _meridiansVBox.AddThemeConstantOverride("separation", 6);
        leftScroll.AddChild(_meridiansVBox);

        // Right: Interactive Library & 12-Point Loadout Panel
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
        rightOuterVBox.AddChild(new Label { Text = "【藏经阁图鉴解锁 & 12点悟性配装】" });

        var rightScroll = new ScrollContainer
        {
            Name = "LibraryScroll",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        rightOuterVBox.AddChild(rightScroll);

        _libraryVBox = new VBoxContainer { Name = "LibraryList", SizeFlagsHorizontal = SizeFlags.ExpandFill };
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

        _tutorialOverlay = new TutorialOverlayControl { Name = "TempleTutorialOverlay" };
        AddChild(_tutorialOverlay);
    }

    private void RefreshView()
    {
        if (_currencyLabel is null || _sigilLabel is null || _statusLabel is null || _meridiansVBox is null || _libraryVBox is null)
            return;

        MetaRunModifiers mods = MeridianService.ComputeRunModifiers(_meta);
        LoadoutValidationResult loadoutCheck = LibraryLoadoutService.ValidateLoadout(_meta, _meta.ActiveLoadout, _mergedCards, _kungFus);

        _currencyLabel.Text =
            $"感悟:{_meta.Currencies.CombatInsight} | 残卷:{_meta.Currencies.MartialScrolls} | HP:{mods.BaseMaxHp} | 悟性:{loadoutCheck.UsedPoints}/{mods.MaxLoadoutBudget}";

        _sigilLabel.Text = _meta.SigilReveal.OldGodSigilRevealed
            ? "【旧日印记显露】"
            : _meta.SigilReveal.CopperFigureCracked
                ? "【铜人裂纹初现】"
                : "【铜人完好】";

        float sigilMut = _meta.SigilReveal.OldGodSigilRevealed ? 0.9f : _meta.SigilReveal.CopperFigureCracked ? 0.45f : 0f;
        ArtAssetRegistry.UpdateDualStateMaterial(_templeBackground?.Material, sigilMut, false);

        if (_resumeRunButton is not null) _resumeRunButton.Disabled = !_hasSavedRun || _onResumeSavedRun is null;
        if (_startRunButton is not null) _startRunButton.Disabled = !loadoutCheck.IsValid || _onStartNewRun is null;
        if (_saveMetaButton is not null) _saveMetaButton.Disabled = _onSaveMeta is null;

        _statusLabel.Text = _statusMessage;

        // Meridians List
        ClearChildren(_meridiansVBox);
        foreach (MeridianDefinition meridian in MeridianService.AllMeridians)
        {
            int tier = _meta.GetMeridianTier(meridian.Id);
            bool canUnlock = MeridianService.CanUnlockNextTier(_meta, meridian.Id, out string? reason);
            string nextInfo = tier >= 3
                ? "已圆满 (3/3)"
                : $"下重 {meridian.Tiers[tier].Cost} 感悟：{meridian.Tiers[tier].EffectSummary}";

            var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 6);
            row.AddChild(new Label
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                Text = $"{meridian.Order}. {meridian.Name} [{tier}/3] - {nextInfo}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            });

            string capturedId = meridian.Id;
            var btn = new Button
            {
                Text = tier >= 3 ? "圆满" : "打通",
                Disabled = !canUnlock,
                TooltipText = reason ?? "消耗实战感悟打通下一重",
            };
            btn.Pressed += () =>
            {
                if (MeridianService.TryUnlockNextTier(_meta, capturedId, out string? err))
                {
                    _statusMessage = $"成功打通「{meridian.Name}」第 {_meta.GetMeridianTier(capturedId)} 重。";
                    _onSaveMeta?.Invoke();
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

        // Interactive Library Unlock + 12-Point Loadout Builder
        ClearChildren(_libraryVBox);
        _libraryVBox.AddChild(new Label
        {
            Text = $"当前配装校验: {(loadoutCheck.IsValid ? "✓ 合法" : "✗ 非法")} ({loadoutCheck.UsedPoints}/{loadoutCheck.MaxPoints} 点) {loadoutCheck.Error ?? string.Empty}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        });

        // 1. Origin Tokens (unlock & equip)
        _libraryVBox.AddChild(new Label { Text = "— 门派信物（15 残卷解锁 / 2 悟性点）—" });
        foreach (OriginTokenDefinition token in LibraryLoadoutService.AllOriginTokens)
        {
            bool unlocked = _meta.Codex.UnlockedTokenIds.Contains(token.Id);
            bool equipped = string.Equals(_meta.ActiveLoadout.OriginTokenId, token.Id, StringComparison.Ordinal);
            string tokId = token.Id;

            var btn = new Button
            {
                Text = !unlocked
                    ? $"解锁信物：{token.Name} ({token.UnlockScrollCost}残卷) — {token.Description}"
                    : equipped
                        ? $"✓ 已佩戴信物：{token.Name}（点击卸下）"
                        : $"佩戴信物：{token.Name} (2点)",
                Disabled = !unlocked && _meta.Currencies.MartialScrolls < token.UnlockScrollCost,
            };
            btn.Pressed += () =>
            {
                if (!unlocked)
                {
                    _statusMessage = LibraryLoadoutService.TryUnlockToken(_meta, tokId, out string? err)
                        ? $"已解锁信物「{token.Name}」。"
                        : err ?? "解锁失败。";
                }
                else
                {
                    _meta.ActiveLoadout.OriginTokenId = equipped ? null : tokId;
                    _statusMessage = equipped ? $"已卸下信物「{token.Name}」。" : $"已佩戴信物「{token.Name}」。";
                }
                _onSaveMeta?.Invoke();
                RefreshView();
            };
            _libraryVBox.AddChild(btn);
        }

        // 2. Seen & Unlocked KungFus
        _libraryVBox.AddChild(new Label { Text = "— 藏经阁内功（已见方可残卷解锁；蓝 3 点 / 紫 6 点）—" });
        var eligibleKfs = _kungFus.Kungfus
            .Where(k => !string.Equals(k.Rarity, "LEGENDARY", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(k.Rarity, "BASIC", StringComparison.OrdinalIgnoreCase)
                && (_meta.Codex.SeenKungFuIds.Contains(k.Id) || _meta.Codex.UnlockedKungFuIds.Contains(k.Id)))
            .ToArray();

        if (eligibleKfs.Length == 0)
        {
            _libraryVBox.AddChild(new Label { Text = "（尚未在局内见过可解锁内功，先下山一战或点模拟结算）" });
        }
        foreach (KungFuDefinition kf in eligibleKfs)
        {
            bool unlocked = _meta.Codex.UnlockedKungFuIds.Contains(kf.Id);
            bool equipped = string.Equals(_meta.ActiveLoadout.EquippedKungFuId, kf.Id, StringComparison.Ordinal);
            int scrollCost = LibraryLoadoutService.GetKungFuUnlockScrollCost(kf);
            int ptCost = string.Equals(kf.Rarity, "EPIC", StringComparison.OrdinalIgnoreCase) ? 6 : 3;
            string kfId = kf.Id;

            var btn = new Button
            {
                Text = !unlocked
                    ? $"解锁内功：{kf.Normal.Name} ({kf.Rarity} · {scrollCost}残卷)"
                    : equipped
                        ? $"✓ 已装备主修：{kf.Normal.Name} ({ptCost}点，点击改回基础吐纳)"
                        : $"装备主修：{kf.Normal.Name} ({ptCost}点)",
                Disabled = !unlocked && _meta.Currencies.MartialScrolls < scrollCost,
            };
            btn.Pressed += () =>
            {
                if (!unlocked)
                {
                    _statusMessage = LibraryLoadoutService.TryUnlockKungFu(_meta, _kungFus, kfId, out string? err)
                        ? $"已解锁内功「{kf.Normal.Name}」。"
                        : err ?? "解锁失败。";
                }
                else
                {
                    _meta.ActiveLoadout.EquippedKungFuId = equipped ? null : kfId;
                    _statusMessage = equipped ? "已恢复默认吐纳。" : $"已选择初始内功「{kf.Normal.Name}」。";
                }
                _onSaveMeta?.Invoke();
                RefreshView();
            };
            _libraryVBox.AddChild(btn);
        }

        // 3. Base Card Removal (0..7)
        bool hasRemoval = _meta.ActiveLoadout.RemovedBaseSlotIndex.HasValue;
        var rmBaseBtn = new Button
        {
            Text = hasRemoval
                ? $"✓ 已移除基础槽 #{_meta.ActiveLoadout.RemovedBaseSlotIndex}（3点，点击恢复）"
                : "精简起手：移除 1 张基础拳脚牌（槽0，3悟性点）",
        };
        rmBaseBtn.Pressed += () =>
        {
            _meta.ActiveLoadout.RemovedBaseSlotIndex = hasRemoval ? null : 0;
            _onSaveMeta?.Invoke();
            RefreshView();
        };
        _libraryVBox.AddChild(rmBaseBtn);

        // 4. Seen & Unlocked Cards (up to 12 shown cleanly)
        _libraryVBox.AddChild(new Label { Text = "— 藏经阁招式牌（普通 3残卷/2点，稀有 8残卷/4点）—" });
        var eligibleCards = _mergedCards.CardsById.Values
            .Where(c => !c.CanSlotAsUltimate && !c.IsPollution
                && !string.Equals(c.Rarity, "BASIC", StringComparison.OrdinalIgnoreCase)
                && (_meta.Codex.SeenCardIds.Contains(c.Id) || _meta.Codex.UnlockedCardIds.Contains(c.Id)))
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .Take(12)
            .ToArray();

        if (eligibleCards.Length == 0)
        {
            _libraryVBox.AddChild(new Label { Text = "（尚未在局内见过招式牌）" });
        }
        foreach (CardDefinition card in eligibleCards)
        {
            bool unlocked = _meta.Codex.UnlockedCardIds.Contains(card.Id);
            bool inLoadout = _meta.ActiveLoadout.ReplacedCardIds.Contains(card.Id);
            int scrollCost = LibraryLoadoutService.GetCardUnlockScrollCost(card);
            int ptCost = string.Equals(card.Rarity, "RARE", StringComparison.OrdinalIgnoreCase) ? 4 : 2;
            string cid = card.Id;

            var btn = new Button
            {
                Text = !unlocked
                    ? $"解锁招式：{card.NormalState.Name} ({card.Rarity} · {scrollCost}残卷)"
                    : inLoadout
                        ? $"✓ 已编入配装：{card.NormalState.Name} ({ptCost}点，点击移出)"
                        : $"编入配装：{card.NormalState.Name} ({card.ComboRole} · {ptCost}点)",
                Disabled = !unlocked && _meta.Currencies.MartialScrolls < scrollCost,
            };
            btn.Pressed += () =>
            {
                if (!unlocked)
                {
                    _statusMessage = LibraryLoadoutService.TryUnlockCard(_meta, _mergedCards, cid, out string? err)
                        ? $"已解锁招式「{card.NormalState.Name}」。"
                        : err ?? "解锁失败。";
                }
                else
                {
                    if (inLoadout) _meta.ActiveLoadout.ReplacedCardIds.Remove(cid);
                    else _meta.ActiveLoadout.ReplacedCardIds.Add(cid);
                }
                _onSaveMeta?.Invoke();
                RefreshView();
            };
            _libraryVBox.AddChild(btn);
        }
    }

    private void OnSaveMetaPressed()
    {
        _onSaveMeta?.Invoke();
        _statusMessage = "已原子保存 meta_save.json。";
        RefreshView();
    }

    private void OnStartRunPressed() => _onStartNewRun?.Invoke();
    private void OnResumeRunPressed() => _onResumeSavedRun?.Invoke();

    private void OnSimulateSettlementPressed()
    {
        var run = new RunController(_mergedCards, _qingChengCards, _commonerCards, _act1Enemies, _kungFus, _act1Encounters);
        run.StartNewRun(202605UL, "QINGCHENG", initialInsight: 65);
        TempleSettlementReport report = TempleSettlementService.SettleRun(_meta, run.State);
        _statusMessage = $"模拟破庙结算完成：感悟 +{report.CombatInsightGained}，残卷 +{report.MartialScrollsGained}。";
        _onSaveMeta?.Invoke();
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
