using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using WenJianLu.Core.Data;
using WenJianLu.Core.Deck;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;

/// <summary>
/// Interactive Sprint 2 greybox combat UI controller built with responsive Godot Control containers.
/// Strictly presentation-only: sends commands via <see cref="CombatEventBridge"/> and refreshes views
/// from immutable <see cref="CombatSnapshot"/> and <see cref="EffectiveCardView"/>.
/// </summary>
public partial class CombatGreyboxController : Control
{
    private CombatEventBridge? _bridge;
    private PanelContainer? _rootBackdrop;
    private PanelContainer? _topBarPanel;
    private PanelContainer? _playerPanel;
    private PanelContainer? _enemiesPanel;
    private PanelContainer? _logPanel;
    private PanelContainer? _handPanel;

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

    private VBoxContainer? _enemiesContainer;
    private VBoxContainer? _logContainer;
    private Label? _deckInfoLabel;
    private Button? _endTurnButton;
    private HBoxContainer? _handContainer;

    private readonly List<CardViewControl> _cardViews = new();
    private readonly List<EnemyViewControl> _enemyViews = new();
    private int _selectedEnemyIndex;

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

        if (!_bridge.HasActiveCombat)
        {
            _bridge.StartSprint2InteractiveCombat(202602, initialInsight: 0);
            RefreshView();
        }
    }

    public override void _ExitTree()
    {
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
        _rootBackdrop = new PanelContainer { Name = "RootBackdrop" };
        _rootBackdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_rootBackdrop);

        var margin = new MarginContainer { Name = "RootMargin" };
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_bottom", 12);
        _rootBackdrop.AddChild(margin);

        var mainVBox = new VBoxContainer { Name = "MainLayout" };
        mainVBox.AddThemeConstantOverride("separation", 10);
        margin.AddChild(mainVBox);

        // 1. Top Bar
        _topBarPanel = new PanelContainer { Name = "TopBarPanel", CustomMinimumSize = new Vector2(0, 58) };
        mainVBox.AddChild(_topBarPanel);

        var topHBox = new HBoxContainer { Name = "TopBarHBox" };
        topHBox.AddThemeConstantOverride("separation", 8);
        _topBarPanel.AddChild(topHBox);

        _titleLabel = new Label { Text = "《问剑录》灰盒验证" };
        _titleLabel.AddThemeFontSizeOverride("font_size", 15);
        topHBox.AddChild(_titleLabel);

        _turnLabel = new Label { Text = "第 1 回合" };
        _turnLabel.AddThemeFontSizeOverride("font_size", 13);
        topHBox.AddChild(_turnLabel);

        var insightBox = new HBoxContainer();
        insightBox.AddThemeConstantOverride("separation", 6);
        insightBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        topHBox.AddChild(insightBox);

        _insightLabel = new Label { Text = "窥真 0/60 [画皮]" };
        _insightLabel.AddThemeFontSizeOverride("font_size", 12);
        insightBox.AddChild(_insightLabel);

        _insightBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 100,
            Value = 0,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(84, 16),
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        insightBox.AddChild(_insightBar);

        _comboLabel = new Label { Text = "连招：待起手" };
        _comboLabel.AddThemeFontSizeOverride("font_size", 12);
        topHBox.AddChild(_comboLabel);

        _archetypeQingChengButton = new Button { Text = "青城剑脉", CustomMinimumSize = new Vector2(76, 28) };
        _archetypeQingChengButton.Pressed += OnArchetypeQingChengPressed;
        topHBox.AddChild(_archetypeQingChengButton);

        _archetypeCommonerButton = new Button { Text = "凡人市井", CustomMinimumSize = new Vector2(76, 28) };
        _archetypeCommonerButton.Pressed += OnArchetypeCommonerPressed;
        topHBox.AddChild(_archetypeCommonerButton);

        _resetNormalButton = new Button { Text = "画皮局", CustomMinimumSize = new Vector2(66, 28) };
        _resetNormalButton.Pressed += OnResetNormalPressed;
        topHBox.AddChild(_resetNormalButton);

        _resetThresholdButton = new Button { Text = "高窥真60", CustomMinimumSize = new Vector2(76, 28) };
        _resetThresholdButton.Pressed += OnResetThresholdPressed;
        topHBox.AddChild(_resetThresholdButton);

        // 2. Arena (Player | Enemies | Combat Log)
        var arenaHBox = new HBoxContainer { Name = "ArenaHBox", SizeFlagsVertical = SizeFlags.ExpandFill };
        arenaHBox.AddThemeConstantOverride("separation", 12);
        mainVBox.AddChild(arenaHBox);

        // 2A. Player Panel
        _playerPanel = new PanelContainer
        {
            Name = "PlayerPanel",
            CustomMinimumSize = new Vector2(270, 0),
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        arenaHBox.AddChild(_playerPanel);

        var playerScroll = new ScrollContainer
        {
            Name = "PlayerScroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _playerPanel.AddChild(playerScroll);

        var playerVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        playerVBox.AddThemeConstantOverride("separation", 6);
        playerScroll.AddChild(playerVBox);

        var playerHeader = new Label { Text = "无名苦力（讨薪人）" };
        playerHeader.AddThemeFontSizeOverride("font_size", 16);
        playerVBox.AddChild(playerHeader);

        _playerStatsLabel = new Label { Text = "气血 60/60 | 架势 0" };
        _playerStatsLabel.AddThemeFontSizeOverride("font_size", 14);
        playerVBox.AddChild(_playerStatsLabel);

        _playerResourcesLabel = new Label { Text = "真气 3/3 | 剑意 0 | 内伤 0" };
        _playerResourcesLabel.AddThemeFontSizeOverride("font_size", 13);
        playerVBox.AddChild(_playerResourcesLabel);

        _playerParryLabel = new Label
        {
            Text = "活跃招架：无",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _playerParryLabel.AddThemeFontSizeOverride("font_size", 12);
        playerVBox.AddChild(_playerParryLabel);

        playerVBox.AddChild(new HSeparator());

        _ledgerStatusLabel = new Label
        {
            Text = "工钱账本：怨念 0/3",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _ledgerStatusLabel.AddThemeFontSizeOverride("font_size", 13);
        playerVBox.AddChild(_ledgerStatusLabel);

        _auditLedgerButton = new Button
        {
            Text = "【核对账目】(消耗1怨念)",
            CustomMinimumSize = new Vector2(0, 32),
            FocusMode = FocusModeEnum.All
        };
        _auditLedgerButton.Pressed += OnAuditLedgerPressed;
        playerVBox.AddChild(_auditLedgerButton);

        playerVBox.AddChild(new HSeparator());

        _kungFuStatusLabel = new Label
        {
            Text = "丹田内功：未装备",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _kungFuStatusLabel.AddThemeFontSizeOverride("font_size", 12);
        playerVBox.AddChild(_kungFuStatusLabel);

        _ultimateButton = new Button
        {
            Text = "1号绝学槽：未装备",
            CustomMinimumSize = new Vector2(0, 34),
            FocusMode = FocusModeEnum.All,
            Disabled = true
        };
        _ultimateButton.Pressed += OnUltimatePressed;
        playerVBox.AddChild(_ultimateButton);

        playerVBox.AddChild(new HSeparator());

        _bossQingFengButton = new Button
        {
            Text = "试玩Boss：清风道长(高窥真)",
            CustomMinimumSize = new Vector2(0, 28),
            FocusMode = FocusModeEnum.All
        };
        _bossQingFengButton.Pressed += OnBossQingFengPressed;
        playerVBox.AddChild(_bossQingFengButton);

        _bossXuanJiZiButton = new Button
        {
            Text = "试玩Boss：玄机子(高窥真)",
            CustomMinimumSize = new Vector2(0, 28),
            FocusMode = FocusModeEnum.All
        };
        _bossXuanJiZiButton.Pressed += OnBossXuanJiZiPressed;
        playerVBox.AddChild(_bossXuanJiZiButton);

        // 2B. Enemies Panel
        _enemiesPanel = new PanelContainer
        {
            Name = "EnemiesPanel",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        arenaHBox.AddChild(_enemiesPanel);

        var enemiesScroll = new ScrollContainer
        {
            Name = "EnemiesScroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _enemiesPanel.AddChild(enemiesScroll);

        _enemiesContainer = new VBoxContainer
        {
            Name = "EnemiesVBox",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _enemiesContainer.AddThemeConstantOverride("separation", 8);
        enemiesScroll.AddChild(_enemiesContainer);

        // 2C. Combat Log Panel
        _logPanel = new PanelContainer
        {
            Name = "LogPanel",
            CustomMinimumSize = new Vector2(300, 0),
            SizeFlagsHorizontal = SizeFlags.ShrinkEnd,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        arenaHBox.AddChild(_logPanel);

        var logVBox = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        logVBox.AddThemeConstantOverride("separation", 6);
        _logPanel.AddChild(logVBox);

        var logHeader = new Label { Text = "战斗事件流 (CombatEvent)" };
        logHeader.AddThemeFontSizeOverride("font_size", 14);
        logVBox.AddChild(logHeader);

        var logScroll = new ScrollContainer
        {
            Name = "LogScroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        logVBox.AddChild(logScroll);

        _logContainer = new VBoxContainer
        {
            Name = "LogLines",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _logContainer.AddThemeConstantOverride("separation", 2);
        logScroll.AddChild(_logContainer);

        // 3. Hand & Action Bar
        _handPanel = new PanelContainer
        {
            Name = "HandPanel",
            CustomMinimumSize = new Vector2(0, 210),
            SizeFlagsVertical = SizeFlags.ShrinkEnd
        };
        mainVBox.AddChild(_handPanel);

        var handVBox = new VBoxContainer();
        handVBox.AddThemeConstantOverride("separation", 8);
        _handPanel.AddChild(handVBox);

        var handHeaderHBox = new HBoxContainer();
        handHeaderHBox.AddThemeConstantOverride("separation", 12);
        handVBox.AddChild(handHeaderHBox);

        _deckInfoLabel = new Label
        {
            Text = "抽牌堆 0 | 弃牌堆 0 | 消耗堆 0",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _deckInfoLabel.AddThemeFontSizeOverride("font_size", 13);
        handHeaderHBox.AddChild(_deckInfoLabel);

        _endTurnButton = new Button
        {
            Text = "结束回合",
            CustomMinimumSize = new Vector2(120, 32),
            FocusMode = FocusModeEnum.All
        };
        _endTurnButton.Pressed += OnEndTurnPressed;
        handHeaderHBox.AddChild(_endTurnButton);

        var handScroll = new ScrollContainer
        {
            Name = "HandScroll",
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(0, 156),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        handVBox.AddChild(handScroll);

        _handContainer = new HBoxContainer { Name = "HandCards" };
        _handContainer.AddThemeConstantOverride("separation", 10);
        handScroll.AddChild(_handContainer);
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

        // Theme flip
        _rootBackdrop!.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateRootBackground(corrupted));
        _topBarPanel!.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreatePanelStyle(corrupted));
        _playerPanel!.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreatePanelStyle(corrupted));
        _enemiesPanel!.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreatePanelStyle(corrupted));
        _logPanel!.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreatePanelStyle(corrupted));
        _handPanel!.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreatePanelStyle(corrupted));

        Color primary = GreyboxThemeFactory.GetPrimaryTextColor(corrupted);
        Color muted = GreyboxThemeFactory.GetMutedTextColor(corrupted);

        _titleLabel!.Text = corrupted ? "《问剑录》【画皮剥落 · 不可名状】" : "《问剑录》【青城外院 · 武侠画皮】";
        _titleLabel.AddThemeColorOverride("font_color", corrupted ? GreyboxThemeFactory.CrimsonFlameAccent : primary);

        _turnLabel!.Text = $"第 {snap.TurnNumber} 回合 · {snap.Outcome}";
        _turnLabel.AddThemeColorOverride("font_color", primary);

        _insightLabel!.Text = $"窥真 {snap.Player.Insight}/{snap.Player.InsightThreshold} {(corrupted ? "[高窥真·异变]" : "[低窥真·画皮]")}";
        _insightLabel.AddThemeColorOverride("font_color", corrupted ? GreyboxThemeFactory.CrimsonFlameAccent : primary);
        _insightBar!.MaxValue = Math.Max(snap.Player.InsightThreshold, 100);
        _insightBar.Value = snap.Player.Insight;

        string comboText = snap.Combo.Stage switch
        {
            ComboStage.Opened => "连招：已起手 → 【承接】青色墨环就绪",
            ComboStage.Chained => $"连招：承接×{snap.Combo.ChainCount} → 【收势】炽金墨焰就绪",
            ComboStage.Finished => "连招：已收势 (可再起手)",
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

        // Player stats
        _playerStatsLabel!.Text = $"气血 {snap.Player.Hp}/{snap.Player.MaxHp} | 架势 {snap.Player.Block}";
        _playerStatsLabel.AddThemeColorOverride("font_color", primary);

        _playerResourcesLabel!.Text = $"真气 {snap.Player.CurrentQi}/{snap.Player.BaseQiPerTurn} | 剑意 {snap.Player.SwordIntent} | 内伤 {snap.Player.InternalInjury}";
        _playerResourcesLabel.AddThemeColorOverride("font_color", primary);

        string parrySummary = snap.Player.ActiveParries.Count == 0
            ? "活跃招架：无"
            : "活跃招架：" + string.Join("、", snap.Player.ActiveParries.Select(p => p.Style == ParryStyle.Soft ? "柔劲(克刚)" : "刚劲(反快)"));
        _playerParryLabel!.Text = parrySummary;
        _playerParryLabel.AddThemeColorOverride("font_color", muted);

        bool canAudit = snap.Outcome == CombatOutcome.Ongoing
            && snap.Phase == CombatPhase.PlayerTurn
            && snap.Player.LedgerGrudge >= 1;
        string empowerNote = snap.Player.LedgerAuditEmpowerActive ? " [债契清算已就绪：下次攻击穿甲+6真伤]" : string.Empty;
        _ledgerStatusLabel!.Text = $"工钱账本：怨念 {snap.Player.LedgerGrudge}/{snap.Player.LedgerMaxGrudge}{empowerNote}";
        _ledgerStatusLabel.AddThemeColorOverride("font_color", snap.Player.LedgerAuditEmpowerActive ? GreyboxThemeFactory.GoldFlameAccent : primary);
        _auditLedgerButton!.Disabled = !canAudit;
        _auditLedgerButton.AddThemeStyleboxOverride("normal", GreyboxThemeFactory.CreateLedgerButtonStyle(canAudit, snap.Player.LedgerAuditEmpowerActive));

        // 丹田内功 (Main / Sub + Breakthrough progress)
        string mainKfText = snap.MainKungFu is { } mk
            ? $"主修：{mk.EffectiveName} {mk.Level}重" + (mk.BreakthroughTarget > 0 ? $" (突破 {mk.BreakthroughProgress}/{mk.BreakthroughTarget})" : "")
            : "主修：无";
        string subKfText = snap.SubKungFu is { } sk
            ? $"\n辅修：{sk.EffectiveName} {sk.Level}重 ({sk.EffectiveScalePercent}%)"
            : "\n辅修：无";
        bool anyKfAlt = (snap.MainKungFu?.IsAltStateActive ?? false) || (snap.SubKungFu?.IsAltStateActive ?? false);
        _kungFuStatusLabel!.Text = mainKfText + subKfText;
        _kungFuStatusLabel.AddThemeColorOverride("font_color", anyKfAlt ? GreyboxThemeFactory.KungFuAwakenedAccent : primary);

        // 1 号独立绝学槽
        if (snap.UltimateSlot is { CardId: not null } ult)
        {
            bool canCastUlt = snap.Outcome == CombatOutcome.Ongoing
                && snap.Phase == CombatPhase.PlayerTurn
                && ult.IsReady
                && snap.Player.CurrentQi >= ult.Cost;
            string cdNote = ult.IsReady ? "就绪" : $"冷却 {ult.CooldownRemaining}T";
            _ultimateButton!.Text = $"【绝学】{ult.EffectiveName} ({ult.Cost}气 · {cdNote})";
            _ultimateButton.Disabled = !canCastUlt;
            _ultimateButton.AddThemeStyleboxOverride("normal", GreyboxThemeFactory.CreateUltimateButtonStyle(canCastUlt, ult.IsReady));
        }
        else
        {
            _ultimateButton!.Text = "1号绝学槽：未装备";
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
            string intentText = enemy.IsStunned
                ? "门户大开（眩晕跳过）"
                : $"{enemy.CurrentIntent.Name} [{enemy.CurrentIntent.Style}] 伤{enemy.CurrentIntent.Damage}" +
                  (enemy.CurrentIntent.Hits > 1 ? $"×{enemy.CurrentIntent.Hits}" : "") +
                  (enemy.CurrentIntent.Block > 0 ? $" / 架势+{enemy.CurrentIntent.Block}" : "");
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
                enemy.AuraSuspendedTurns);
            _enemyViews.Add(enemyCard);
        }

        string targetName = snap.Enemies.Count > 0 && _selectedEnemyIndex < snap.Enemies.Count
            ? snap.Enemies[_selectedEnemyIndex].EffectiveName
            : "无";
        _deckInfoLabel!.Text = $"手牌 {snap.Hand.Count}/10 | 抽牌 {snap.DrawPile.Count} | 弃牌 {snap.DiscardPile.Count} | 消耗 {snap.ExhaustPile.Count} | 目标：{targetName}";
        _deckInfoLabel.AddThemeColorOverride("font_color", primary);
        _endTurnButton!.Disabled = snap.Outcome != CombatOutcome.Ongoing || snap.Phase != CombatPhase.PlayerTurn;

        foreach (CardInstanceSnapshot cardSnap in snap.Hand)
        {
            EffectiveCardView view = _bridge.GetEffectiveCardView(cardSnap);
            var cardWidget = new CardViewControl();
            _handContainer!.AddChild(cardWidget);
            cardWidget.CardPlayRequested += OnCardPlayRequested;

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
                corrupted);
            _cardViews.Add(cardWidget);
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

    private static string FormatRoleTag(EffectiveCardView view)
    {
        if (view.IsPollution) return view.RuntimeCounter > 0 ? $"污染(孵{view.RuntimeCounter}/2)" : "污染";
        if (view.ParryStyle == ParryStyle.Soft) return "柔劲招架";
        if (view.ParryStyle == ParryStyle.Hard) return "刚劲招架";
        return view.ComboRole switch
        {
            ComboRole.Opener => "起手",
            ComboRole.Chainer => "承接",
            ComboRole.Finisher => "收势",
            _ => view.CardType
        };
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
                cv.QueueFree();
            }
        }
        _cardViews.Clear();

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

        EffectiveCardView view = _bridge.GetEffectiveCardView(card);
        int? target = view.RequiresEnemyTarget ? _selectedEnemyIndex : null;
        _bridge.PlayCard(cardInstanceId, target);
        RefreshView();
    }

    private void OnEnemySelected(int enemyIndex)
    {
        _selectedEnemyIndex = enemyIndex;
        RefreshView();
    }

    private void OnAuditLedgerPressed()
    {
        if (_bridge is null || !_bridge.HasActiveCombat) return;
        _bridge.AuditLedger();
        RefreshView();
    }

    private void OnEndTurnPressed()
    {
        if (_bridge is null || !_bridge.HasActiveCombat) return;
        _bridge.EndPlayerTurn();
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
        _bridge.CastUltimate(target);
        RefreshView();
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
                && _kungFuStatusLabel!.Text.Contains(qcSnap.MainKungFu.EffectiveName);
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
