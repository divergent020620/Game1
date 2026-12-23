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
/// Temple hub UI: opens with the rainy-night IOU prologue ("油纸包与三张欠条") for a brand-new player
/// with zero spoilers and zero developer debug controls, while keeping full Meridians (1-8) and
/// interactive 12-point Library loadout accessible on demand and after returning from runs.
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
    private bool _isExternallyBound;
    private bool _showProloguePanel;
    private Action? _onSaveMeta;
    private Action? _onStartNewRun;
    private Action? _onStartBorrowedRun;
    private Action? _onResumeSavedRun;
    private string _statusMessage = "雨夜破庙，案头压着三张皱巴巴的工钱欠条。";

    private TextureRect? _templeBackground;
    private TutorialOverlayControl? _tutorialOverlay;
    private Label? _currencyLabel;
    private Label? _sigilLabel;
    private Label? _statusLabel;
    private Button? _toggleViewButton;
    private Button? _simulateSettlementButton;
    private Button? _debugGrantCurrencyButton;
    private Label? _debugModeTag;
    private Button? _saveMetaButton;
    private Button? _startBorrowedRunButton;
    private Button? _startRunButton;
    private Button? _resumeRunButton;

    private Control? _prologueContainer;
    private Control? _hubColumnsContainer;
    private VBoxContainer? _meridiansVBox;
    private VBoxContainer? _libraryVBox;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        LoadCatalogs();
        BuildUiHierarchy();
        GameDebugMode.Changed += OnDebugModeChanged;
        RefreshView();
    }

    public override void _ExitTree()
    {
        GameDebugMode.Changed -= OnDebugModeChanged;
        if (_simulateSettlementButton is not null && GodotObject.IsInstanceValid(_simulateSettlementButton))
            _simulateSettlementButton.Pressed -= OnSimulateSettlementPressed;
        if (_debugGrantCurrencyButton is not null && GodotObject.IsInstanceValid(_debugGrantCurrencyButton))
            _debugGrantCurrencyButton.Pressed -= OnDebugGrantCurrencyPressed;
        if (_saveMetaButton is not null && GodotObject.IsInstanceValid(_saveMetaButton))
            _saveMetaButton.Pressed -= OnSaveMetaPressed;
        if (_startBorrowedRunButton is not null && GodotObject.IsInstanceValid(_startBorrowedRunButton))
            _startBorrowedRunButton.Pressed -= OnStartBorrowedRunPressed;
        if (_startRunButton is not null && GodotObject.IsInstanceValid(_startRunButton))
            _startRunButton.Pressed -= OnStartRunPressed;
        if (_resumeRunButton is not null && GodotObject.IsInstanceValid(_resumeRunButton))
            _resumeRunButton.Pressed -= OnResumeRunPressed;
        if (_toggleViewButton is not null && GodotObject.IsInstanceValid(_toggleViewButton))
            _toggleViewButton.Pressed -= OnToggleViewPressed;
    }

    public void BindMetaAndCallbacks(
        MetaSaveData meta,
        bool hasSavedRun,
        Action? onSaveMeta,
        Action? onStartNewRun,
        Action? onResumeSavedRun,
        string? bannerMessage = null,
        Action? onStartNewRunWithBorrowedTools = null)
    {
        _meta = meta ?? throw new ArgumentNullException(nameof(meta));
        _hasSavedRun = hasSavedRun;
        _isExternallyBound = true;
        _onSaveMeta = onSaveMeta;
        _onStartNewRun = onStartNewRun;
        _onStartBorrowedRun = onStartNewRunWithBorrowedTools ?? onStartNewRun;
        _onResumeSavedRun = onResumeSavedRun;
        if (!string.IsNullOrWhiteSpace(bannerMessage))
        {
            _statusMessage = bannerMessage;
        }

        bool isBrandNewPlayer = _meta.NarrativeFlags.CompletedRuns == 0
            && !_hasSavedRun
            && _meta.Currencies.CombatInsight == 0
            && _meta.Currencies.MartialScrolls == 0;
        _showProloguePanel = isBrandNewPlayer;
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
            _showProloguePanel = false;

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

            _statusMessage = $"破庙闭关就绪：结算感悟+{report.CombatInsightGained}，残卷+{report.MartialScrollsGained}，配装 {built.UsedPoints}/{built.MaxPoints} 点。";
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

        var darkTint = new ColorRect
        {
            Color = new Color(0.05f, 0.045f, 0.04f, 0.52f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        darkTint.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(darkTint);

        var backdrop = new Control { Name = "TempleBackdrop" };
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        var margin = new MarginContainer();
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 16);
        margin.AddThemeConstantOverride("margin_right", 16);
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
        topPanel.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateHudBarStyle(false));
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
            Text = "山脚破庙",
        };
        _currencyLabel.AddThemeFontSizeOverride("font_size", 13);
        _currencyLabel.AddThemeColorOverride("font_color", new Color("f4ece0"));
        topHBox.AddChild(_currencyLabel);

        _sigilLabel = new Label { Name = "SigilLabel", Text = "", Visible = false };
        _sigilLabel.AddThemeFontSizeOverride("font_size", 12);
        topHBox.AddChild(_sigilLabel);

        _toggleViewButton = new Button { Name = "ToggleTempleViewButton", Text = "铜人与藏经阁" };
        GreyboxThemeFactory.ApplyDarkInkButton(_toggleViewButton);
        _toggleViewButton.Pressed += OnToggleViewPressed;
        topHBox.AddChild(_toggleViewButton);

        _saveMetaButton = new Button { Name = "SaveMetaButton", Text = "存盘" };
        GreyboxThemeFactory.ApplyDarkInkButton(_saveMetaButton);
        _saveMetaButton.Pressed += OnSaveMetaPressed;
        topHBox.AddChild(_saveMetaButton);

        _resumeRunButton = new Button { Name = "ResumeRunButton", Text = "继续上山", Visible = false };
        GreyboxThemeFactory.ApplyDarkInkButton(_resumeRunButton, accentCrimson: true);
        _resumeRunButton.Pressed += OnResumeRunPressed;
        topHBox.AddChild(_resumeRunButton);

        _startBorrowedRunButton = new Button { Name = "StartBorrowedRunButton", Text = "带上家伙事·上山" };
        GreyboxThemeFactory.ApplyDarkInkButton(_startBorrowedRunButton, accentCrimson: true);
        _startBorrowedRunButton.Pressed += OnStartBorrowedRunPressed;
        topHBox.AddChild(_startBorrowedRunButton);

        _startRunButton = new Button { Name = "StartRunButton", Text = "按配装·下山讨薪" };
        GreyboxThemeFactory.ApplyDarkInkButton(_startRunButton);
        _startRunButton.Pressed += OnStartRunPressed;
        topHBox.AddChild(_startRunButton);

        // Developer Debug Mode tools (hidden in clean Player Mode; toggle with F12 or --dev)
        _debugModeTag = new Label { Name = "TempleDebugModeTag", Text = "[开发模式·F12退]", Visible = false };
        _debugModeTag.AddThemeFontSizeOverride("font_size", 11);
        _debugModeTag.AddThemeColorOverride("font_color", new Color("f0a848"));
        topHBox.AddChild(_debugModeTag);

        _debugGrantCurrencyButton = new Button { Name = "DebugGrantCurrencyButton", Text = "+感悟/残卷", Visible = false };
        GreyboxThemeFactory.ApplyDarkInkButton(_debugGrantCurrencyButton);
        _debugGrantCurrencyButton.Pressed += OnDebugGrantCurrencyPressed;
        topHBox.AddChild(_debugGrantCurrencyButton);

        _simulateSettlementButton = new Button { Name = "SimulateSettlementButton", Text = "模拟结算" };
        GreyboxThemeFactory.ApplyDarkInkButton(_simulateSettlementButton);
        _simulateSettlementButton.Pressed += OnSimulateSettlementPressed;
        topHBox.AddChild(_simulateSettlementButton);

        var helpBtn = new Button { Name = "TempleHelpButton", Text = "指引[?]" };
        GreyboxThemeFactory.ApplyDarkInkButton(helpBtn);
        helpBtn.Pressed += () => _tutorialOverlay?.OpenAtStep(0);
        topHBox.AddChild(helpBtn);

        // A) Atmospheric Rainy-Night IOU Prologue Panel (for brand-new player or via "看欠条")
        _prologueContainer = BuildProloguePanel();
        rootVBox.AddChild(_prologueContainer);

        // B) Main Split Columns (Meridians + Library Loadout)
        var splitHBox = new HBoxContainer
        {
            Name = "ColumnsContainer",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        splitHBox.AddThemeConstantOverride("separation", 10);
        rootVBox.AddChild(splitHBox);
        _hubColumnsContainer = splitHBox;

        // Left: Meridians Panel
        var leftPanel = new PanelContainer
        {
            Name = "MeridiansPanel",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        leftPanel.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreatePanelStyle(false));
        splitHBox.AddChild(leftPanel);

        var leftOuterVBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        leftOuterVBox.AddThemeConstantOverride("separation", 6);
        leftPanel.AddChild(leftOuterVBox);
        var leftHdr = new Label { Text = "【破庙铜人 · 奇经八脉】以实战感悟打通经络" };
        leftHdr.AddThemeFontSizeOverride("font_size", 14);
        leftHdr.AddThemeColorOverride("font_color", GreyboxThemeFactory.GoldFlameAccent);
        leftOuterVBox.AddChild(leftHdr);

        var leftScroll = new ScrollContainer
        {
            Name = "MeridiansScroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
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
        rightPanel.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreatePanelStyle(false));
        splitHBox.AddChild(rightPanel);

        var rightOuterVBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        rightOuterVBox.AddThemeConstantOverride("separation", 6);
        rightPanel.AddChild(rightOuterVBox);
        var rightHdr = new Label { Text = "【藏经阁图鉴 & 悟性配装】残卷解锁 · 自由携招上山" };
        rightHdr.AddThemeFontSizeOverride("font_size", 14);
        rightHdr.AddThemeColorOverride("font_color", GreyboxThemeFactory.GoldFlameAccent);
        rightOuterVBox.AddChild(rightHdr);

        var rightScroll = new ScrollContainer
        {
            Name = "LibraryScroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        rightOuterVBox.AddChild(rightScroll);

        _libraryVBox = new VBoxContainer { Name = "LibraryList", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _libraryVBox.AddThemeConstantOverride("separation", 6);
        rightScroll.AddChild(_libraryVBox);

        // Bottom Status Bar
        var statusPanel = new PanelContainer { Name = "StatusPanel" };
        statusPanel.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateHudBarStyle(false));
        rootVBox.AddChild(statusPanel);

        _statusLabel = new Label
        {
            Name = "StatusLabel",
            Text = _statusMessage,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        _statusLabel.AddThemeFontSizeOverride("font_size", 13);
        _statusLabel.AddThemeColorOverride("font_color", new Color("ebe3d5"));
        statusPanel.AddChild(_statusLabel);

        _tutorialOverlay = new TutorialOverlayControl { Name = "TempleTutorialOverlay" };
        AddChild(_tutorialOverlay);
    }

    private Control BuildProloguePanel()
    {
        var center = new CenterContainer
        {
            Name = "PrologueCenter",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            Visible = false
        };

        var card = new PanelContainer { CustomMinimumSize = new Vector2(720, 400) };
        card.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreatePanelStyle(isCorruptedTier: false, highlighted: true));
        center.AddChild(card);

        var pad = new MarginContainer();
        pad.AddThemeConstantOverride("margin_left", 28);
        pad.AddThemeConstantOverride("margin_right", 28);
        pad.AddThemeConstantOverride("margin_top", 22);
        pad.AddThemeConstantOverride("margin_bottom", 22);
        card.AddChild(pad);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 14);
        pad.AddChild(vbox);

        var title = new Label
        {
            Text = "《问剑录》 · 雨夜破庙",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        title.AddThemeFontSizeOverride("font_size", 22);
        title.AddThemeColorOverride("font_color", GreyboxThemeFactory.GoldFlameAccent);
        vbox.AddChild(title);

        var rainNote = new Label
        {
            Text = "漏雨顺着破瓦砸在油纸包上，晕开了欠条落款的「讫」字——你用袖口抹开墨迹，朱红印泥底下赫然露出「未付」二字。旁边蓝布压着半块早就硬得能钉钉子的饼。",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        rainNote.AddThemeFontSizeOverride("font_size", 14);
        rainNote.AddThemeColorOverride("font_color", new Color("e8dfd0"));
        vbox.AddChild(rainNote);

        // IOU slip plaque
        var iouPlaque = new PanelContainer();
        iouPlaque.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateRulesPlaqueStyle());
        vbox.AddChild(iouPlaque);

        var iouPad = new MarginContainer();
        iouPad.AddThemeConstantOverride("margin_left", 18);
        iouPad.AddThemeConstantOverride("margin_right", 18);
        iouPad.AddThemeConstantOverride("margin_top", 12);
        iouPad.AddThemeConstantOverride("margin_bottom", 12);
        iouPlaque.AddChild(iouPad);

        var iouVBox = new VBoxContainer();
        iouVBox.AddThemeConstantOverride("separation", 6);
        iouPad.AddChild(iouVBox);

        var iouLine = new Label
        {
            Text = "【欠条】 三月十五 · 青城西院 · 劈柴四十担，补瓦 · 欠工钱八百文（未付）",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        iouLine.AddThemeFontSizeOverride("font_size", 15);
        iouLine.AddThemeColorOverride("font_color", new Color("f4c469"));
        iouVBox.AddChild(iouLine);

        var iouSub = new Label
        {
            Text = "「王哥说，讨到钱就来分这半张饼。」\n另外两张欠条折在后面，合计三两四钱。王哥上个月进山后，至今没回来。",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        iouSub.AddThemeFontSizeOverride("font_size", 13);
        iouSub.AddThemeColorOverride("font_color", new Color("d6cbb8"));
        iouVBox.AddChild(iouSub);

        var tipLbl = new Label
        {
            Text = "把欠条塞进怀里，拎起扁担和柴刀。青城山门就在前头——先找知客道人把账对明白。",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        tipLbl.AddThemeFontSizeOverride("font_size", 13);
        tipLbl.AddThemeColorOverride("font_color", new Color("b8ae9e"));
        vbox.AddChild(tipLbl);

        var btnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        btnRow.AddThemeConstantOverride("separation", 14);
        vbox.AddChild(btnRow);

        var borrowGoBtn = new Button
        {
            Name = "PrologueBorrowGoButton",
            Text = "带上家伙事 · 去青城山门（推荐）",
            CustomMinimumSize = new Vector2(270, 42),
            TooltipText = "本局临时借用《敲门催债》《扁担横扫》《结清零头》三张讨薪家伙事（替换3张粗浅拳脚），立即体验三段连招与核账穿甲。"
        };
        GreyboxThemeFactory.ApplyDarkInkButton(borrowGoBtn, accentCrimson: true);
        borrowGoBtn.Pressed += OnStartBorrowedRunPressed;
        btnRow.AddChild(borrowGoBtn);

        var plainGoBtn = new Button
        {
            Name = "ProloguePlainGoButton",
            Text = "照旧白手出门",
            CustomMinimumSize = new Vector2(160, 42),
            TooltipText = "仅携十张白板拳脚与当前藏经阁配装上山。"
        };
        GreyboxThemeFactory.ApplyDarkInkButton(plainGoBtn);
        plainGoBtn.Pressed += OnStartRunPressed;
        btnRow.AddChild(plainGoBtn);

        var openHubBtn = new Button
        {
            Name = "PrologueOpenHubButton",
            Text = "查看铜人与藏经阁",
            CustomMinimumSize = new Vector2(160, 42)
        };
        GreyboxThemeFactory.ApplyDarkInkButton(openHubBtn);
        openHubBtn.Pressed += OnToggleViewPressed;
        btnRow.AddChild(openHubBtn);

        return center;
    }

    private void RefreshView()
    {
        if (_currencyLabel is null || _sigilLabel is null || _statusLabel is null || _meridiansVBox is null || _libraryVBox is null)
            return;

        MetaRunModifiers mods = MeridianService.ComputeRunModifiers(_meta);
        LoadoutValidationResult loadoutCheck = LibraryLoadoutService.ValidateLoadout(_meta, _meta.ActiveLoadout, _mergedCards, _kungFus);

        bool hasProgression = _meta.NarrativeFlags.CompletedRuns > 0
            || _meta.Currencies.CombatInsight > 0
            || _meta.Currencies.MartialScrolls > 0;

        _currencyLabel.Text = hasProgression
            ? $"山脚破庙   感悟 {_meta.Currencies.CombatInsight}   残卷 {_meta.Currencies.MartialScrolls}   初始气血 {mods.BaseMaxHp}   悟性配装 {loadoutCheck.UsedPoints}/{mods.MaxLoadoutBudget}"
            : "山脚破庙 · 三张欠条合计三两四钱";

        // Never spoil OldGodSigil on a brand-new profile before any run or crack has happened
        bool showSigil = _meta.SigilReveal.OldGodSigilRevealed || _meta.SigilReveal.CopperFigureCracked;
        _sigilLabel.Visible = showSigil;
        if (showSigil)
        {
            _sigilLabel.Text = _meta.SigilReveal.OldGodSigilRevealed ? "〔铜人裂隙 · 旧印显露〕" : "〔铜人初现裂纹〕";
            _sigilLabel.AddThemeColorOverride("font_color", _meta.SigilReveal.OldGodSigilRevealed ? GreyboxThemeFactory.CrimsonFlameAccent : GreyboxThemeFactory.GoldFlameAccent);
        }

        float sigilMut = _meta.SigilReveal.OldGodSigilRevealed ? 0.85f : _meta.SigilReveal.CopperFigureCracked ? 0.40f : 0f;
        ArtAssetRegistry.UpdateDualStateMaterial(_templeBackground?.Material, sigilMut, false);

        bool showDebugTools = !_isExternallyBound || GameDebugMode.IsEnabled;
        if (_debugModeTag is not null) _debugModeTag.Visible = _isExternallyBound && GameDebugMode.IsEnabled;
        if (_debugGrantCurrencyButton is not null) _debugGrantCurrencyButton.Visible = _isExternallyBound && GameDebugMode.IsEnabled;
        if (_simulateSettlementButton is not null) _simulateSettlementButton.Visible = showDebugTools;
        if (_resumeRunButton is not null)
        {
            _resumeRunButton.Visible = _hasSavedRun && _onResumeSavedRun is not null;
            _resumeRunButton.Disabled = !_hasSavedRun || _onResumeSavedRun is null;
        }
        if (_startBorrowedRunButton is not null)
        {
            _startBorrowedRunButton.Visible = !_showProloguePanel;
            _startBorrowedRunButton.Disabled = !loadoutCheck.IsValid || _onStartBorrowedRun is null;
        }
        if (_startRunButton is not null)
        {
            _startRunButton.Visible = !_showProloguePanel;
            _startRunButton.Disabled = !loadoutCheck.IsValid || _onStartNewRun is null;
        }
        if (_saveMetaButton is not null)
        {
            _saveMetaButton.Visible = !_showProloguePanel;
            _saveMetaButton.Disabled = _onSaveMeta is null;
        }
        if (_toggleViewButton is not null)
        {
            _toggleViewButton.Text = _showProloguePanel ? "铜人与藏经阁" : "看怀中欠条";
        }

        if (_prologueContainer is not null) _prologueContainer.Visible = _showProloguePanel;
        if (_hubColumnsContainer is not null) _hubColumnsContainer.Visible = !_showProloguePanel;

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
                CustomMinimumSize = new Vector2(64, 30),
                TooltipText = reason ?? "消耗实战感悟打通下一重",
            };
            GreyboxThemeFactory.ApplyDarkInkButton(btn);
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
            Text = $"当前配装：{(loadoutCheck.IsValid ? "✓ 合法" : "✗ 超出悟性")} ({loadoutCheck.UsedPoints}/{loadoutCheck.MaxPoints} 点) {loadoutCheck.Error ?? string.Empty}",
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
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Text = !unlocked
                    ? $"解锁信物：{token.Name} ({token.UnlockScrollCost}残卷) — {token.Description}"
                    : equipped
                        ? $"✓ 已佩戴信物：{token.Name}（点击卸下）"
                        : $"佩戴信物：{token.Name} (2点)",
                Disabled = !unlocked && _meta.Currencies.MartialScrolls < token.UnlockScrollCost,
            };
            GreyboxThemeFactory.ApplyDarkInkButton(btn);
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
        _libraryVBox.AddChild(new Label { Text = "— 藏经阁内功（局内见过后可解锁；蓝 3 点 / 紫 6 点）—" });
        var eligibleKfs = _kungFus.Kungfus
            .Where(k => !string.Equals(k.Rarity, "LEGENDARY", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(k.Rarity, "BASIC", StringComparison.OrdinalIgnoreCase)
                && (_meta.Codex.SeenKungFuIds.Contains(k.Id) || _meta.Codex.UnlockedKungFuIds.Contains(k.Id)))
            .ToArray();

        if (eligibleKfs.Length == 0)
        {
            _libraryVBox.AddChild(new Label
            {
                Text = "（上山途中遇见过门派内功后，归庙便能以残卷研习）",
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            });
        }
        foreach (KungFuDefinition kf in eligibleKfs)
        {
            bool unlocked = _meta.Codex.UnlockedKungFuIds.Contains(kf.Id);
            bool equipped = string.Equals(_meta.ActiveLoadout.EquippedKungFuId, kf.Id, StringComparison.Ordinal);
            int scrollCost = LibraryLoadoutService.GetKungFuUnlockScrollCost(kf);
            int ptCost = string.Equals(kf.Rarity, "EPIC", StringComparison.OrdinalIgnoreCase) ? 6 : 3;
            string rarityCn = string.Equals(kf.Rarity, "EPIC", StringComparison.OrdinalIgnoreCase) ? "绝品" : "精研";
            string kfId = kf.Id;

            var btn = new Button
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Text = !unlocked
                    ? $"解锁内功：{kf.Normal.Name} ({rarityCn} · {scrollCost}残卷)"
                    : equipped
                        ? $"✓ 已装备主修：{kf.Normal.Name} ({ptCost}点，点击改回基础吐纳)"
                        : $"装备主修：{kf.Normal.Name} ({ptCost}点)",
                Disabled = !unlocked && _meta.Currencies.MartialScrolls < scrollCost,
            };
            GreyboxThemeFactory.ApplyDarkInkButton(btn);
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
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Text = hasRemoval
                ? "✓ 已精简 1 张粗浅拳脚（3悟性点，点击恢复）"
                : "精简起手：移除 1 张粗浅拳脚（3悟性点）",
        };
        GreyboxThemeFactory.ApplyDarkInkButton(rmBaseBtn);
        rmBaseBtn.Pressed += () =>
        {
            _meta.ActiveLoadout.RemovedBaseSlotIndex = hasRemoval ? null : 0;
            _onSaveMeta?.Invoke();
            RefreshView();
        };
        _libraryVBox.AddChild(rmBaseBtn);

        // 4. Seen & Unlocked Cards (up to 12 shown cleanly)
        _libraryVBox.AddChild(new Label { Text = "— 藏经阁招式牌（寻常 3残卷/2点，珍稀 8残卷/4点）—" });
        var eligibleCards = _mergedCards.CardsById.Values
            .Where(c => !c.CanSlotAsUltimate && !c.IsPollution
                && !string.Equals(c.Rarity, "BASIC", StringComparison.OrdinalIgnoreCase)
                && (_meta.Codex.SeenCardIds.Contains(c.Id) || _meta.Codex.UnlockedCardIds.Contains(c.Id)))
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .Take(12)
            .ToArray();

        if (eligibleCards.Length == 0)
        {
            _libraryVBox.AddChild(new Label
            {
                Text = "（尚未在山道中见过门派招式，上山战罢即可收录图鉴）",
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            });
        }
        foreach (CardDefinition card in eligibleCards)
        {
            bool unlocked = _meta.Codex.UnlockedCardIds.Contains(card.Id);
            bool inLoadout = _meta.ActiveLoadout.ReplacedCardIds.Contains(card.Id);
            int scrollCost = LibraryLoadoutService.GetCardUnlockScrollCost(card);
            int ptCost = string.Equals(card.Rarity, "RARE", StringComparison.OrdinalIgnoreCase) ? 4 : 2;
            string rarityCn = string.Equals(card.Rarity, "RARE", StringComparison.OrdinalIgnoreCase) ? "珍稀" : "寻常";
            string roleCn = card.ComboRole?.ToUpperInvariant() switch
            {
                "OPENER" => "一·起手",
                "CHAINER" => "二·承接",
                "FINISHER" => "三·收势",
                _ => "招式"
            };
            string cid = card.Id;

            var btn = new Button
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Text = !unlocked
                    ? $"解锁招式：{card.NormalState.Name} ({rarityCn} · {roleCn} · {scrollCost}残卷)"
                    : inLoadout
                        ? $"✓ 已编入配装：{card.NormalState.Name} ({roleCn} · {ptCost}点，点击移出)"
                        : $"编入配装：{card.NormalState.Name} ({roleCn} · {ptCost}点)",
                Disabled = !unlocked && _meta.Currencies.MartialScrolls < scrollCost,
            };
            GreyboxThemeFactory.ApplyDarkInkButton(btn);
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

    private void OnToggleViewPressed()
    {
        _showProloguePanel = !_showProloguePanel;
        RefreshView();
    }

    private void OnSaveMetaPressed()
    {
        _onSaveMeta?.Invoke();
        _statusMessage = "已保存破庙进度。";
        RefreshView();
    }

    private void OnStartBorrowedRunPressed() => _onStartBorrowedRun?.Invoke();
    private void OnStartRunPressed() => _onStartNewRun?.Invoke();
    private void OnResumeRunPressed() => _onResumeSavedRun?.Invoke();

    private void OnDebugModeChanged(bool enabled)
    {
        _statusMessage = enabled
            ? "已切换至【开发调试模式】（按 F12 可随时切回正经游玩模式）。"
            : "已切换至【正经游玩模式】。";
        RefreshView();
    }

    private void OnDebugGrantCurrencyPressed()
    {
        _meta.Currencies.CombatInsight += 1000;
        _meta.Currencies.MartialScrolls += 50;
        _showProloguePanel = false;
        _statusMessage = "[开发调试] 已发放 1000 感悟、50 残卷。";
        _onSaveMeta?.Invoke();
        RefreshView();
    }

    private void OnSimulateSettlementPressed()
    {
        var run = new RunController(_mergedCards, _qingChengCards, _commonerCards, _act1Enemies, _kungFus, _act1Encounters);
        run.StartNewRun(202605UL, "QINGCHENG", initialInsight: 65);
        TempleSettlementReport report = TempleSettlementService.SettleRun(_meta, run.State);
        _statusMessage = $"模拟结算完成：感悟 +{report.CombatInsightGained}，残卷 +{report.MartialScrollsGained}。";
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
