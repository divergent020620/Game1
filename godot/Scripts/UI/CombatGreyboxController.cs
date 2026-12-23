using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using WenJianLu.Core.Data;
using WenJianLu.Core.Deck;
using WenJianLu.Core.Encounters;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;
using WenJianLu.Core.Run;

/// <summary>
/// Interactive Sprint 2 greybox combat UI controller built with responsive Godot Control containers.
/// Strictly presentation-only: sends commands via <see cref="CombatEventBridge"/> and refreshes views
/// from immutable <see cref="CombatSnapshot"/> and <see cref="EffectiveCardView"/>.
/// </summary>
public partial class CombatGreyboxController : Control
{
    private CombatEventBridge? _bridge;
    private TextureRect? _stageBackground;
    private ColorRect? _cosmicVeilOverlay;
    private Control? _rootBackdrop;
    private PanelContainer? _topBarPanel;
    private PlayerStageControl? _playerStage;
    private HBoxContainer? _enemiesContainer;
    private PanelContainer? _logPanel;
    private PanelContainer? _handPanel;
    private QiOrbControl? _qiOrb;
    private KeywordTooltipPanel? _keywordTooltip;
    private TutorialOverlayControl? _tutorialOverlay;
    private Button? _logToggleButton;
    private Button? _tutorialButton;

    private Label? _titleLabel;
    private Label? _turnLabel;
    private Label? _insightLabel;
    private ProgressBar? _insightBar;
    private Label? _comboLabel;
    private Button? _resetNormalButton;
    private Button? _resetThresholdButton;
    private Button? _archetypeQingChengButton;
    private Button? _archetypeCommonerButton;

    private Label? _playerStatsLabel;
    private Label? _playerResourcesLabel;
    private Label? _playerParryLabel;
    private Label? _ledgerStatusLabel;
    private Button? _auditLedgerButton;
    private Label? _kungFuStatusLabel;
    private Button? _ultimateButton;
    private Button? _bossQingFengButton;
    private Button? _bossXuanJiZiButton;

    private VBoxContainer? _logContainer;
    private Label? _deckInfoLabel;
    private Button? _endTurnButton;
    private HBoxContainer? _handContainer;
    private PanelContainer? _introBarkPanel;
    private Label? _introBarkLabel;
    private IReadOnlySet<string>? _runStoryFlags;
    private bool _introBarkDismissed;

    private readonly List<CardViewControl> _cardViews = new();
    private readonly List<EnemyViewControl> _enemyViews = new();
    private int _selectedEnemyIndex;

    // StS2 feel: Bezier targeting arrow, drag state, fast mode, pile viewer, and embedded run callbacks
    private TargetingArrowOverlay? _targetingArrow;
    private int? _draggingCardId;
    private Vector2 _dragOriginGlobal;
    private bool _fastMode;
    private Button? _drawPileButton;
    private Button? _discardPileButton;
    private Button? _exhaustPileButton;
    private Button? _fastModeButton;
    private Button? _embeddedBotButton;
    private HBoxContainer? _potionBarContainer;
    private PanelContainer? _pileModalPanel;
    private Label? _pileModalTitle;
    private VBoxContainer? _pileModalList;
    private bool _isEmbeddedRunMode;
    private Func<IReadOnlyList<string>>? _getRunPotions;
    private Func<int, int?, bool>? _onUseRunPotion;
    private Action? _onEmbeddedCombatEnded;
    private Action? _onEmbeddedBotAuto;
    private bool _embeddedEndNotified;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        BuildUiHierarchy();
        _bridge = GetNodeOrNull<CombatEventBridge>("CombatEventBridge");
        if (_bridge is null)
        {
            _bridge = new CombatEventBridge { Name = "CombatEventBridge" };
            AddChild(_bridge);
        }

        _bridge.CombatEventConsumed += OnBridgeEventConsumed;
        GameDebugMode.Changed += OnDebugModeChanged;

        if (!_isEmbeddedRunMode && !_bridge.HasActiveCombat)
        {
            _bridge.StartSprint2InteractiveCombat(202602, initialInsight: 0);
            RefreshView();
        }

        _tutorialOverlay?.ShowIfFirstTimeInteractive();
    }

    /// <summary>
    /// Embedded mode used by <see cref="RunGreyboxController"/> during <see cref="RunPhase.InCombat"/>
    /// so players manually play cards with full StS2 feel inside an Act 1 run.
    /// </summary>
    public void AttachToRunCombat(
        CombatEngine engine,
        Func<IReadOnlyList<string>> getPotions,
        Func<int, int?, bool> onUsePotion,
        Action onCombatEnded,
        Action onBotAutoResolve,
        IReadOnlySet<string>? storyFlags = null)
    {
        _isEmbeddedRunMode = true;
        _getRunPotions = getPotions;
        _onUseRunPotion = onUsePotion;
        _onEmbeddedCombatEnded = onCombatEnded;
        _onEmbeddedBotAuto = onBotAutoResolve;
        _runStoryFlags = storyFlags;
        _embeddedEndNotified = false;
        _introBarkDismissed = false;
        _selectedEnemyIndex = 0;

        if (_bridge is null)
        {
            _bridge = GetNodeOrNull<CombatEventBridge>("CombatEventBridge") ?? new CombatEventBridge { Name = "CombatEventBridge" };
            if (_bridge.GetParent() is null) AddChild(_bridge);
        }

        _bridge.AttachExistingEngine(engine);
        ApplyEmbeddedModeVisibility();
        RefreshView();
    }

    public override void _Process(double delta)
    {
        if (_draggingCardId.HasValue && _targetingArrow is not null)
        {
            Vector2 mouse = GetGlobalMousePosition();
            int? hoveredEnemy = FindEnemyIndexUnderPoint(mouse);
            if (hoveredEnemy.HasValue && hoveredEnemy.Value != _selectedEnemyIndex)
            {
                _selectedEnemyIndex = hoveredEnemy.Value;
                RefreshCardPreviewsOnly();
            }
            _targetingArrow.ShowArrow(_dragOriginGlobal, mouse, hoveredEnemy.HasValue);
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_bridge is null || !_bridge.HasActiveCombat || !IsVisibleInTree()) return;

        if (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Right && _draggingCardId.HasValue)
        {
            CancelDrag();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (key.Keycode == Key.Escape)
            {
                if (_pileModalPanel is not null && _pileModalPanel.Visible)
                {
                    _pileModalPanel.Visible = false;
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (_draggingCardId.HasValue)
                {
                    CancelDrag();
                    GetViewport().SetInputAsHandled();
                    return;
                }
            }
            else if (key.Keycode is Key.E or Key.Space)
            {
                OnEndTurnPressed();
                GetViewport().SetInputAsHandled();
                return;
            }
            else if (key.Keycode == Key.F)
            {
                ToggleFastMode();
                GetViewport().SetInputAsHandled();
                return;
            }
            else if (key.Keycode >= Key.Key1 && key.Keycode <= Key.Key9)
            {
                int idx = (int)(key.Keycode - Key.Key1);
                CombatSnapshot snap = _bridge.GetSnapshot();
                if (idx < snap.Hand.Count)
                {
                    OnCardPlayRequested(snap.Hand[idx].InstanceId);
                    GetViewport().SetInputAsHandled();
                }
            }
        }
    }

    public override void _ExitTree()
    {
        GameDebugMode.Changed -= OnDebugModeChanged;
        if (_bridge is not null && GodotObject.IsInstanceValid(_bridge))
        {
            _bridge.CombatEventConsumed -= OnBridgeEventConsumed;
        }

        if (_resetNormalButton is not null && GodotObject.IsInstanceValid(_resetNormalButton))
            _resetNormalButton.Pressed -= OnResetNormalPressed;
        if (_resetThresholdButton is not null && GodotObject.IsInstanceValid(_resetThresholdButton))
            _resetThresholdButton.Pressed -= OnResetThresholdPressed;
        if (_archetypeQingChengButton is not null && GodotObject.IsInstanceValid(_archetypeQingChengButton))
            _archetypeQingChengButton.Pressed -= OnArchetypeQingChengPressed;
        if (_archetypeCommonerButton is not null && GodotObject.IsInstanceValid(_archetypeCommonerButton))
            _archetypeCommonerButton.Pressed -= OnArchetypeCommonerPressed;
        if (_auditLedgerButton is not null && GodotObject.IsInstanceValid(_auditLedgerButton))
            _auditLedgerButton.Pressed -= OnAuditLedgerPressed;
        if (_ultimateButton is not null && GodotObject.IsInstanceValid(_ultimateButton))
            _ultimateButton.Pressed -= OnUltimatePressed;
        if (_bossQingFengButton is not null && GodotObject.IsInstanceValid(_bossQingFengButton))
            _bossQingFengButton.Pressed -= OnBossQingFengPressed;
        if (_bossXuanJiZiButton is not null && GodotObject.IsInstanceValid(_bossXuanJiZiButton))
            _bossXuanJiZiButton.Pressed -= OnBossXuanJiZiPressed;
        if (_endTurnButton is not null && GodotObject.IsInstanceValid(_endTurnButton))
            _endTurnButton.Pressed -= OnEndTurnPressed;

        ClearDynamicWidgets();
    }

    /// <summary>
    /// Variant-safe headless verification entrypoint called by GDScript layout tests.
    /// Exercises 3-stage combo visual highlighting, soft parry + stagger break, live Insight 60
    /// dual-state rewrite (corrupt + commoner purify awakening), and Wage Ledger pollution burning.
    /// </summary>
    public Godot.Collections.Dictionary RunSprint2DemoAndAssertState()
    {
        var result = new Godot.Collections.Dictionary
        {
            ["ok"] = false,
            ["comboOpenedHighlighted"] = false,
            ["comboChainedHighlighted"] = false,
            ["parryStaggered"] = false,
            ["insightCorrupted"] = false,
            ["ledgerBurnedCount"] = 0,
            ["stateHash"] = "",
            ["error"] = ""
        };

        try
        {
            if (_bridge is null)
            {
                result["error"] = "CombatEventBridge is not initialized.";
                return result;
            }

            var (baseCards, enemyCatalog) = _bridge.LoadSprint2Catalogs();
            CardDefinition glimpseCard = CreateInsightGlimpseCard();
            var cardsDict = new Dictionary<string, CardDefinition>(baseCards.CardsById, StringComparer.Ordinal)
            {
                [glimpseCard.Id] = glimpseCard
            };
            var demoCatalog = new CardCatalog(cardsDict, baseCards.StarterDeckCardIds);

            CardDefinition bajian = cardsDict["qc_bajian"];
            CardDefinition yunlong = cardsDict["qc_yunlong"];
            CardDefinition guiqiao = cardsDict["qc_guiqiao"];
            CardDefinition tingfeng = cardsDict["qc_tingfeng"];
            CardDefinition chaidao = cardsDict["sj_chaidao"];

            // Construct a deterministic 6-card demo deck so opening 5-card hand + 1 draw from bajian
            // guarantees all key Sprint 2 mechanics fire cleanly in sequence.
            var demoDeck = new List<CardDefinition>
            {
                bajian,
                yunlong,
                guiqiao,
                tingfeng,
                chaidao,
                glimpseCard
            };

            EnemyDefinition puppet = enemyCatalog.EnemiesById["enemy_qc_wooden_puppet"];
            EnemyDefinition swordBoy = enemyCatalog.EnemiesById["enemy_qc_sword_boy"];
            // Clone puppet with posture 3 for clean 1-turn combo + soft-parry stagger verification.
            var demoPuppet = new EnemyDefinition(
                puppet.Id,
                puppet.Act,
                puppet.Role,
                puppet.BaseMaxHp,
                3,
                puppet.NormalName,
                puppet.CorruptedName,
                puppet.LoopActions,
                puppet.CorruptedMaxPosture,
                puppet.BaseBoneArmor,
                puppet.OnStaggerBreakSelfDamage,
                puppet.OnFastHitInjectCardId);

            CommandResult start = _bridge.StartCombat(
                seed: 202602,
                starterDeck: demoDeck,
                enemies: new[] { demoPuppet, swordBoy },
                playerMaxHp: 60,
                baseQiPerTurn: 5,
                cardsPerTurn: 6,
                initialInsight: 58,
                insightThreshold: 60,
                cardCatalog: demoCatalog,
                enemyCatalog: enemyCatalog);
            if (!start.Accepted)
            {
                result["error"] = $"StartCombat failed: {start.RejectionReason}";
                return result;
            }

            _selectedEnemyIndex = 0;
            RefreshView();

            // Step 1: Play Opener (qc_bajian) -> verify Chainer cards highlight with Cyan ink ring
            CardInstanceSnapshot? bajianInst = FindInHand("qc_bajian");
            if (bajianInst is null)
            {
                // Ensure opener is present by advancing one turn if shuffled to bottom
                _bridge.EndPlayerTurn();
                RefreshView();
                bajianInst = FindInHand("qc_bajian");
            }
            if (bajianInst is null)
            {
                result["error"] = "qc_bajian not found in hand.";
                return result;
            }

            CommandResult r1 = _bridge.PlayCard(bajianInst.InstanceId, 0);
            if (!r1.Accepted)
            {
                result["error"] = $"PlayCard(qc_bajian) failed: {r1.RejectionReason}";
                return result;
            }
            RefreshView();

            bool openedHighlighted = _cardViews.Any(cv =>
                cv.CurrentVisualStyle == GreyboxThemeFactory.CardVisualStyle.ComboChainerCyan);
            result["comboOpenedHighlighted"] = openedHighlighted;

            // Step 2: Play Chainer (qc_yunlong) -> verify Finisher card highlights with Gold/Crimson flame
            CardInstanceSnapshot? yunlongInst = FindInHand("qc_yunlong");
            if (yunlongInst is null)
            {
                result["error"] = "qc_yunlong not found in hand after opener draw.";
                return result;
            }
            CommandResult r2 = _bridge.PlayCard(yunlongInst.InstanceId, 0);
            if (!r2.Accepted)
            {
                result["error"] = $"PlayCard(qc_yunlong) failed: {r2.RejectionReason}";
                return result;
            }
            RefreshView();

            bool chainedHighlighted = _cardViews.Any(cv =>
                cv.CurrentVisualStyle == GreyboxThemeFactory.CardVisualStyle.ComboFinisherFlame);
            result["comboChainedHighlighted"] = chainedHighlighted;

            // Step 3: Play Finisher (qc_guiqiao) + Soft Parry (qc_tingfeng), then EndTurn so puppet HARD attack triggers soft parry -> posture 3-1-2=0 -> Stagger Break!
            CardInstanceSnapshot? guiqiaoInst = FindInHand("qc_guiqiao");
            if (guiqiaoInst is not null)
            {
                _bridge.PlayCard(guiqiaoInst.InstanceId, 0);
            }
            CardInstanceSnapshot? tingfengInst = FindInHand("qc_tingfeng");
            if (tingfengInst is null)
            {
                result["error"] = "qc_tingfeng not found in hand.";
                return result;
            }
            CommandResult rParry = _bridge.PlayCard(tingfengInst.InstanceId, null);
            if (!rParry.Accepted)
            {
                result["error"] = $"PlayCard(qc_tingfeng) failed: {rParry.RejectionReason}";
                return result;
            }

            CommandResult endTurn = _bridge.EndPlayerTurn();
            if (!endTurn.Accepted)
            {
                result["error"] = $"EndPlayerTurn failed: {endTurn.RejectionReason}";
                return result;
            }
            RefreshView();

            bool parryStaggered = endTurn.Events.OfType<ParryTriggeredEvent>().Any()
                && endTurn.Events.OfType<StaggerBreakTriggeredEvent>().Any()
                && _bridge.GetSnapshot().Player.LedgerGrudge >= 1;
            result["parryStaggered"] = parryStaggered;

            // Step 4: Cross Insight 58 -> 62 via demo_insight_glimpse (also injects 1 pol_whisper into hand)
            CardInstanceSnapshot? glimpseInst = FindInHand("demo_insight_glimpse");
            if (glimpseInst is null)
            {
                // Draw once via bajian if still in draw pile
                CardInstanceSnapshot? b2 = FindInHand("qc_bajian");
                if (b2 is not null)
                {
                    _bridge.PlayCard(b2.InstanceId, 0);
                    RefreshView();
                    glimpseInst = FindInHand("demo_insight_glimpse");
                }
            }
            if (glimpseInst is null)
            {
                result["error"] = "demo_insight_glimpse not found in hand on turn 2.";
                return result;
            }

            CommandResult rInsight = _bridge.PlayCard(glimpseInst.InstanceId, null);
            if (!rInsight.Accepted)
            {
                result["error"] = $"PlayCard(demo_insight_glimpse) failed: {rInsight.RejectionReason}";
                return result;
            }
            RefreshView();

            CombatSnapshot afterCross = _bridge.GetSnapshot();
            bool enemyRewritten = _enemyViews.Any(ev => ev.DisplayedName == "剑骨寄生体");
            bool purifyCardRewritten = _cardViews.Any(cv =>
                cv.DisplayedTitle.Contains("顺纹解牛刀")
                && cv.CurrentVisualStyle == GreyboxThemeFactory.CardVisualStyle.PurifyVermilion);
            bool insightCorrupted = afterCross.Player.IsCorruptedTier
                && rInsight.Events.OfType<InsightTierChangedEvent>().Any(e => e.IsCorruptedTier)
                && enemyRewritten;
            result["insightCorrupted"] = insightCorrupted;

            // Step 5: Audit Ledger -> burns injected pol_whisper from hand and empowers next attack
            CommandResult rAudit = _bridge.AuditLedger();
            if (!rAudit.Accepted)
            {
                result["error"] = $"AuditLedger failed: {rAudit.RejectionReason}";
                return result;
            }
            RefreshView();

            int burnedCount = rAudit.Events.OfType<LedgerAuditedEvent>().Sum(e => e.BurnedPollutionCount);
            result["ledgerBurnedCount"] = burnedCount;

            string hash = _bridge.ComputeStateHash();
            result["stateHash"] = hash;

            bool allOk = openedHighlighted && chainedHighlighted && parryStaggered && insightCorrupted && burnedCount >= 1;
            result["ok"] = allOk;
            if (!allOk)
            {
                result["error"] = $"Assertion mismatch: opened={openedHighlighted}, chained={chainedHighlighted}, parryStaggered={parryStaggered}, insightCorrupted={insightCorrupted}, purifyCardRewritten={purifyCardRewritten}, ledgerBurned={burnedCount}";
            }

            return result;
        }
        catch (Exception ex)
        {
            result["error"] = $"{ex.GetType().Name}: {ex.Message}";
            return result;
        }
    }

    private void BuildUiHierarchy()
    {
        // Full-bleed Wuxia mountain gate ink-wash background with 5-Stage Dual-State + Eldritch Peel Shader
        _stageBackground = new TextureRect
        {
            Name = "StageBackground",
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            Texture = ArtAssetRegistry.GetBackgroundTexture("bg_act1_qingcheng_gate"),
            Material = ArtAssetRegistry.CreateDualStateMaterial(0f, false, ArtAssetRegistry.GetBackgroundEldritchTexture("bg_act1_qingcheng_gate")),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _stageBackground.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_stageBackground);

        // Full-screen 5-stage cosmic atmosphere & ink-mist veil (behind HUD/cards so cards stay 100% crisp)
        _cosmicVeilOverlay = new ColorRect
        {
            Name = "CosmicVeilOverlay",
            Color = Colors.White,
            Material = ArtAssetRegistry.CreateCosmicVeilMaterial(0f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _cosmicVeilOverlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_cosmicVeilOverlay);

        // Borderless smooth dark-ink bottom gradient vignette so hand cards & Qi orb sit naturally over the battlefield
        var grad = new Gradient();
        grad.SetColor(0, new Color(0.04f, 0.035f, 0.03f, 0.0f));
        grad.SetColor(1, new Color(0.04f, 0.035f, 0.03f, 0.88f));
        var gradTex = new GradientTexture2D
        {
            Gradient = grad,
            FillFrom = new Vector2(0.5f, 0.0f),
            FillTo = new Vector2(0.5f, 1.0f),
            Width = 8,
            Height = 256
        };
        var bottomVignette = new TextureRect
        {
            Name = "BottomVignette",
            Texture = gradTex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore
        };
        bottomVignette.SetAnchor(Side.Left, 0f);
        bottomVignette.SetAnchor(Side.Right, 1f);
        bottomVignette.SetAnchor(Side.Top, 0.56f);
        bottomVignette.SetAnchor(Side.Bottom, 1f);
        bottomVignette.OffsetLeft = 0;
        bottomVignette.OffsetRight = 0;
        bottomVignette.OffsetTop = 0;
        bottomVignette.OffsetBottom = 0;
        AddChild(bottomVignette);

        _rootBackdrop = new Control { Name = "RootBackdrop" };
        _rootBackdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_rootBackdrop);

        var margin = new MarginContainer { Name = "RootMargin" };
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 0);
        margin.AddThemeConstantOverride("margin_top", 0);
        margin.AddThemeConstantOverride("margin_right", 0);
        margin.AddThemeConstantOverride("margin_bottom", 0);
        _rootBackdrop.AddChild(margin);

        var mainVBox = new VBoxContainer { Name = "MainLayout" };
        mainVBox.AddThemeConstantOverride("separation", 0);
        margin.AddChild(mainVBox);

        // 1. Sleek Borderless Translucent StS2 Top Strip
        _topBarPanel = new PanelContainer { Name = "TopBarPanel", CustomMinimumSize = new Vector2(0, 36) };
        mainVBox.AddChild(_topBarPanel);

        var topHBox = new HBoxContainer { Name = "TopBarHBox" };
        topHBox.AddThemeConstantOverride("separation", 6);
        _topBarPanel.AddChild(topHBox);

        _titleLabel = new Label { Text = "《问剑录》青城山门" };
        _titleLabel.AddThemeFontSizeOverride("font_size", 14);
        topHBox.AddChild(_titleLabel);

        _turnLabel = new Label { Text = "第1回合" };
        _turnLabel.AddThemeFontSizeOverride("font_size", 12);
        topHBox.AddChild(_turnLabel);

        var insightBox = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        insightBox.AddThemeConstantOverride("separation", 6);
        topHBox.AddChild(insightBox);

        _insightLabel = new Label { Text = "窥真 0/60" };
        _insightLabel.AddThemeFontSizeOverride("font_size", 12);
        insightBox.AddChild(_insightLabel);

        _insightBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 100,
            Value = 0,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(80, 14),
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        insightBox.AddChild(_insightBar);

        _comboLabel = new Label { Text = "连招：待起手" };
        _comboLabel.AddThemeFontSizeOverride("font_size", 12);
        topHBox.AddChild(_comboLabel);

        _potionBarContainer = new HBoxContainer { Name = "PotionBar", Visible = false };
        _potionBarContainer.AddThemeConstantOverride("separation", 4);
        topHBox.AddChild(_potionBarContainer);

        _logToggleButton = new Button { Text = "战报", CustomMinimumSize = new Vector2(54, 24) };
        GreyboxThemeFactory.ApplyDarkInkButton(_logToggleButton);
        _logToggleButton.Pressed += () => { if (_logPanel is not null) _logPanel.Visible = !_logPanel.Visible; };
        topHBox.AddChild(_logToggleButton);

        _tutorialButton = new Button { Text = "指引[?]", CustomMinimumSize = new Vector2(64, 24) };
        GreyboxThemeFactory.ApplyDarkInkButton(_tutorialButton);
        _tutorialButton.Pressed += () => _tutorialOverlay?.OpenAtStep(0);
        topHBox.AddChild(_tutorialButton);

        _fastModeButton = new Button { Text = "常速[F]", CustomMinimumSize = new Vector2(64, 24) };
        GreyboxThemeFactory.ApplyDarkInkButton(_fastModeButton);
        _fastModeButton.Pressed += ToggleFastMode;
        topHBox.AddChild(_fastModeButton);

        _embeddedBotButton = new Button { Text = "Bot托管", CustomMinimumSize = new Vector2(72, 24), Visible = false };
        GreyboxThemeFactory.ApplyDarkInkButton(_embeddedBotButton);
        _embeddedBotButton.Pressed += OnEmbeddedBotPressed;
        topHBox.AddChild(_embeddedBotButton);

        // Sandbox quick-switch buttons (auto-hidden in embedded Run mode)
        _archetypeQingChengButton = new Button { Text = "青城", CustomMinimumSize = new Vector2(52, 24) };
        GreyboxThemeFactory.ApplyDarkInkButton(_archetypeQingChengButton);
        _archetypeQingChengButton.Pressed += OnArchetypeQingChengPressed;
        topHBox.AddChild(_archetypeQingChengButton);

        _archetypeCommonerButton = new Button { Text = "市井", CustomMinimumSize = new Vector2(52, 24) };
        GreyboxThemeFactory.ApplyDarkInkButton(_archetypeCommonerButton);
        _archetypeCommonerButton.Pressed += OnArchetypeCommonerPressed;
        topHBox.AddChild(_archetypeCommonerButton);

        _resetNormalButton = new Button { Text = "画皮", CustomMinimumSize = new Vector2(52, 24) };
        GreyboxThemeFactory.ApplyDarkInkButton(_resetNormalButton);
        _resetNormalButton.Pressed += OnResetNormalPressed;
        topHBox.AddChild(_resetNormalButton);

        _resetThresholdButton = new Button { Text = "窥真60", CustomMinimumSize = new Vector2(60, 24) };
        GreyboxThemeFactory.ApplyDarkInkButton(_resetThresholdButton);
        _resetThresholdButton.Pressed += OnResetThresholdPressed;
        topHBox.AddChild(_resetThresholdButton);

        _bossQingFengButton = new Button { Text = "清风", CustomMinimumSize = new Vector2(52, 24) };
        GreyboxThemeFactory.ApplyDarkInkButton(_bossQingFengButton);
        _bossQingFengButton.Pressed += OnBossQingFengPressed;
        topHBox.AddChild(_bossQingFengButton);

        _bossXuanJiZiButton = new Button { Text = "玄机", CustomMinimumSize = new Vector2(52, 24) };
        GreyboxThemeFactory.ApplyDarkInkButton(_bossXuanJiZiButton);
        _bossXuanJiZiButton.Pressed += OnBossXuanJiZiPressed;
        topHBox.AddChild(_bossXuanJiZiButton);

        // 1.5 Contextual Combat Narrative Intro Banner (dismissible or fades after Turn 1)
        _introBarkPanel = new PanelContainer
        {
            Name = "CombatIntroBarkPanel",
            Visible = false,
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter
        };
        _introBarkPanel.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateRulesPlaqueStyle());
        mainVBox.AddChild(_introBarkPanel);

        var barkHBox = new HBoxContainer();
        barkHBox.AddThemeConstantOverride("separation", 10);
        _introBarkPanel.AddChild(barkHBox);

        _introBarkLabel = new Label
        {
            Text = string.Empty,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(460, 0)
        };
        _introBarkLabel.AddThemeFontSizeOverride("font_size", 13);
        _introBarkLabel.AddThemeColorOverride("font_color", new Color("f4d593"));
        barkHBox.AddChild(_introBarkLabel);

        var dismissBarkBtn = new Button { Text = "×", CustomMinimumSize = new Vector2(26, 24) };
        GreyboxThemeFactory.ApplyDarkInkButton(dismissBarkBtn);
        dismissBarkBtn.Pressed += () =>
        {
            _introBarkDismissed = true;
            if (_introBarkPanel is not null) _introBarkPanel.Visible = false;
        };
        barkHBox.AddChild(dismissBarkBtn);

        // 2. Wide-Open Borderless StS2 Battle Stage (Hero standing on Left Floor | Open Mountain Gate | Enemies on Right Floor)
        var arenaMargin = new MarginContainer { Name = "ArenaMargin", SizeFlagsVertical = SizeFlags.ExpandFill };
        arenaMargin.AddThemeConstantOverride("margin_left", 52);
        arenaMargin.AddThemeConstantOverride("margin_right", 52);
        arenaMargin.AddThemeConstantOverride("margin_top", 4);
        arenaMargin.AddThemeConstantOverride("margin_bottom", 2);
        mainVBox.AddChild(arenaMargin);

        var arenaHBox = new HBoxContainer { Name = "ArenaHBox", SizeFlagsVertical = SizeFlags.ExpandFill };
        arenaHBox.AddThemeConstantOverride("separation", 18);
        arenaMargin.AddChild(arenaHBox);

        _playerStage = new PlayerStageControl { Name = "PlayerStage" };
        arenaHBox.AddChild(_playerStage);

        var stageSpacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(40, 0), MouseFilter = MouseFilterEnum.Ignore };
        arenaHBox.AddChild(stageSpacer);

        var enemiesScroll = new ScrollContainer
        {
            Name = "EnemiesScroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.ShowNever,
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        arenaHBox.AddChild(enemiesScroll);

        _enemiesContainer = new HBoxContainer
        {
            Name = "EnemiesHBox",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.End
        };
        _enemiesContainer.AddThemeConstantOverride("separation", 14);
        enemiesScroll.AddChild(_enemiesContainer);

        // 3. Borderless StS2 Bottom Combat HUD: Left Qi Orb + Draw | Center Fanned Hand Cards | Right End Turn + Ledger + Ultimate + Discard
        _handPanel = new PanelContainer
        {
            Name = "HandPanel",
            CustomMinimumSize = new Vector2(0, 224),
            SizeFlagsVertical = SizeFlags.ShrinkEnd
        };
        _handPanel.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateTransparentStyle());
        mainVBox.AddChild(_handPanel);

        var bottomPad = new MarginContainer { Name = "BottomHudPad" };
        bottomPad.AddThemeConstantOverride("margin_left", 16);
        bottomPad.AddThemeConstantOverride("margin_right", 16);
        bottomPad.AddThemeConstantOverride("margin_top", 2);
        bottomPad.AddThemeConstantOverride("margin_bottom", 8);
        _handPanel.AddChild(bottomPad);

        var bottomHudHBox = new HBoxContainer();
        bottomHudHBox.AddThemeConstantOverride("separation", 10);
        bottomPad.AddChild(bottomHudHBox);

        // Left: Glowing Qi Orb + Draw Pile
        var leftHudCol = new VBoxContainer { CustomMinimumSize = new Vector2(104, 0), Alignment = BoxContainer.AlignmentMode.Center };
        leftHudCol.AddThemeConstantOverride("separation", 6);
        bottomHudHBox.AddChild(leftHudCol);

        _qiOrb = new QiOrbControl { Name = "QiOrb", SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        leftHudCol.AddChild(_qiOrb);

        _drawPileButton = new Button { Text = "抽牌 0", CustomMinimumSize = new Vector2(96, 28) };
        GreyboxThemeFactory.ApplyDarkInkButton(_drawPileButton);
        _drawPileButton.Pressed += () => OpenPileModal("抽牌堆（乱序防透视）", isDrawPile: true, isDiscard: false);
        leftHudCol.AddChild(_drawPileButton);

        _deckInfoLabel = new Label { Text = "手牌 0/10", HorizontalAlignment = HorizontalAlignment.Center, ClipText = true };
        _deckInfoLabel.AddThemeFontSizeOverride("font_size", 11);
        leftHudCol.AddChild(_deckInfoLabel);

        // Center: StS2 Hand Cards Scrollable Tray
        var handScroll = new ScrollContainer
        {
            Name = "HandScroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.ShowNever,
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(0, 214),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        bottomHudHBox.AddChild(handScroll);

        _handContainer = new HBoxContainer { Name = "HandCards", Alignment = BoxContainer.AlignmentMode.Center, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _handContainer.AddThemeConstantOverride("separation", 8);
        handScroll.AddChild(_handContainer);

        // Right: End Turn + Wage Ledger + Ultimate + Discard/Exhaust Piles
        var rightHudCol = new VBoxContainer { CustomMinimumSize = new Vector2(182, 0), Alignment = BoxContainer.AlignmentMode.Center };
        rightHudCol.AddThemeConstantOverride("separation", 5);
        bottomHudHBox.AddChild(rightHudCol);

        _endTurnButton = new Button
        {
            Text = "结束回合 [E]",
            CustomMinimumSize = new Vector2(176, 36),
            FocusMode = FocusModeEnum.All
        };
        GreyboxThemeFactory.ApplyDarkInkButton(_endTurnButton, accentCrimson: true);
        _endTurnButton.Pressed += OnEndTurnPressed;
        rightHudCol.AddChild(_endTurnButton);

        _ledgerStatusLabel = new Label { Text = "怨念 0/3", HorizontalAlignment = HorizontalAlignment.Center, ClipText = true };
        _ledgerStatusLabel.AddThemeFontSizeOverride("font_size", 11);
        rightHudCol.AddChild(_ledgerStatusLabel);

        _auditLedgerButton = new Button { Text = "核对账目 (焚毁污染)", CustomMinimumSize = new Vector2(176, 30) };
        _auditLedgerButton.Pressed += OnAuditLedgerPressed;
        rightHudCol.AddChild(_auditLedgerButton);

        _ultimateButton = new Button { Text = "1号绝学槽", CustomMinimumSize = new Vector2(176, 30) };
        _ultimateButton.Pressed += OnUltimatePressed;
        rightHudCol.AddChild(_ultimateButton);

        var rightPilesRow = new HBoxContainer();
        rightPilesRow.AddThemeConstantOverride("separation", 6);
        rightHudCol.AddChild(rightPilesRow);

        _discardPileButton = new Button { Text = "弃牌 0", SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(82, 26) };
        GreyboxThemeFactory.ApplyDarkInkButton(_discardPileButton);
        _discardPileButton.Pressed += () => OpenPileModal("弃牌堆", isDrawPile: false, isDiscard: true);
        rightPilesRow.AddChild(_discardPileButton);

        _exhaustPileButton = new Button { Text = "消耗 0", SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(82, 26) };
        GreyboxThemeFactory.ApplyDarkInkButton(_exhaustPileButton);
        _exhaustPileButton.Pressed += () => OpenPileModal("消耗堆", isDrawPile: false, isDiscard: false);
        rightPilesRow.AddChild(_exhaustPileButton);

        // Collapsible Floating Combat Log Drawer (default hidden so battle stage stays wide open!)
        _logPanel = new PanelContainer
        {
            Name = "LogDrawerPanel",
            Visible = false,
            ZIndex = 85,
            CustomMinimumSize = new Vector2(320, 280)
        };
        _logPanel.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
        _logPanel.OffsetLeft = -336;
        _logPanel.OffsetTop = 58;
        _logPanel.OffsetRight = -16;
        _logPanel.OffsetBottom = 340;
        AddChild(_logPanel);

        var logVBox = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        logVBox.AddThemeConstantOverride("separation", 4);
        _logPanel.AddChild(logVBox);
        var logTop = new HBoxContainer();
        logVBox.AddChild(logTop);
        logTop.AddChild(new Label { Text = "战斗事件流 (CombatEvent)", SizeFlagsHorizontal = SizeFlags.ExpandFill });
        var closeLogBtn = new Button { Text = "×" };
        closeLogBtn.Pressed += () => _logPanel.Visible = false;
        logTop.AddChild(closeLogBtn);

        var logScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        logVBox.AddChild(logScroll);
        _logContainer = new VBoxContainer { Name = "LogLines", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _logContainer.AddThemeConstantOverride("separation", 2);
        logScroll.AddChild(_logContainer);

        // Overlays: Bezier Targeting Arrow, Keyword Tooltip, Pile Inspector Modal, and 3-Step Tutorial
        _targetingArrow = new TargetingArrowOverlay { Name = "TargetingArrowOverlay" };
        AddChild(_targetingArrow);

        _keywordTooltip = new KeywordTooltipPanel { Name = "KeywordTooltipPanel" };
        AddChild(_keywordTooltip);

        _pileModalPanel = new PanelContainer { Name = "PileModalPanel", Visible = false, ZIndex = 90 };
        _pileModalPanel.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        _pileModalPanel.CustomMinimumSize = new Vector2(520, 340);
        AddChild(_pileModalPanel);

        var modalVBox = new VBoxContainer();
        modalVBox.AddThemeConstantOverride("separation", 8);
        _pileModalPanel.AddChild(modalVBox);

        var modalHeader = new HBoxContainer();
        modalVBox.AddChild(modalHeader);
        _pileModalTitle = new Label { Text = "牌堆详情", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        modalHeader.AddChild(_pileModalTitle);
        var closeModalBtn = new Button { Text = "关闭 [Esc]" };
        closeModalBtn.Pressed += () => _pileModalPanel.Visible = false;
        modalHeader.AddChild(closeModalBtn);

        var modalScroll = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(490, 270) };
        modalVBox.AddChild(modalScroll);
        _pileModalList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _pileModalList.AddThemeConstantOverride("separation", 4);
        modalScroll.AddChild(_pileModalList);

        _tutorialOverlay = new TutorialOverlayControl { Name = "TutorialOverlay" };
        AddChild(_tutorialOverlay);

        ApplyEmbeddedModeVisibility();
    }

    private void RefreshView()
    {
        if (_bridge is null || !_bridge.HasActiveCombat)
        {
            return;
        }

        CombatSnapshot snap = _bridge.GetSnapshot();
        bool corrupted = snap.Player.IsCorruptedTier;

        // Ensure selected enemy points at a living enemy when available
        if (_selectedEnemyIndex < 0 || _selectedEnemyIndex >= snap.Enemies.Count || snap.Enemies[_selectedEnemyIndex].Hp <= 0)
        {
            int firstAlive = -1;
            for (int i = 0; i < snap.Enemies.Count; i++)
            {
                if (snap.Enemies[i].Hp > 0)
                {
                    firstAlive = i;
                    break;
                }
            }
            _selectedEnemyIndex = firstAlive >= 0 ? firstAlive : 0;
        }

        // 5-Stage Progressive Insight Ratio (0.00-0.19 L1 -> 0.20-0.39 L2 -> 0.40-0.59 L3 -> 0.60-0.79 L4 -> 0.80-1.00 L5)
        float mutationRatio = Mathf.Clamp(snap.Player.Insight / 100f, 0f, 1f);
        ArtAssetRegistry.UpdateDualStateMaterial(
            _stageBackground?.Material,
            mutationRatio,
            false,
            ArtAssetRegistry.GetBackgroundEldritchTexture("bg_act1_qingcheng_gate"));
        ArtAssetRegistry.UpdateCosmicVeilMaterial(_cosmicVeilOverlay?.Material, mutationRatio);
        _topBarPanel!.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateHudBarStyle(corrupted, slimOverlay: _isEmbeddedRunMode));
        _logPanel!.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreatePanelStyle(corrupted));
        _handPanel!.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateTransparentStyle());

        Color primary = new Color("f4ece0");
        Color muted = new Color("c2b7a8");

        _titleLabel!.Text = corrupted ? "《问剑录》画皮剥落" : "《问剑录》青城山门";
        _titleLabel.AddThemeColorOverride("font_color", corrupted ? GreyboxThemeFactory.CrimsonFlameAccent : primary);

        _turnLabel!.Text = snap.Outcome == CombatOutcome.Ongoing
            ? $"第 {snap.TurnNumber} 回合"
            : (snap.Outcome == CombatOutcome.Victory ? "战斗胜利" : "战斗落败");
        _turnLabel.AddThemeColorOverride("font_color", primary);

        string insightStageName = snap.Player.Insight switch
        {
            >= 80 => "不可名状",
            >= 60 => "窥真剥皮",
            >= 40 => "妄念渗骨",
            >= 20 => "墨影生疑",
            _ => "凡尘画皮"
        };
        Color insightColor = snap.Player.Insight switch
        {
            >= 80 => new Color("f0b44c"),
            >= 60 => GreyboxThemeFactory.CrimsonFlameAccent,
            >= 40 => new Color("b07cd8"),
            >= 20 => new Color("5bb8b0"),
            _ => primary
        };
        _insightLabel!.Text = $"窥真 {snap.Player.Insight}/100（60 异变）· {insightStageName}";
        _insightLabel.AddThemeColorOverride("font_color", insightColor);
        _insightBar!.MaxValue = 100;
        _insightBar.Value = snap.Player.Insight;
        _insightBar.AddThemeStyleboxOverride("background", GreyboxThemeFactory.CreateProgressBarTrackStyle());
        _insightBar.AddThemeStyleboxOverride("fill", GreyboxThemeFactory.CreateProgressBarFillStyle(insightColor));

        // Contextual combat narrative intro bark (shown on Turn 1 unless dismissed)
        if (_introBarkPanel is not null && _introBarkLabel is not null)
        {
            string bark = (!_introBarkDismissed && snap.TurnNumber == 1 && snap.Enemies.Count > 0)
                ? StoryClueFormatter.GetCombatIntroBark(snap.Enemies[0].Definition.Id, _runStoryFlags ?? new HashSet<string>(), corrupted)
                : string.Empty;
            _introBarkPanel.Visible = !string.IsNullOrEmpty(bark);
            if (!string.IsNullOrEmpty(bark))
            {
                _introBarkLabel.Text = bark;
            }
        }

        string comboText = snap.Combo.Stage switch
        {
            ComboStage.Opened => "连招：已起手 → 承接就绪",
            ComboStage.Chained => $"连招：承接×{snap.Combo.ChainCount} → 收势爆发",
            ComboStage.Finished => "连招：已收势",
            _ => "连招：待起手"
        };
        _comboLabel!.Text = comboText;
        Color comboColor = snap.Combo.Stage switch
        {
            ComboStage.Opened => GreyboxThemeFactory.CyanInkAccent,
            ComboStage.Chained => GreyboxThemeFactory.GoldFlameAccent,
            _ => primary
        };
        _comboLabel.AddThemeColorOverride("font_color", comboColor);

        // Bind Hero Stage & Bottom-Left Qi Orb
        _playerStage?.Bind(snap);
        _qiOrb?.Bind(snap.Player.CurrentQi, snap.Player.BaseQiPerTurn, corrupted);

        bool canAudit = snap.Outcome == CombatOutcome.Ongoing
            && snap.Phase == CombatPhase.PlayerTurn
            && snap.Player.LedgerGrudge >= 1;
        string empowerNote = snap.Player.LedgerAuditEmpowerActive ? " [穿甲+6]" : string.Empty;
        _ledgerStatusLabel!.Text = $"账本怨念 {snap.Player.LedgerGrudge}/{snap.Player.LedgerMaxGrudge}{empowerNote}";
        _ledgerStatusLabel.AddThemeColorOverride("font_color", snap.Player.LedgerAuditEmpowerActive ? GreyboxThemeFactory.GoldFlameAccent : primary);
        _auditLedgerButton!.Disabled = !canAudit;
        _auditLedgerButton.AddThemeStyleboxOverride("normal", GreyboxThemeFactory.CreateLedgerButtonStyle(canAudit, snap.Player.LedgerAuditEmpowerActive));

        // 1 号独立绝学槽
        if (snap.UltimateSlot is { CardId: not null } ult)
        {
            bool canCastUlt = snap.Outcome == CombatOutcome.Ongoing
                && snap.Phase == CombatPhase.PlayerTurn
                && ult.IsReady
                && snap.Player.CurrentQi >= ult.Cost;
            string cdNote = ult.IsReady ? "就绪" : $"冷却{ult.CooldownRemaining}T";
            _ultimateButton!.Text = $"绝学:{ult.EffectiveName}({ult.Cost}气·{cdNote})";
            _ultimateButton.Disabled = !canCastUlt;
            _ultimateButton.AddThemeStyleboxOverride("normal", GreyboxThemeFactory.CreateUltimateButtonStyle(canCastUlt, ult.IsReady));
        }
        else
        {
            _ultimateButton!.Text = "绝学槽：未装备";
            _ultimateButton.Disabled = true;
            _ultimateButton.AddThemeStyleboxOverride("normal", GreyboxThemeFactory.CreateUltimateButtonStyle(false, false));
        }

        // Rebuild dynamic enemy & hand cards cleanly
        ClearDynamicWidgets();

        for (int i = 0; i < snap.Enemies.Count; i++)
        {
            EnemySnapshot enemy = snap.Enemies[i];
            var enemyCard = new EnemyViewControl();
            _enemiesContainer!.AddChild(enemyCard);
            enemyCard.EnemySelected += OnEnemySelected;
            string intentText = CardTextFormatter.FormatEnemyIntent(enemy.CurrentIntent, enemy.IsStunned);
            enemyCard.Bind(
                i,
                enemy.EffectiveName,
                enemy.Hp,
                enemy.MaxHp,
                enemy.Block,
                enemy.BoneArmor,
                enemy.Posture,
                enemy.MaxPosture,
                enemy.InternalInjury,
                enemy.IsStunned,
                enemy.VulnerableTurns,
                intentText,
                i == _selectedEnemyIndex,
                corrupted,
                enemy.Debt,
                enemy.PhaseIndex,
                enemy.Strength,
                enemy.Thorns,
                enemy.ActiveAuraId,
                enemy.AuraSuspendedTurns,
                enemy.Definition.Id,
                enemy.Definition.Role,
                mutationRatio);
            _enemyViews.Add(enemyCard);
        }

        _drawPileButton!.Text = $"抽牌 {snap.DrawPile.Count}";
        _discardPileButton!.Text = $"弃牌 {snap.DiscardPile.Count}";
        _exhaustPileButton!.Text = $"消耗 {snap.ExhaustPile.Count}";
        _deckInfoLabel!.Text = $"手牌 {snap.Hand.Count}/10";
        _deckInfoLabel.AddThemeColorOverride("font_color", muted);
        _endTurnButton!.Disabled = snap.Outcome != CombatOutcome.Ongoing || snap.Phase != CombatPhase.PlayerTurn;

        RefreshEmbeddedPotionBar(snap);

        int handCount = snap.Hand.Count;
        for (int h = 0; h < handCount; h++)
        {
            CardInstanceSnapshot cardSnap = snap.Hand[h];
            EffectiveCardView view = _bridge.GetEffectiveCardView(cardSnap, _selectedEnemyIndex);
            var cardWidget = new CardViewControl();
            _handContainer!.AddChild(cardWidget);
            cardWidget.CardPlayRequested += OnCardPlayRequested;
            cardWidget.CardDragStarted += OnCardDragStarted;
            cardWidget.CardDragReleased += OnCardDragReleased;
            cardWidget.CardHovered += OnCardHovered;

            GreyboxThemeFactory.CardVisualStyle style = ResolveCardVisualStyle(view);
            string roleTag = FormatRoleTag(view);
            string statusHint = FormatStatusHint(view, style);
            bool canPlay = snap.Outcome == CombatOutcome.Ongoing
                && snap.Phase == CombatPhase.PlayerTurn
                && !view.Unplayable
                && snap.Player.CurrentQi >= view.Cost;

            cardWidget.Bind(
                view.InstanceId,
                view.Name,
                view.Cost,
                roleTag,
                view.FlavorText,
                statusHint,
                canPlay,
                style,
                corrupted,
                view.PreviewSummary,
                view.PreviewDamage,
                view.BaseDamage,
                view.PreviewBlock,
                view.BaseBlock,
                hotkeyIndex: h + 1,
                rulesDescription: view.RulesDescription,
                keywordIds: view.KeywordIds,
                cardId: view.CardId,
                archetype: cardSnap.Definition.Archetype,
                cardType: view.CardType,
                isUltimate: cardSnap.Definition.CanSlotAsUltimate,
                isPollution: view.IsPollution,
                isPurifyAwakened: view.IsPurifyAwakened,
                mutationAmount: mutationRatio);
            float fanAngle = handCount >= 3 ? Mathf.Lerp(-3.2f, 3.2f, h / (float)(handCount - 1)) : 0f;
            cardWidget.SetFanPose(fanAngle);
            _cardViews.Add(cardWidget);
        }

        if (_isEmbeddedRunMode && !_embeddedEndNotified && snap.Outcome != CombatOutcome.Ongoing)
        {
            _embeddedEndNotified = true;
            _onEmbeddedCombatEnded?.Invoke();
        }

        // Refresh combat event log
        foreach (Node child in _logContainer!.GetChildren())
        {
            child.QueueFree();
        }
        foreach (string line in _bridge.RecentLogLines.TakeLast(14))
        {
            var logLine = new Label
            {
                Text = line,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            logLine.AddThemeFontSizeOverride("font_size", 11);
            logLine.AddThemeColorOverride("font_color", muted);
            _logContainer.AddChild(logLine);
        }
    }

    private static GreyboxThemeFactory.CardVisualStyle ResolveCardVisualStyle(EffectiveCardView view)
    {
        if (view.IsPollution) return GreyboxThemeFactory.CardVisualStyle.PollutionTainted;
        if (view.ComboHighlightFinisher) return GreyboxThemeFactory.CardVisualStyle.ComboFinisherFlame;
        if (view.ComboHighlightChainer) return GreyboxThemeFactory.CardVisualStyle.ComboChainerCyan;
        if (view.IsPurifyAwakened) return GreyboxThemeFactory.CardVisualStyle.PurifyVermilion;
        if (view.IsCorrupted) return GreyboxThemeFactory.CardVisualStyle.CorruptedBlood;
        if (view.ComboHighlightOpener) return GreyboxThemeFactory.CardVisualStyle.ComboOpenerReady;
        return GreyboxThemeFactory.CardVisualStyle.NormalPaper;
    }

    private static string FormatLocalizedIntent(string name, string? style, int damage, int hits, int block)
    {
        string styleCn = style?.ToUpperInvariant() switch
        {
            "HARD" => "刚",
            "FAST" => "快",
            "BUFF" => "蓄",
            "TOXIC" => "毒",
            _ => style ?? string.Empty
        };

        if (damage > 0)
        {
            string hitsPart = hits > 1 ? $"×{hits}" : string.Empty;
            string blockPart = block > 0 ? $" · 架+{block}" : string.Empty;
            return $"⚔ {name} {damage}{hitsPart} [{styleCn}]{blockPart}";
        }

        if (block > 0)
        {
            return $"🛡 {name} · 架+{block}";
        }

        return $"✦ {name} [{styleCn}]";
    }

    private static string FormatRoleTag(EffectiveCardView view)
    {
        if (view.IsPollution) return view.RuntimeCounter > 0 ? $"污染(孵{view.RuntimeCounter}/2)" : "污染";
        var parts = new List<string>(2);
        string comboCn = view.ComboRole switch
        {
            ComboRole.Opener => "一·起手",
            ComboRole.Chainer => "二·承接",
            ComboRole.Finisher => "三·收势",
            _ => string.Empty
        };
        if (!string.IsNullOrEmpty(comboCn)) parts.Add(comboCn);

        if (view.ParryStyle == ParryStyle.Soft) parts.Add("柔破刚");
        else if (view.ParryStyle == ParryStyle.Hard) parts.Add("刚破快");

        if (parts.Count == 0)
        {
            string typeCn = CardTextFormatter.FormatCardTypeCn(view.CardType);
            if (!string.IsNullOrEmpty(typeCn)) parts.Add(typeCn);
        }

        return string.Join(" · ", parts);
    }

    private static string FormatStatusHint(EffectiveCardView view, GreyboxThemeFactory.CardVisualStyle style) => style switch
    {
        GreyboxThemeFactory.CardVisualStyle.ComboChainerCyan => "青色墨环·连招",
        GreyboxThemeFactory.CardVisualStyle.ComboFinisherFlame => "炽金墨焰·收势",
        GreyboxThemeFactory.CardVisualStyle.PurifyVermilion => "炽白朱砂·去魅",
        GreyboxThemeFactory.CardVisualStyle.CorruptedBlood => "高窥真·异化",
        GreyboxThemeFactory.CardVisualStyle.PollutionTainted => "不可打出",
        GreyboxThemeFactory.CardVisualStyle.ComboOpenerReady => "可起手",
        _ => string.Empty
    };

    private CardInstanceSnapshot? FindInHand(string cardId)
    {
        return _bridge?.GetSnapshot().Hand.FirstOrDefault(c => c.Definition.Id == cardId);
    }

    private void ClearDynamicWidgets()
    {
        foreach (CardViewControl cv in _cardViews)
        {
            if (GodotObject.IsInstanceValid(cv))
            {
                cv.CardPlayRequested -= OnCardPlayRequested;
                cv.CardDragStarted -= OnCardDragStarted;
                cv.CardDragReleased -= OnCardDragReleased;
                cv.CardHovered -= OnCardHovered;
                cv.QueueFree();
            }
        }
        _cardViews.Clear();
        _keywordTooltip?.HideKeywords();

        foreach (EnemyViewControl ev in _enemyViews)
        {
            if (GodotObject.IsInstanceValid(ev))
            {
                ev.EnemySelected -= OnEnemySelected;
                ev.QueueFree();
            }
        }
        _enemyViews.Clear();
    }

    private void OnBridgeEventConsumed(long sequence, int turnNumber, string eventType, string summary)
    {
        // View refreshes are coalesced per user command in RefreshView().
    }

    private void OnCardPlayRequested(int cardInstanceId)
    {
        if (_bridge is null || !_bridge.HasActiveCombat) return;
        CardInstanceSnapshot? card = _bridge.GetSnapshot().Hand.FirstOrDefault(c => c.InstanceId == cardInstanceId);
        if (card is null) return;

        EffectiveCardView view = _bridge.GetEffectiveCardView(card, _selectedEnemyIndex);
        int? target = view.RequiresEnemyTarget ? _selectedEnemyIndex : null;
        CommandResult res = _bridge.PlayCard(cardInstanceId, target);
        if (res.Accepted) SpawnEventPopups(res.Events);
        RefreshView();
    }

    private void OnCardHovered(int cardInstanceId, bool isHovered)
    {
        if (!isHovered)
        {
            _keywordTooltip?.HideKeywords();
            return;
        }
        CardViewControl? cv = _cardViews.FirstOrDefault(c => c.CardInstanceId == cardInstanceId);
        if (cv is not null)
        {
            _keywordTooltip?.ShowKeywords(cv.KeywordIds, cv.GlobalPosition, GetViewportRect().Size);
        }
    }

    private void OnCardDragStarted(int cardInstanceId, Vector2 globalPos)
    {
        if (_bridge is null || !_bridge.HasActiveCombat) return;
        _draggingCardId = cardInstanceId;
        _dragOriginGlobal = globalPos;
    }

    private void OnCardDragReleased(int cardInstanceId, Vector2 globalPos)
    {
        if (_draggingCardId != cardInstanceId) return;
        CancelDrag();

        if (_bridge is null || !_bridge.HasActiveCombat) return;
        CardInstanceSnapshot? card = _bridge.GetSnapshot().Hand.FirstOrDefault(c => c.InstanceId == cardInstanceId);
        if (card is null) return;

        EffectiveCardView view = _bridge.GetEffectiveCardView(card, _selectedEnemyIndex);
        if (view.RequiresEnemyTarget)
        {
            int? dropEnemy = FindEnemyIndexUnderPoint(globalPos);
            if (dropEnemy.HasValue)
            {
                _selectedEnemyIndex = dropEnemy.Value;
                CommandResult res = _bridge.PlayCard(cardInstanceId, dropEnemy.Value);
                if (res.Accepted) SpawnEventPopups(res.Events);
                RefreshView();
            }
        }
        else if (_handPanel is not null && globalPos.Y < _handPanel.GetGlobalRect().Position.Y + 20f)
        {
            CommandResult res = _bridge.PlayCard(cardInstanceId, null);
            if (res.Accepted) SpawnEventPopups(res.Events);
            RefreshView();
        }
    }

    private void CancelDrag()
    {
        _draggingCardId = null;
        _targetingArrow?.HideArrow();
    }

    private int? FindEnemyIndexUnderPoint(Vector2 globalPos)
    {
        for (int i = 0; i < _enemyViews.Count; i++)
        {
            if (GodotObject.IsInstanceValid(_enemyViews[i]) && _enemyViews[i].GetGlobalRect().HasPoint(globalPos))
            {
                return _enemyViews[i].EnemyIndex;
            }
        }
        return null;
    }

    private void RefreshCardPreviewsOnly()
    {
        if (_bridge is null || !_bridge.HasActiveCombat) return;
        CombatSnapshot snap = _bridge.GetSnapshot();
        bool corrupted = snap.Player.IsCorruptedTier;
        for (int i = 0; i < _cardViews.Count && i < snap.Hand.Count; i++)
        {
            EffectiveCardView view = _bridge.GetEffectiveCardView(snap.Hand[i], _selectedEnemyIndex);
            GreyboxThemeFactory.CardVisualStyle style = ResolveCardVisualStyle(view);
            bool canPlay = snap.Outcome == CombatOutcome.Ongoing
                && snap.Phase == CombatPhase.PlayerTurn
                && !view.Unplayable
                && snap.Player.CurrentQi >= view.Cost;
            _cardViews[i].Bind(
                view.InstanceId,
                view.Name,
                view.Cost,
                FormatRoleTag(view),
                view.FlavorText,
                FormatStatusHint(view, style),
                canPlay,
                style,
                corrupted,
                view.PreviewSummary,
                view.PreviewDamage,
                view.BaseDamage,
                view.PreviewBlock,
                view.BaseBlock,
                hotkeyIndex: i + 1,
                rulesDescription: view.RulesDescription,
                keywordIds: view.KeywordIds,
                cardId: view.CardId,
                archetype: snap.Hand[i].Definition.Archetype,
                cardType: view.CardType,
                isUltimate: snap.Hand[i].Definition.CanSlotAsUltimate,
                isPollution: view.IsPollution,
                isPurifyAwakened: view.IsPurifyAwakened,
                mutationAmount: Mathf.Clamp(snap.Player.Insight / (float)Mathf.Max(1, snap.Player.InsightThreshold), 0f, 1f));
        }
    }

    private void OpenPileModal(string title, bool isDrawPile, bool isDiscard)
    {
        if (_bridge is null || !_bridge.HasActiveCombat || _pileModalPanel is null || _pileModalList is null || _pileModalTitle is null)
            return;

        CombatSnapshot snap = _bridge.GetSnapshot();
        IReadOnlyList<CardInstanceSnapshot> source = isDrawPile
            ? snap.DrawPile.OrderBy(c => c.Definition.Id, StringComparer.Ordinal).ThenBy(c => c.InstanceId).ToArray()
            : isDiscard
                ? snap.DiscardPile
                : snap.ExhaustPile;

        _pileModalTitle.Text = $"{title}（共 {source.Count} 张）";
        foreach (Node child in _pileModalList.GetChildren())
        {
            _pileModalList.RemoveChild(child);
            child.QueueFree();
        }

        if (source.Count == 0)
        {
            _pileModalList.AddChild(new Label { Text = "（当前为空）" });
        }
        else
        {
            foreach (CardInstanceSnapshot card in source)
            {
                EffectiveCardView view = _bridge.GetEffectiveCardView(card, _selectedEnemyIndex);
                string desc = string.IsNullOrWhiteSpace(view.RulesDescription) ? view.PreviewSummary : view.RulesDescription;
                _pileModalList.AddChild(new Label
                {
                    Text = $"[{view.Cost}气] {view.Name}（{FormatRoleTag(view)}）— {desc}",
                    AutowrapMode = TextServer.AutowrapMode.WordSmart
                });
            }
        }

        _pileModalPanel.Visible = true;
    }

    private void ToggleFastMode()
    {
        _fastMode = !_fastMode;
        if (_fastModeButton is not null)
        {
            _fastModeButton.Text = _fastMode ? "极速 [F]" : "常速 [F]";
        }
    }

    private void OnDebugModeChanged(bool _)
    {
        ApplyEmbeddedModeVisibility();
        RefreshView();
    }

    private void ApplyEmbeddedModeVisibility()
    {
        bool showDebugSandbox = !_isEmbeddedRunMode || GameDebugMode.IsEnabled;
        if (_titleLabel is not null) _titleLabel.Visible = !_isEmbeddedRunMode;
        if (_tutorialButton is not null) _tutorialButton.Visible = !_isEmbeddedRunMode;
        if (_resetNormalButton is not null) _resetNormalButton.Visible = showDebugSandbox;
        if (_resetThresholdButton is not null) _resetThresholdButton.Visible = showDebugSandbox;
        if (_archetypeQingChengButton is not null) _archetypeQingChengButton.Visible = showDebugSandbox;
        if (_archetypeCommonerButton is not null) _archetypeCommonerButton.Visible = showDebugSandbox;
        if (_bossQingFengButton is not null) _bossQingFengButton.Visible = showDebugSandbox;
        if (_bossXuanJiZiButton is not null) _bossXuanJiZiButton.Visible = showDebugSandbox;
        if (_embeddedBotButton is not null) _embeddedBotButton.Visible = _isEmbeddedRunMode && GameDebugMode.IsEnabled;
        if (_potionBarContainer is not null) _potionBarContainer.Visible = _isEmbeddedRunMode;
    }

    private void RefreshEmbeddedPotionBar(CombatSnapshot snap)
    {
        if (!_isEmbeddedRunMode || _potionBarContainer is null || _getRunPotions is null) return;
        foreach (Node child in _potionBarContainer.GetChildren())
        {
            _potionBarContainer.RemoveChild(child);
            child.QueueFree();
        }

        IReadOnlyList<string> potions = _getRunPotions();
        bool canAct = snap.Outcome == CombatOutcome.Ongoing && snap.Phase == CombatPhase.PlayerTurn;
        for (int i = 0; i < potions.Count; i++)
        {
            int slotIdx = i;
            if (!PotionCatalog.TryGet(potions[i], out PotionDefinition? def) || def is null) continue;
            var btn = new Button
            {
                Text = $"丹:{def.Name}",
                TooltipText = def.Description,
                Disabled = !canAct,
                CustomMinimumSize = new Vector2(72, 26)
            };
            btn.Pressed += () =>
            {
                if (_onUseRunPotion is not null && _onUseRunPotion(slotIdx, def.RequiresEnemyTarget ? _selectedEnemyIndex : null))
                {
                    RefreshView();
                }
            };
            _potionBarContainer.AddChild(btn);
        }
    }

    private void OnEmbeddedBotPressed()
    {
        _onEmbeddedBotAuto?.Invoke();
    }

    private void PlayScreenShake(float intensity)
    {
        if (DisplayServer.GetName() == "headless" || _rootBackdrop is null || !IsInsideTree()) return;
        float step = _fastMode ? 0.025f : 0.04f;
        Tween shake = CreateTween();
        shake.TweenProperty(_rootBackdrop, "position", new Vector2(intensity, -intensity * 0.5f), step);
        shake.TweenProperty(_rootBackdrop, "position", new Vector2(-intensity * 0.8f, intensity * 0.4f), step);
        shake.TweenProperty(_rootBackdrop, "position", new Vector2(intensity * 0.4f, 0f), step);
        shake.TweenProperty(_rootBackdrop, "position", Vector2.Zero, step);
    }

    private void SpawnEventPopups(IReadOnlyList<CombatEvent> events)
    {
        if (DisplayServer.GetName() == "headless" || events.Count == 0) return;

        float duration = _fastMode ? 0.30f : 0.72f;
        int offset = 0;
        bool heroLunged = false;
        float maxShake = 0f;

        CombatSnapshot? snap = _bridge?.HasActiveCombat == true ? _bridge.GetSnapshot() : null;

        foreach (CombatEvent evt in events)
        {
            string? text = null;
            Color color = new Color("ffdd77");
            Vector2 anchor = new Vector2(Size.X * 0.5f - 60f, Size.Y * 0.34f);

            switch (evt)
            {
                case CardPlayedEvent:
                case UltimateCastEvent:
                    if (!heroLunged)
                    {
                        heroLunged = true;
                        _playerStage?.PlayAttackLunge(_fastMode);
                    }
                    if (evt is UltimateCastEvent) maxShake = Mathf.Max(maxShake, 9f);
                    break;

                case LedgerAuditedEvent audit:
                    if (!heroLunged)
                    {
                        heroLunged = true;
                        _playerStage?.PlayAttackLunge(_fastMode);
                    }
                    text = audit.BurnedPollutionCount > 0
                        ? $"✦ 核对账目 · 焚毁{audit.BurnedPollutionCount}张 · 穿甲+{audit.BonusTrueDamage} ✦"
                        : $"✦ 核对账目 · 下次攻击穿甲+{audit.BonusTrueDamage} ✦";
                    color = GreyboxThemeFactory.GoldFlameAccent;
                    maxShake = Mathf.Max(maxShake, 9f);
                    break;

                case DamageDealtEvent dmg:
                    bool targetIsPlayer = dmg.TargetId == "player";
                    if (targetIsPlayer)
                    {
                        _playerStage?.PlayHitReaction(dmg.HpLoss == 0, _fastMode);
                        anchor = _playerStage is not null
                            ? _playerStage.GlobalPosition + new Vector2(_playerStage.Size.X * 0.35f, 40f)
                            : anchor;
                        if (snap is not null)
                        {
                            int attackerIdx = FindEnemyIndexById(snap, dmg.SourceId);
                            if (attackerIdx >= 0 && attackerIdx < _enemyViews.Count)
                                _enemyViews[attackerIdx].PlayAttackLunge(_fastMode);
                        }
                    }
                    else if (snap is not null)
                    {
                        int enemyIdx = FindEnemyIndexById(snap, dmg.TargetId);
                        if (enemyIdx >= 0 && enemyIdx < _enemyViews.Count)
                        {
                            _enemyViews[enemyIdx].PlayHitReaction(dmg.HpLoss == 0, staggered: false, _fastMode);
                            anchor = _enemyViews[enemyIdx].GlobalPosition + new Vector2(_enemyViews[enemyIdx].Size.X * 0.3f, 45f);
                        }
                    }

                    text = dmg.HpLoss > 0 ? $"-{dmg.HpLoss}" : "格挡！";
                    color = dmg.HpLoss > 0 ? new Color("ff5c5c") : GreyboxThemeFactory.CyanInkAccent;
                    if (dmg.HpLoss >= 10) maxShake = Mathf.Max(maxShake, 7f);
                    break;

                case BlockGainedEvent blk when blk.Amount > 0 && blk.TargetId == "player":
                    text = $"+{blk.Amount} 架势";
                    color = GreyboxThemeFactory.CyanInkAccent;
                    anchor = _playerStage is not null
                        ? _playerStage.GlobalPosition + new Vector2(_playerStage.Size.X * 0.35f, 70f)
                        : anchor;
                    break;

                case StaggerBreakTriggeredEvent stag:
                    text = "✦ 门户大开！✦";
                    color = GreyboxThemeFactory.GoldFlameAccent;
                    maxShake = Mathf.Max(maxShake, 11f);
                    if (snap is not null)
                    {
                        int eIdx = FindEnemyIndexById(snap, stag.EnemyId);
                        if (eIdx >= 0 && eIdx < _enemyViews.Count)
                        {
                            _enemyViews[eIdx].PlayHitReaction(blocked: false, staggered: true, _fastMode);
                            anchor = _enemyViews[eIdx].GlobalPosition + new Vector2(20f, 30f);
                        }
                    }
                    break;

                case InsightTierChangedEvent tier:
                    text = tier.IsCorruptedTier ? "【窥真破 60 · 画皮剥落！】" : "【心神回明】";
                    color = GreyboxThemeFactory.CrimsonFlameAccent;
                    maxShake = Mathf.Max(maxShake, 10f);
                    break;
            }

            if (text is null) continue;

            var popup = new Label
            {
                Text = text,
                ZIndex = 95,
                GlobalPosition = anchor + new Vector2(0f, offset * 24f)
            };
            popup.AddThemeFontSizeOverride("font_size", 18);
            popup.AddThemeColorOverride("font_color", color);
            AddChild(popup);
            offset++;

            Tween tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(popup, "global_position:y", popup.GlobalPosition.Y - 46f, duration)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(popup, "modulate:a", 0f, duration);
            tween.Chain().TweenCallback(Callable.From(() =>
            {
                if (GodotObject.IsInstanceValid(popup)) popup.QueueFree();
            }));
        }

        if (maxShake > 0f)
        {
            PlayScreenShake(maxShake);
        }
    }

    private static int FindEnemyIndexById(CombatSnapshot snap, string enemyId)
    {
        for (int i = 0; i < snap.Enemies.Count; i++)
        {
            if (snap.Enemies[i].EnemyId == enemyId) return i;
        }
        return -1;
    }

    private void OnEnemySelected(int enemyIndex)
    {
        _selectedEnemyIndex = enemyIndex;
        RefreshView();
    }

    private void OnAuditLedgerPressed()
    {
        if (_bridge is null || !_bridge.HasActiveCombat) return;
        CommandResult res = _bridge.AuditLedger();
        RefreshView();
        if (res.Accepted) SpawnEventPopups(res.Events);
    }

    private void OnEndTurnPressed()
    {
        if (_bridge is null || !_bridge.HasActiveCombat) return;
        CommandResult res = _bridge.EndPlayerTurn();
        RefreshView();
        if (res.Accepted) SpawnEventPopups(res.Events);
    }

    public void PreviewInsightTierForShowcase(int insight)
    {
        if (_bridge is null) return;
        var (baseCards, act1Enemies) = _bridge.LoadSprint2Catalogs();
        string enemiesJson = Godot.FileAccess.GetFileAsString("res://Data/enemies_act1.json");
        EnemyCatalog fullAct1 = JsonDataLoader.LoadEnemiesFromJson(enemiesJson);
        EnemyDefinition swordBoy = fullAct1.EnemiesById["enemy_01_sword_boy"];
        EnemyDefinition sweeper = fullAct1.EnemiesById["enemy_03_sweeper"];
        var deck = baseCards.StarterDeckCardIds.Select(id => baseCards.CardsById[id]).ToList();
        _bridge.StartCombat(
            seed: 202602,
            starterDeck: deck,
            enemies: new[] { swordBoy, sweeper },
            playerMaxHp: 60,
            baseQiPerTurn: 3,
            cardsPerTurn: 5,
            initialInsight: insight,
            insightThreshold: 60,
            cardCatalog: baseCards,
            enemyCatalog: fullAct1);
        _selectedEnemyIndex = 0;
        RefreshView();
    }

    private void OnResetNormalPressed()
    {
        if (_bridge is null) return;
        _selectedEnemyIndex = 0;
        _bridge.StartSprint2InteractiveCombat(202602, initialInsight: 0);
        RefreshView();
    }

    private void OnResetThresholdPressed()
    {
        if (_bridge is null) return;
        _selectedEnemyIndex = 0;
        _bridge.StartSprint2InteractiveCombat(202602, initialInsight: 60);
        RefreshView();
    }

    private void OnArchetypeQingChengPressed()
    {
        if (_bridge is null) return;
        _selectedEnemyIndex = 0;
        _bridge.StartSprint3ArchetypeCombat("QINGCHENG", seed: 202603, initialInsight: 0);
        RefreshView();
    }

    private void OnArchetypeCommonerPressed()
    {
        if (_bridge is null) return;
        _selectedEnemyIndex = 0;
        _bridge.StartSprint3ArchetypeCombat("COMMONER", seed: 202603, initialInsight: 0);
        RefreshView();
    }

    private void OnUltimatePressed()
    {
        if (_bridge is null || !_bridge.HasActiveCombat) return;
        CombatSnapshot snap = _bridge.GetSnapshot();
        int? target = (snap.UltimateSlot?.RequiresEnemyTarget ?? false) ? _selectedEnemyIndex : null;
        CommandResult res = _bridge.CastUltimate(target);
        RefreshView();
        if (res.Accepted) SpawnEventPopups(res.Events);
    }

    private void OnBossQingFengPressed()
    {
        if (_bridge is null) return;
        _selectedEnemyIndex = 0;
        _bridge.StartAct1BossCombat("boss_08_qingfeng", seed: 202604, initialInsight: 65);
        RefreshView();
    }

    private void OnBossXuanJiZiPressed()
    {
        if (_bridge is null) return;
        _selectedEnemyIndex = 0;
        _bridge.StartAct1BossCombat("boss_09_xuanjizi", seed: 202604, initialInsight: 65);
        RefreshView();
    }

    /// <summary>
    /// Variant-safe Sprint 3 headless verifier called by TestGreyboxUiLayout.gd.
    /// Verifies QingCheng/Commoner archetype switching, KungFu slot display, Ultimate slot cast, and Enemy Debt display.
    /// </summary>
    public Godot.Collections.Dictionary RunSprint3DemoAndAssertState()
    {
        var result = new Godot.Collections.Dictionary
        {
            ["ok"] = false,
            ["kungFuDisplayed"] = false,
            ["ultimateCast"] = false,
            ["commonerDebtApplied"] = false,
            ["stateHash"] = "",
            ["error"] = ""
        };

        try
        {
            if (_bridge is null)
            {
                result["error"] = "CombatEventBridge is not initialized.";
                return result;
            }

            // 1) Switch to QingCheng archetype -> verify Main/Sub KungFu & Ultimate cast
            CommandResult rQc = _bridge.StartSprint3ArchetypeCombat("QINGCHENG", seed: 202603, initialInsight: 0);
            if (!rQc.Accepted)
            {
                result["error"] = $"StartSprint3ArchetypeCombat(QINGCHENG) failed: {rQc.RejectionReason}";
                return result;
            }
            _selectedEnemyIndex = 0;
            RefreshView();

            CombatSnapshot qcSnap = _bridge.GetSnapshot();
            bool kungFuOk = qcSnap.MainKungFu is not null
                && qcSnap.SubKungFu is not null
                && (_playerStage?.DisplayedKungFuText.Contains(qcSnap.MainKungFu.EffectiveName) ?? false);
            result["kungFuDisplayed"] = kungFuOk;

            CommandResult rUlt = _bridge.CastUltimate(0);
            RefreshView();
            bool ultOk = rUlt.Accepted
                && rUlt.Events.OfType<UltimateCastEvent>().Any()
                && !_bridge.GetSnapshot().UltimateSlot!.IsReady;
            result["ultimateCast"] = ultOk;

            // 2) Switch to Commoner archetype -> kf_jiaofu sub slot applies initial Debt to an enemy
            CommandResult rSj = _bridge.StartSprint3ArchetypeCombat("COMMONER", seed: 202603, initialInsight: 0);
            if (!rSj.Accepted)
            {
                result["error"] = $"StartSprint3ArchetypeCombat(COMMONER) failed: {rSj.RejectionReason}";
                return result;
            }
            _selectedEnemyIndex = 0;
            RefreshView();

            bool debtOk = _bridge.GetSnapshot().Enemies.Any(e => e.Debt > 0);
            result["commonerDebtApplied"] = debtOk;

            string hash = _bridge.ComputeStateHash();
            result["stateHash"] = hash;

            bool allOk = kungFuOk && ultOk && debtOk;
            result["ok"] = allOk;
            if (!allOk)
            {
                result["error"] = $"Sprint 3 UI assertion mismatch: kungFu={kungFuOk}, ult={ultOk}, debt={debtOk}";
            }
            return result;
        }
        catch (Exception ex)
        {
            result["error"] = $"{ex.GetType().Name}: {ex.Message}";
            return result;
        }
    }

    private static CardDefinition CreateInsightGlimpseCard()
    {
        var normalState = new CardStateDefinition(
            name: "窥见星隙",
            flavorText: "抬头望见道观檐角裂开一道墨缝，窥真+4并塞入1张呓语。",
            artOverlayId: "art_demo_glimpse",
            cost: 0,
            effects: new[]
            {
                new CardEffectDefinition("MODIFY_INSIGHT", "SELF", 4, 4),
                new CardEffectDefinition("INJECT_CARD", "SELF", 0, 0, cardId: "pol_whisper", zone: "HAND", count: 1)
            });

        return new CardDefinition(
            id: "demo_insight_glimpse",
            archetype: "NONE",
            rarity: "BASIC",
            cardType: "SKILL",
            comboRole: "NONE",
            parryStyle: "NONE",
            canSlotAsUltimate: false,
            corruptionBehavior: "NONE",
            normalState: normalState,
            altState: null);
    }
}
