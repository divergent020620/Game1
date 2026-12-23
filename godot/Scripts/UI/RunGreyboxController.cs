using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using WenJianLu.Core.Data;
using WenJianLu.Core.Encounters;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Map;
using WenJianLu.Core.Run;

/// <summary>
/// Full Act 1 run UI controller:
/// Connected DAG MapGraphControl (auto-scrolled to selectable row + route clues) ->
/// Embedded manual CombatGreybox (unified HUD, no duplicate insight bar) ->
/// Real 3-card side-by-side Combat Reward with deck synergy hints & upgrade/corrupted preview ->
/// Dual-state Encounter with dedicated Result Screen -> Inn (+Upgrade diff, Respec) ->
/// Market (real card widgets, escalating remove) -> Contextual Run Epilogue.
/// Supports clean Player Mode (default) and Developer Debug Mode (toggled via F12 / --dev).
/// </summary>
public partial class RunGreyboxController : Control
{
    private enum CardPreviewMode { Current, Upgraded, Corrupted }

    private RunController? _run;
    private bool _isExternallyAttached;
    private Action? _onReturnToTemple;
    private Action? _onNodeBoundaryReached;

    private PanelContainer? _rootBackdrop;
    private MarginContainer? _rootMargin;
    private VBoxContainer? _mainVBox;
    private PanelContainer? _topBarPanel;
    private PanelContainer? _contentPanel;
    private ScrollContainer? _contentScroll;
    private VBoxContainer? _contentVBox;
    private Control? _embeddedCombatHost;
    private CombatGreyboxController? _embeddedCombatUi;
    private MapGraphControl? _activeMapGraph;
    private Label? _mapHoverHintLabel;

    private Label? _statusLabel;
    private Label? _debugModeTag;
    private Button? _debugAddCoinsButton;
    private Button? _debugInsightButton;
    private Button? _deckToggleButton;
    private Button? _helpButton;
    private Button? _returnTempleButton;
    private TutorialOverlayControl? _tutorialOverlay;
    private Button? _restartQcButton;
    private Button? _restartSjButton;

    private bool _showDeckInspector;
    private bool _showInnUpgradePicker;
    private bool _showMarketRemovePicker;
    private CardPreviewMode _rewardPreviewMode = CardPreviewMode.Current;

    // UI-only encounter result screen state (reads already-settled core state; never re-grants rewards)
    private bool _showingEncounterResult;
    private string _encounterResultTitle = string.Empty;
    private string _encounterResultBody = string.Empty;
    private string _encounterResultDeltas = string.Empty;
    private bool _encounterResultTriggersAmbush;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        BuildUiHierarchy();
        GameDebugMode.Changed += OnDebugModeChanged;
        if (!_isExternallyAttached && _run is null)
        {
            InitializeRun("QINGCHENG", 202604UL);
        }
        else
        {
            RefreshView();
        }
    }

    public override void _ExitTree()
    {
        GameDebugMode.Changed -= OnDebugModeChanged;
        if (_restartQcButton is not null && GodotObject.IsInstanceValid(_restartQcButton))
            _restartQcButton.Pressed -= OnRestartQcPressed;
        if (_restartSjButton is not null && GodotObject.IsInstanceValid(_restartSjButton))
            _restartSjButton.Pressed -= OnRestartSjPressed;
        if (_debugAddCoinsButton is not null && GodotObject.IsInstanceValid(_debugAddCoinsButton))
            _debugAddCoinsButton.Pressed -= OnDebugAddCoinsPressed;
        if (_debugInsightButton is not null && GodotObject.IsInstanceValid(_debugInsightButton))
            _debugInsightButton.Pressed -= OnDebugInsightPressed;
        if (_deckToggleButton is not null && GodotObject.IsInstanceValid(_deckToggleButton))
            _deckToggleButton.Pressed -= OnDeckTogglePressed;
        if (_returnTempleButton is not null && GodotObject.IsInstanceValid(_returnTempleButton))
            _returnTempleButton.Pressed -= OnReturnTemplePressed;
    }

    /// <summary>Attaches an externally managed <see cref="RunController"/> from <see cref="GameFlowController"/>.</summary>
    public void AttachRunController(
        RunController run,
        Action? onReturnToTemple = null,
        Action? onNodeBoundaryReached = null)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
        _isExternallyAttached = true;
        _onReturnToTemple = onReturnToTemple;
        _onNodeBoundaryReached = onNodeBoundaryReached;
        _showDeckInspector = false;
        _showInnUpgradePicker = false;
        _showMarketRemovePicker = false;
        _showingEncounterResult = false;
        _rewardPreviewMode = CardPreviewMode.Current;

        if (_topBarPanel is not null)
        {
            UpdateTopBarModeButtons();
            RefreshView();
        }
    }

    /// <summary>
    /// Variant-safe Sprint 4 headless verifier called by TestRunGreyboxLayout.gd.
    /// </summary>
    public Godot.Collections.Dictionary RunSprint4GreyboxDemoAndAssertState()
    {
        var result = new Godot.Collections.Dictionary
        {
            ["ok"] = false,
            ["mapNodeCount"] = 0,
            ["laowangTagged"] = false,
            ["visitedEncounter"] = false,
            ["visitedInn"] = false,
            ["runHash"] = "",
            ["error"] = ""
        };

        try
        {
            InitializeRun("QINGCHENG", 202604UL);
            if (_run is null || !_run.HasActiveRun)
            {
                result["error"] = "RunController failed to initialize.";
                return result;
            }

            ActMap map = _run.State.Map;
            result["mapNodeCount"] = map.Nodes.Count;
            bool hasLaoWang = map.Nodes.Any(n => n.SpecialTag == InkScrollMapGenerator.LaoWangHammerTag);
            result["laowangTagged"] = hasLaoWang;

            bool visitedEncounter = false;
            bool visitedInn = false;

            int steps = 0;
            while (_run.State.Phase is not (RunPhase.Victory or RunPhase.Defeat) && steps++ < 48)
            {
                switch (_run.State.Phase)
                {
                    case RunPhase.MapNavigation:
                        IReadOnlyList<string> selectable = _run.GetSelectableNodeIds();
                        if (selectable.Count == 0) break;
                        string next = selectable.FirstOrDefault(id => map.GetNode(id).SpecialTag == InkScrollMapGenerator.LaoWangHammerTag)
                            ?? selectable[0];
                        _run.SelectMapNode(next);
                        break;
                    case RunPhase.InCombat:
                        _run.RunAutomatedBotCombat();
                        break;
                    case RunPhase.CombatReward:
                        _run.ClaimRewardSilver();
                        _run.ClaimRewardPotion();
                        if (_run.State.PendingRewardCards.Count > 0) _run.ChooseCardReward(0);
                        else _run.SkipCardReward();
                        break;
                    case RunPhase.InEncounter:
                        visitedEncounter = true;
                        EncounterDefinition enc = _run.State.ActiveEncounter!;
                        EncounterOptionDefinition opt = enc.Options.First(o => EncounterResolver.IsOptionUnlocked(o, _run.State));
                        _run.ResolveEncounterOption(opt.Id);
                        break;
                    case RunPhase.InInn:
                        visitedInn = true;
                        _run.InnRest();
                        _run.LeaveInn();
                        break;
                    case RunPhase.InMarket:
                        _run.LeaveMarket();
                        break;
                }
            }

            RefreshView();
            string hash = _run.ComputeRunHash();
            result["visitedEncounter"] = visitedEncounter;
            result["visitedInn"] = visitedInn;
            result["runHash"] = hash;

            bool allOk = map.Nodes.Count >= 30 && hasLaoWang && !string.IsNullOrEmpty(hash);
            result["ok"] = allOk;
            if (!allOk)
            {
                result["error"] = $"Sprint 4 RunGreybox assertion failed: nodes={map.Nodes.Count}, laowang={hasLaoWang}, hashEmpty={string.IsNullOrEmpty(hash)}";
            }
            return result;
        }
        catch (Exception ex)
        {
            result["error"] = $"{ex.GetType().Name}: {ex.Message}";
            return result;
        }
    }

    private void InitializeRun(string archetype, ulong seed)
    {
        CardCatalog starter = JsonDataLoader.LoadCardsFromJson(ReadRequiredJson("res://Data/cards_starter.json"));
        CardCatalog s2 = JsonDataLoader.LoadCardsFromJson(ReadRequiredJson("res://Data/cards_sprint2.json"));
        CardCatalog qc = JsonDataLoader.LoadCardsFromJson(ReadRequiredJson("res://Data/cards_qingcheng.json"));
        CardCatalog sj = JsonDataLoader.LoadCardsFromJson(ReadRequiredJson("res://Data/cards_commoner.json"));
        CardCatalog merged = JsonDataLoader.MergeCardCatalogs(starter, s2, qc, sj);
        EnemyCatalog enemies = JsonDataLoader.LoadEnemiesFromJson(ReadRequiredJson("res://Data/enemies_act1.json"));
        KungFuCatalog kungFus = KungFuDataLoader.LoadFromJson(ReadRequiredJson("res://Data/kungfu.json"));
        EncounterCatalog encounters = EncounterDataLoader.LoadFromJson(ReadRequiredJson("res://Data/encounters_act1.json"));

        _run = new RunController(merged, qc, sj, enemies, kungFus, encounters);
        _run.StartNewRun(seed, archetype);
        _showingEncounterResult = false;
        RefreshView();
    }

    private void BuildUiHierarchy()
    {
        _rootBackdrop = new PanelContainer { Name = "RunBackdrop" };
        _rootBackdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_rootBackdrop);

        _rootMargin = new MarginContainer { Name = "RunMargin" };
        _rootMargin.AddThemeConstantOverride("margin_left", 12);
        _rootMargin.AddThemeConstantOverride("margin_top", 8);
        _rootMargin.AddThemeConstantOverride("margin_right", 12);
        _rootMargin.AddThemeConstantOverride("margin_bottom", 8);
        _rootBackdrop.AddChild(_rootMargin);

        _mainVBox = new VBoxContainer { Name = "RunMainVBox" };
        _mainVBox.AddThemeConstantOverride("separation", 6);
        _rootMargin.AddChild(_mainVBox);

        _topBarPanel = new PanelContainer { Name = "TopBarPanel", CustomMinimumSize = new Vector2(0, 40) };
        _mainVBox.AddChild(_topBarPanel);

        var topHBox = new HBoxContainer();
        topHBox.AddThemeConstantOverride("separation", 8);
        _topBarPanel.AddChild(topHBox);

        _statusLabel = new Label
        {
            Text = "第一幕 · 青城山道",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        _statusLabel.AddThemeFontSizeOverride("font_size", 13);
        topHBox.AddChild(_statusLabel);

        _debugModeTag = new Label { Text = "[开发模式·F12退]", Visible = false };
        _debugModeTag.AddThemeFontSizeOverride("font_size", 11);
        _debugModeTag.AddThemeColorOverride("font_color", new Color("f0a848"));
        topHBox.AddChild(_debugModeTag);

        _debugAddCoinsButton = new Button { Text = "+200盘缠", CustomMinimumSize = new Vector2(78, 28), Visible = false };
        GreyboxThemeFactory.ApplyDarkInkButton(_debugAddCoinsButton);
        _debugAddCoinsButton.Pressed += OnDebugAddCoinsPressed;
        topHBox.AddChild(_debugAddCoinsButton);

        _debugInsightButton = new Button { Text = "窥真+20", CustomMinimumSize = new Vector2(70, 28), Visible = false };
        GreyboxThemeFactory.ApplyDarkInkButton(_debugInsightButton);
        _debugInsightButton.Pressed += OnDebugInsightPressed;
        topHBox.AddChild(_debugInsightButton);

        _deckToggleButton = new Button { Text = "牌库/内功", CustomMinimumSize = new Vector2(88, 28) };
        GreyboxThemeFactory.ApplyDarkInkButton(_deckToggleButton);
        _deckToggleButton.Pressed += OnDeckTogglePressed;
        topHBox.AddChild(_deckToggleButton);

        _helpButton = new Button { Text = "指引[?]", CustomMinimumSize = new Vector2(64, 28) };
        GreyboxThemeFactory.ApplyDarkInkButton(_helpButton);
        _helpButton.Pressed += () => _tutorialOverlay?.OpenAtStep(0);
        topHBox.AddChild(_helpButton);

        _returnTempleButton = new Button { Text = "返回破庙", CustomMinimumSize = new Vector2(84, 28), Visible = false };
        GreyboxThemeFactory.ApplyDarkInkButton(_returnTempleButton);
        _returnTempleButton.Pressed += OnReturnTemplePressed;
        topHBox.AddChild(_returnTempleButton);

        _restartQcButton = new Button { Text = "重开·青城", CustomMinimumSize = new Vector2(88, 28) };
        GreyboxThemeFactory.ApplyDarkInkButton(_restartQcButton);
        _restartQcButton.Pressed += OnRestartQcPressed;
        topHBox.AddChild(_restartQcButton);

        _restartSjButton = new Button { Text = "重开·市井", CustomMinimumSize = new Vector2(88, 28) };
        GreyboxThemeFactory.ApplyDarkInkButton(_restartSjButton);
        _restartSjButton.Pressed += OnRestartSjPressed;
        topHBox.AddChild(_restartSjButton);

        _contentPanel = new PanelContainer
        {
            Name = "ContentPanel",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _mainVBox.AddChild(_contentPanel);

        _contentScroll = new ScrollContainer
        {
            Name = "ContentScroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _contentPanel.AddChild(_contentScroll);

        _contentVBox = new VBoxContainer
        {
            Name = "ContentVBox",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _contentVBox.AddThemeConstantOverride("separation", 10);
        _contentScroll.AddChild(_contentVBox);

        _embeddedCombatHost = new Control
        {
            Name = "EmbeddedCombatHost",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            Visible = false
        };
        _contentPanel.AddChild(_embeddedCombatHost);

        _tutorialOverlay = new TutorialOverlayControl { Name = "RunTutorialOverlay" };
        AddChild(_tutorialOverlay);

        UpdateTopBarModeButtons();
    }

    private void UpdateTopBarModeButtons()
    {
        bool showDebug = !_isExternallyAttached || GameDebugMode.IsEnabled;
        if (_returnTempleButton is not null) _returnTempleButton.Visible = _isExternallyAttached;
        if (_debugModeTag is not null) _debugModeTag.Visible = _isExternallyAttached && GameDebugMode.IsEnabled;
        if (_debugAddCoinsButton is not null) _debugAddCoinsButton.Visible = _isExternallyAttached && GameDebugMode.IsEnabled;
        if (_debugInsightButton is not null) _debugInsightButton.Visible = _isExternallyAttached && GameDebugMode.IsEnabled;
        if (_restartQcButton is not null) _restartQcButton.Visible = showDebug;
        if (_restartSjButton is not null) _restartSjButton.Visible = showDebug;
    }

    private void OnDebugModeChanged(bool _)
    {
        UpdateTopBarModeButtons();
        RefreshView();
    }

    private void OnDebugAddCoinsPressed()
    {
        if (_run is null || !_run.HasActiveRun) return;
        _run.ApplyDebugAdjustments(silverDelta: 200);
        RefreshView();
    }

    private void OnDebugInsightPressed()
    {
        if (_run is null || !_run.HasActiveRun) return;
        _run.ApplyDebugAdjustments(insightDelta: 20);
        RefreshView();
    }

    private void RefreshView()
    {
        if (_run is null || !_run.HasActiveRun || _contentVBox is null || _contentScroll is null || _embeddedCombatHost is null)
            return;

        UpdateTopBarModeButtons();

        RunState s = _run.State;
        bool corrupted = s.Insight >= s.InsightThreshold;
        bool inCombat = s.Phase == RunPhase.InCombat && _run.ActiveCombat is not null && !_showDeckInspector && !_showingEncounterResult;

        _rootBackdrop!.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateRootBackground(corrupted));
        _topBarPanel!.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateHudBarStyle(corrupted));
        if (_rootMargin is not null)
        {
            int mx = inCombat ? 0 : 12;
            int my = inCombat ? 0 : 8;
            _rootMargin.AddThemeConstantOverride("margin_left", mx);
            _rootMargin.AddThemeConstantOverride("margin_top", my);
            _rootMargin.AddThemeConstantOverride("margin_right", mx);
            _rootMargin.AddThemeConstantOverride("margin_bottom", my);
        }
        _mainVBox?.AddThemeConstantOverride("separation", inCombat ? 0 : 6);
        _contentPanel!.AddThemeStyleboxOverride("panel", inCombat
            ? GreyboxThemeFactory.CreateTransparentStyle()
            : GreyboxThemeFactory.CreatePanelStyle(corrupted));

        Color primary = GreyboxThemeFactory.GetPrimaryTextColor(corrupted);
        string clueSummary = StoryClueFormatter.FormatFlagsSummary(s.StoryFlags);
        string flagsText = string.IsNullOrEmpty(clueSummary) ? string.Empty : $"   |   线索：{clueSummary}";
        string borrowedTag = s.BorrowedToolsActive ? "（借招家伙事）" : string.Empty;
        string archName = s.Archetype == "QINGCHENG" ? "青城剑途" : "市井讨薪";

        // During combat, avoid duplicating HP / Insight (authoritative live combat HUD owns those!)
        if (inCombat)
        {
            _statusLabel!.Text =
                $"第一幕 · {archName}{borrowedTag}   盘缠 {s.Silver} 文   欠条 三两四钱   丹药 {s.Potions.Count}/{s.MaxPotionSlots}   牌库 {s.Deck.Count}{flagsText}";
        }
        else
        {
            _statusLabel!.Text =
                $"第一幕 · {archName}{borrowedTag}   气血 {s.CurrentHp}/{s.MaxHp}   盘缠 {s.Silver} 文   窥真 {s.Insight}/100(异变线60)   丹药 {s.Potions.Count}/{s.MaxPotionSlots}   牌库 {s.Deck.Count}{flagsText}";
        }
        _statusLabel.AddThemeColorOverride("font_color", primary);

        _contentScroll.Visible = !inCombat;
        _embeddedCombatHost.Visible = inCombat;

        if (inCombat)
        {
            MountEmbeddedCombat();
            return;
        }

        if (_embeddedCombatUi is not null && GodotObject.IsInstanceValid(_embeddedCombatUi))
        {
            _embeddedCombatUi.Visible = false;
        }

        _activeMapGraph = null;
        _mapHoverHintLabel = null;
        foreach (Node child in _contentVBox.GetChildren())
        {
            _contentVBox.RemoveChild(child);
            child.QueueFree();
        }

        if (_showDeckInspector)
        {
            BuildDeckAndKungFuInspector(s, primary, corrupted);
            return;
        }

        if (_showingEncounterResult)
        {
            BuildEncounterResultView(primary);
            return;
        }

        switch (s.Phase)
        {
            case RunPhase.MapNavigation:
                _onNodeBoundaryReached?.Invoke();
                BuildMapView(s, primary);
                break;
            case RunPhase.CombatReward:
                BuildRewardView(s, primary, corrupted);
                break;
            case RunPhase.InEncounter:
                BuildEncounterView(s, primary);
                break;
            case RunPhase.InInn:
                BuildInnView(s, primary, corrupted);
                break;
            case RunPhase.InMarket:
                BuildMarketView(s, primary, corrupted);
                break;
            case RunPhase.Victory:
            case RunPhase.Defeat:
                BuildEndView(s, primary);
                break;
        }
    }

    private void MountEmbeddedCombat()
    {
        if (_run?.ActiveCombat is null || _embeddedCombatHost is null) return;

        if (_embeddedCombatUi is null || !GodotObject.IsInstanceValid(_embeddedCombatUi))
        {
            _embeddedCombatUi = new CombatGreyboxController { Name = "EmbeddedCombatGreybox" };
            _embeddedCombatHost.AddChild(_embeddedCombatUi);
        }

        _embeddedCombatUi.Visible = true;
        _embeddedCombatUi.AttachToRunCombat(
            _run.ActiveCombat,
            getPotions: () => _run.State.Potions,
            onUsePotion: (slotIdx, targetIdx) => _run.UsePotion(slotIdx, targetIdx),
            onCombatEnded: () =>
            {
                _run.SyncCombatOutcome();
                RefreshView();
            },
            onBotAutoResolve: () =>
            {
                _run.RunAutomatedBotCombat();
                RefreshView();
            },
            storyFlags: _run.State.StoryFlags);
    }

    private void BuildMapView(RunState s, Color primary)
    {
        // Route info & clue strip directly above the map
        var hintPanel = new PanelContainer();
        hintPanel.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateRulesPlaqueStyle());
        _contentVBox!.AddChild(hintPanel);

        _mapHoverHintLabel = new Label
        {
            Text = s.CurrentNodeId is null
                ? "青城山道入口：选择下方带金边节点上山（悬停可看路线补给与后山工棚线索）。"
                : "选择下一处带金边节点继续上山；悬停节点可预览前方路线与工棚走向。",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _mapHoverHintLabel.AddThemeFontSizeOverride("font_size", 13);
        _mapHoverHintLabel.AddThemeColorOverride("font_color", new Color("f0deb8"));
        hintPanel.AddChild(_mapHoverHintLabel);

        var graph = new MapGraphControl { Name = "Act1MapGraph" };
        _activeMapGraph = graph;
        _contentVBox.AddChild(graph);
        graph.BindMap(
            s.Map,
            _run!.GetSelectableNodeIds(),
            s.VisitedNodeIds,
            s.CurrentNodeId,
            s.Insight,
            s.InsightThreshold,
            nodeId =>
            {
                _showInnUpgradePicker = false;
                _showMarketRemovePicker = false;
                _rewardPreviewMode = CardPreviewMode.Current;
                _run.SelectMapNode(nodeId);
                RefreshView();
            },
            hoverHint =>
            {
                if (_mapHoverHintLabel is not null && GodotObject.IsInstanceValid(_mapHoverHintLabel))
                {
                    _mapHoverHintLabel.Text = string.IsNullOrEmpty(hoverHint)
                        ? "悬停节点可预览前方分支与后山工棚线索。"
                        : hoverHint;
                }
            });

        // Auto-scroll after layout completes so current/selectable nodes are always visible in viewport
        CallDeferred(nameof(ScrollMapToFocus));
    }

    private void ScrollMapToFocus()
    {
        if (_contentScroll is null || _activeMapGraph is null || !GodotObject.IsInstanceValid(_activeMapGraph))
            return;

        float viewportH = _contentScroll.Size.Y;
        if (viewportH <= 40f) viewportH = GetViewportRect().Size.Y - 90f;

        // Place selectable row near bottom-third (~72% down) so ~2 rows of preview above remain visible!
        float graphTopOffset = _activeMapGraph.Position.Y;
        float desiredScroll = graphTopOffset + _activeMapGraph.FocusScrollTargetY - viewportH * 0.72f;
        float maxScroll = Mathf.Max(0f, _contentVBox!.Size.Y - viewportH);
        _contentScroll.ScrollVertical = Mathf.RoundToInt(Mathf.Clamp(desiredScroll, 0f, maxScroll));
    }

    private void BuildRewardView(RunState s, Color primary, bool corrupted)
    {
        var hdrRow = new HBoxContainer();
        hdrRow.AddThemeConstantOverride("separation", 10);
        _contentVBox!.AddChild(hdrRow);

        var hdr = new Label
        {
            Text = "战罢清点：逐项收好盘缠、丹药，并从三招中择一收入牌库",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        hdr.AddThemeFontSizeOverride("font_size", 16);
        hdr.AddThemeColorOverride("font_color", GreyboxThemeFactory.GoldFlameAccent);
        hdrRow.AddChild(hdr);

        string modeLabel = _rewardPreviewMode switch
        {
            CardPreviewMode.Upgraded => "检视：升级(+)",
            CardPreviewMode.Corrupted => "检视：高窥真(≥60)",
            _ => "检视：当前形态"
        };
        var modeBtn = new Button { Text = $"{modeLabel}（点击切换）", CustomMinimumSize = new Vector2(180, 30) };
        GreyboxThemeFactory.ApplyDarkInkButton(modeBtn);
        modeBtn.Pressed += () =>
        {
            _rewardPreviewMode = _rewardPreviewMode switch
            {
                CardPreviewMode.Current => CardPreviewMode.Upgraded,
                CardPreviewMode.Upgraded => CardPreviewMode.Corrupted,
                _ => CardPreviewMode.Current
            };
            RefreshView();
        };
        hdrRow.AddChild(modeBtn);

        // Top loot items (Coins + Potion)
        var lootRow = new HBoxContainer();
        lootRow.AddThemeConstantOverride("separation", 10);
        _contentVBox.AddChild(lootRow);

        if (s.PendingRewardSilver > 0)
        {
            var silverBtn = new Button
            {
                Text = s.RewardSilverClaimed ? $"✓ 已收盘缠 +{s.PendingRewardSilver} 文" : $"收取盘缠：+{s.PendingRewardSilver} 文",
                Disabled = s.RewardSilverClaimed,
                CustomMinimumSize = new Vector2(210, 36)
            };
            GreyboxThemeFactory.ApplyDarkInkButton(silverBtn);
            silverBtn.Pressed += () =>
            {
                _run!.ClaimRewardSilver();
                RefreshView();
            };
            lootRow.AddChild(silverBtn);
        }

        if (!string.IsNullOrWhiteSpace(s.PendingRewardPotionId) && PotionCatalog.TryGet(s.PendingRewardPotionId, out PotionDefinition? pot) && pot is not null)
        {
            bool full = s.Potions.Count >= s.MaxPotionSlots;
            var potBtn = new Button
            {
                Text = s.RewardPotionClaimed
                    ? $"✓ 已收丹药：{pot.Name}"
                    : full
                        ? $"丹药袋已满 ({s.Potions.Count}/{s.MaxPotionSlots})：{pot.Name}"
                        : $"拾取丹药：{pot.Name} — {pot.Description}",
                Disabled = s.RewardPotionClaimed || full,
                CustomMinimumSize = new Vector2(280, 36)
            };
            GreyboxThemeFactory.ApplyDarkInkButton(potBtn);
            potBtn.Pressed += () =>
            {
                _run!.ClaimRewardPotion();
                RefreshView();
            };
            lootRow.AddChild(potBtn);
        }

        // Real 3-card side-by-side reward picker
        var cardsRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        cardsRow.AddThemeConstantOverride("separation", 20);
        _contentVBox.AddChild(cardsRow);

        bool previewCorrupted = _rewardPreviewMode == CardPreviewMode.Corrupted || (_rewardPreviewMode == CardPreviewMode.Current && corrupted);
        bool previewUpgraded = _rewardPreviewMode == CardPreviewMode.Upgraded;

        for (int i = 0; i < s.PendingRewardCards.Count; i++)
        {
            int idx = i;
            CardDefinition card = s.PendingRewardCards[i];
            var col = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            col.AddThemeConstantOverride("separation", 6);
            cardsRow.AddChild(col);

            CardViewControl cardWidget = CreateCatalogCardWidget(card, previewCorrupted, previewUpgraded, idx);
            cardWidget.CardPlayRequested += _ =>
            {
                _run!.ChooseCardReward(idx);
                _rewardPreviewMode = CardPreviewMode.Current;
                RefreshView();
            };
            col.AddChild(cardWidget);

            // Honest deck-context synergy hint
            string synergy = CardSynergyAdvisor.BuildHint(card, s);
            var synergyLbl = new Label
            {
                Text = synergy,
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(180, 32)
            };
            synergyLbl.AddThemeFontSizeOverride("font_size", 12);
            synergyLbl.AddThemeColorOverride("font_color", synergy.Contains("暂无") || synergy.Contains("缺少") || synergy.Contains("尚缺")
                ? new Color("f0a868")
                : new Color("8fe0b8"));
            col.AddChild(synergyLbl);

            string rarityCn = CardTextFormatter.FormatRarityCn(card.Rarity);
            var pickBtn = new Button
            {
                Text = $"收入牌库（{rarityCn}）",
                CustomMinimumSize = new Vector2(170, 32)
            };
            GreyboxThemeFactory.ApplyDarkInkButton(pickBtn, accentCrimson: true);
            pickBtn.Pressed += () =>
            {
                _run!.ChooseCardReward(idx);
                _rewardPreviewMode = CardPreviewMode.Current;
                RefreshView();
            };
            col.AddChild(pickBtn);
        }

        // Clear separation between skipping card vs uncollected potion warning
        var footerRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        footerRow.AddThemeConstantOverride("separation", 14);
        _contentVBox.AddChild(footerRow);

        bool hasUnclaimedPotion = !string.IsNullOrWhiteSpace(s.PendingRewardPotionId)
            && !s.RewardPotionClaimed
            && s.Potions.Count < s.MaxPotionSlots;
        if (hasUnclaimedPotion)
        {
            var warnLbl = new Label { Text = "提示：还有一瓶丹药未拾取，离开将放弃该丹药。" };
            warnLbl.AddThemeFontSizeOverride("font_size", 12);
            warnLbl.AddThemeColorOverride("font_color", new Color("f0b44c"));
            footerRow.AddChild(warnLbl);
        }

        var skipBtn = new Button
        {
            Text = "跳过选牌 · 继续上山",
            CustomMinimumSize = new Vector2(210, 36)
        };
        GreyboxThemeFactory.ApplyDarkInkButton(skipBtn);
        skipBtn.Pressed += () =>
        {
            _run!.LeaveCombatReward();
            _rewardPreviewMode = CardPreviewMode.Current;
            RefreshView();
        };
        footerRow.AddChild(skipBtn);
    }

    private void BuildEncounterView(RunState s, Color primary)
    {
        EncounterDefinition enc = s.ActiveEncounter!;
        var title = new Label { Text = $"山道奇遇 · {enc.Title}" };
        title.AddThemeFontSizeOverride("font_size", 19);
        title.AddThemeColorOverride("font_color", GreyboxThemeFactory.GoldFlameAccent);
        _contentVBox!.AddChild(title);

        var promptPlaque = new PanelContainer();
        promptPlaque.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateRulesPlaqueStyle());
        _contentVBox.AddChild(promptPlaque);

        var promptPad = new MarginContainer();
        promptPad.AddThemeConstantOverride("margin_left", 16);
        promptPad.AddThemeConstantOverride("margin_right", 16);
        promptPad.AddThemeConstantOverride("margin_top", 12);
        promptPad.AddThemeConstantOverride("margin_bottom", 12);
        promptPlaque.AddChild(promptPad);

        var prompt = new Label
        {
            Text = EncounterResolver.GetEffectivePrompt(enc, s.Insight, s.InsightThreshold),
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        prompt.AddThemeFontSizeOverride("font_size", 15);
        prompt.AddThemeColorOverride("font_color", primary);
        promptPad.AddChild(prompt);

        foreach (EncounterOptionDefinition opt in enc.Options)
        {
            bool unlocked = EncounterResolver.IsOptionUnlocked(opt, s);
            string optId = opt.Id;
            string encTitle = enc.Title;
            var btn = new Button
            {
                Text = unlocked ? opt.Label : $"【条件未满】 {opt.Label}",
                Disabled = !unlocked,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(0, 42)
            };
            GreyboxThemeFactory.ApplyDarkInkButton(btn);
            btn.Pressed += () =>
            {
                int hpBefore = _run!.State.CurrentHp;
                int maxHpBefore = _run.State.MaxHp;
                int silverBefore = _run.State.Silver;
                int insightBefore = _run.State.Insight;
                int deckBefore = _run.State.Deck.Count;
                var flagsBefore = new HashSet<string>(_run.State.StoryFlags, StringComparer.Ordinal);

                _run.ResolveEncounterOption(optId);

                var deltas = new List<string>();
                int hpDiff = _run.State.CurrentHp - hpBefore;
                int maxHpDiff = _run.State.MaxHp - maxHpBefore;
                int silverDiff = _run.State.Silver - silverBefore;
                int insightDiff = _run.State.Insight - insightBefore;
                int deckDiff = _run.State.Deck.Count - deckBefore;
                if (maxHpDiff != 0) deltas.Add($"最大气血 {(maxHpDiff > 0 ? "+" : "")}{maxHpDiff}");
                if (hpDiff != 0) deltas.Add($"气血 {(hpDiff > 0 ? "+" : "")}{hpDiff}");
                if (silverDiff != 0) deltas.Add($"盘缠 {(silverDiff > 0 ? "+" : "")}{silverDiff} 文");
                if (insightDiff != 0) deltas.Add($"窥真 {(insightDiff > 0 ? "+" : "")}{insightDiff}");
                if (deckDiff > 0) deltas.Add($"牌库 +{deckDiff} 张");
                else if (deckDiff < 0) deltas.Add($"牌库 {deckDiff} 张");
                foreach (string f in _run.State.StoryFlags)
                {
                    if (!flagsBefore.Contains(f)) deltas.Add($"获得线索【{StoryClueFormatter.FormatFlagName(f)}】");
                }

                _showingEncounterResult = true;
                _encounterResultTitle = encTitle;
                _encounterResultBody = string.IsNullOrWhiteSpace(_run.State.LastEncounterResultText)
                    ? "你收拢衣襟，继续往山道深处走去。"
                    : _run.State.LastEncounterResultText!;
                _encounterResultDeltas = deltas.Count > 0 ? string.Join(" · ", deltas) : "安然无恙";
                _encounterResultTriggersAmbush = _run.State.Phase == RunPhase.InCombat;
                RefreshView();
            };
            _contentVBox.AddChild(btn);
        }
    }

    private void BuildEncounterResultView(Color primary)
    {
        var title = new Label { Text = $"奇遇余波 · {_encounterResultTitle}" };
        title.AddThemeFontSizeOverride("font_size", 19);
        title.AddThemeColorOverride("font_color", GreyboxThemeFactory.GoldFlameAccent);
        _contentVBox!.AddChild(title);

        var plaque = new PanelContainer();
        plaque.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateRulesPlaqueStyle());
        _contentVBox.AddChild(plaque);

        var pad = new MarginContainer();
        pad.AddThemeConstantOverride("margin_left", 18);
        pad.AddThemeConstantOverride("margin_right", 18);
        pad.AddThemeConstantOverride("margin_top", 14);
        pad.AddThemeConstantOverride("margin_bottom", 14);
        plaque.AddChild(pad);

        var inner = new VBoxContainer();
        inner.AddThemeConstantOverride("separation", 10);
        pad.AddChild(inner);

        var body = new Label
        {
            Text = _encounterResultBody,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        body.AddThemeFontSizeOverride("font_size", 15);
        body.AddThemeColorOverride("font_color", primary);
        inner.AddChild(body);

        var deltaLbl = new Label
        {
            Text = $"结算变更：{_encounterResultDeltas}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        deltaLbl.AddThemeFontSizeOverride("font_size", 13);
        deltaLbl.AddThemeColorOverride("font_color", new Color("8fe0b8"));
        inner.AddChild(deltaLbl);

        var contBtn = new Button
        {
            Text = _encounterResultTriggersAmbush ? "拔刀迎战！" : "收拢行囊 · 继续上山",
            CustomMinimumSize = new Vector2(220, 40)
        };
        GreyboxThemeFactory.ApplyDarkInkButton(contBtn, accentCrimson: _encounterResultTriggersAmbush);
        contBtn.Pressed += () =>
        {
            _showingEncounterResult = false;
            RefreshView();
        };
        _contentVBox.AddChild(contBtn);
    }

    private void BuildInnView(RunState s, Color primary, bool corrupted)
    {
        var title = new Label { Text = $"山道客栈 · 气血 {s.CurrentHp}/{s.MaxHp}   窥真 {s.Insight}/100   {(s.InnActionUsed ? "（本处已休整/淬炼）" : "（择一休整或淬炼）")}" };
        title.AddThemeFontSizeOverride("font_size", 16);
        title.AddThemeColorOverride("font_color", GreyboxThemeFactory.GoldFlameAccent);
        _contentVBox!.AddChild(title);

        var restBtn = new Button
        {
            Text = $"歇脚休整（回复 {s.InnHealPercent}% 最大气血）",
            Disabled = s.InnActionUsed,
            CustomMinimumSize = new Vector2(300, 36)
        };
        GreyboxThemeFactory.ApplyDarkInkButton(restBtn);
        restBtn.Pressed += () =>
        {
            _run!.InnRest();
            RefreshView();
        };
        _contentVBox.AddChild(restBtn);

        var upgradeToggle = new Button
        {
            Text = _showInnUpgradePicker ? "收起淬炼升级列表" : "淬炼武学（对比规则后升级 1 张牌为 +）",
            Disabled = s.InnActionUsed,
            CustomMinimumSize = new Vector2(300, 36)
        };
        GreyboxThemeFactory.ApplyDarkInkButton(upgradeToggle);
        upgradeToggle.Pressed += () =>
        {
            _showInnUpgradePicker = !_showInnUpgradePicker;
            RefreshView();
        };
        _contentVBox.AddChild(upgradeToggle);

        if (_showInnUpgradePicker && !s.InnActionUsed)
        {
            for (int i = 0; i < s.Deck.Count; i++)
            {
                int idx = i;
                CardDefinition c = s.Deck[i];
                if (c.IsPollution || s.IsDeckCardUpgraded(i)) continue;
                string roleCn = CardTextFormatter.FormatComboRoleCn(c.ComboRole);
                string roleTag = string.IsNullOrEmpty(roleCn) ? CardTextFormatter.FormatCardTypeCn(c.CardType) : roleCn;
                string diff = CardTextFormatter.FormatCardUpgradeDiff(c, corrupted);
                var uBtn = new Button
                {
                    Text = $"淬炼 {c.NormalState.Name} → {c.NormalState.Name}+（{c.NormalState.Cost}气 · {roleTag}）| {diff}",
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    CustomMinimumSize = new Vector2(0, 36)
                };
                GreyboxThemeFactory.ApplyDarkInkButton(uBtn);
                uBtn.Pressed += () =>
                {
                    _run!.InnUpgradeCard(idx);
                    _showInnUpgradePicker = false;
                    RefreshView();
                };
                _contentVBox.AddChild(uBtn);
            }
        }

        if (s.KungFu.MainSlot is not null)
        {
            var respecMain = new Button
            {
                Text = $"散功重修·主修（卸下 {s.KungFu.MainSlot.Definition.Normal.Name}，窥真-15，2重保留底蕴）",
                CustomMinimumSize = new Vector2(0, 34)
            };
            GreyboxThemeFactory.ApplyDarkInkButton(respecMain);
            respecMain.Pressed += () =>
            {
                _run!.InnRespecKungFu(isSubSlot: false);
                RefreshView();
            };
            _contentVBox.AddChild(respecMain);
        }

        if (s.KungFu.SubSlot is not null)
        {
            var respecSub = new Button
            {
                Text = $"散功重修·辅修（卸下 {s.KungFu.SubSlot.Definition.Normal.Name}，窥真-15）",
                CustomMinimumSize = new Vector2(0, 34)
            };
            GreyboxThemeFactory.ApplyDarkInkButton(respecSub);
            respecSub.Pressed += () =>
            {
                _run!.InnRespecKungFu(isSubSlot: true);
                RefreshView();
            };
            _contentVBox.AddChild(respecSub);
        }

        var leaveBtn = new Button { Text = "离开客栈 · 继续上山", CustomMinimumSize = new Vector2(210, 36) };
        GreyboxThemeFactory.ApplyDarkInkButton(leaveBtn, accentCrimson: true);
        leaveBtn.Pressed += () =>
        {
            _run!.LeaveInn();
            RefreshView();
        };
        _contentVBox.AddChild(leaveBtn);
    }

    private void BuildMarketView(RunState s, Color primary, bool corrupted)
    {
        var title = new Label { Text = $"山道鬼市 · 盘缠 {s.Silver} 文   买牌 {s.MarketCardPrice} 文   删牌 {s.MarketRemoveCost} 文（每次递增 +25 文）" };
        title.AddThemeFontSizeOverride("font_size", 16);
        title.AddThemeColorOverride("font_color", GreyboxThemeFactory.GoldFlameAccent);
        _contentVBox!.AddChild(title);

        // Real side-by-side card widgets for Market stock
        var cardsRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        cardsRow.AddThemeConstantOverride("separation", 18);
        _contentVBox.AddChild(cardsRow);

        for (int i = 0; i < s.MarketCards.Count; i++)
        {
            int idx = i;
            CardDefinition card = s.MarketCards[i];
            bool canAfford = s.Silver >= s.MarketCardPrice;

            var col = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            col.AddThemeConstantOverride("separation", 5);
            cardsRow.AddChild(col);

            CardViewControl cardWidget = CreateCatalogCardWidget(card, corrupted, upgraded: false, idx, clickable: canAfford);
            if (canAfford)
            {
                cardWidget.CardPlayRequested += _ =>
                {
                    _run!.BuyMarketCard(idx);
                    RefreshView();
                };
            }
            col.AddChild(cardWidget);

            var hintLbl = new Label
            {
                Text = CardSynergyAdvisor.BuildHint(card, s),
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(170, 28)
            };
            hintLbl.AddThemeFontSizeOverride("font_size", 11);
            hintLbl.AddThemeColorOverride("font_color", new Color("d6cbb8"));
            col.AddChild(hintLbl);

            var buyBtn = new Button
            {
                Text = $"买下（{s.MarketCardPrice} 文）",
                Disabled = !canAfford,
                CustomMinimumSize = new Vector2(160, 30)
            };
            GreyboxThemeFactory.ApplyDarkInkButton(buyBtn);
            buyBtn.Pressed += () =>
            {
                _run!.BuyMarketCard(idx);
                RefreshView();
            };
            col.AddChild(buyBtn);
        }

        if (!string.IsNullOrWhiteSpace(s.MarketPotionId) && PotionCatalog.TryGet(s.MarketPotionId, out PotionDefinition? pot) && pot is not null)
        {
            bool canBuyPot = s.Silver >= pot.Price && s.Potions.Count < s.MaxPotionSlots;
            var potBtn = new Button
            {
                Text = $"购买丹药：{pot.Name}（{pot.Price} 文）— {pot.Description}",
                Disabled = !canBuyPot,
                CustomMinimumSize = new Vector2(0, 36)
            };
            GreyboxThemeFactory.ApplyDarkInkButton(potBtn);
            potBtn.Pressed += () =>
            {
                _run!.BuyMarketPotion();
                RefreshView();
            };
            _contentVBox.AddChild(potBtn);
        }

        if (s.FreeMarketRefreshRemaining > 0)
        {
            var refreshBtn = new Button
            {
                Text = $"免费刷新货架（剩余 {s.FreeMarketRefreshRemaining} 次）",
                CustomMinimumSize = new Vector2(260, 34)
            };
            GreyboxThemeFactory.ApplyDarkInkButton(refreshBtn);
            refreshBtn.Pressed += () =>
            {
                _run!.RefreshMarket();
                RefreshView();
            };
            _contentVBox.AddChild(refreshBtn);
        }

        var removeToggle = new Button
        {
            Text = _showMarketRemovePicker ? "收起删牌列表" : $"精简牌库 · 删去 1 张牌（{s.MarketRemoveCost} 文）",
            Disabled = s.Silver < s.MarketRemoveCost || s.Deck.Count <= 5,
            CustomMinimumSize = new Vector2(280, 34)
        };
        GreyboxThemeFactory.ApplyDarkInkButton(removeToggle);
        removeToggle.Pressed += () =>
        {
            _showMarketRemovePicker = !_showMarketRemovePicker;
            RefreshView();
        };
        _contentVBox.AddChild(removeToggle);

        if (_showMarketRemovePicker && s.Silver >= s.MarketRemoveCost && s.Deck.Count > 5)
        {
            for (int i = 0; i < s.Deck.Count; i++)
            {
                int idx = i;
                CardDefinition c = s.Deck[i];
                bool upg = s.IsDeckCardUpgraded(i);
                string plus = upg ? "+" : "";
                string roleCn = CardTextFormatter.FormatComboRoleCn(c.ComboRole);
                string tag = string.IsNullOrEmpty(roleCn) ? CardTextFormatter.FormatCardTypeCn(c.CardType) : roleCn;
                string rules = CardTextFormatter.FormatCardRules(c, corrupted, upg);
                var rmBtn = new Button
                {
                    Text = $"删除：{c.NormalState.Name}{plus}（{c.NormalState.Cost}气 · {tag}）— {rules}",
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    CustomMinimumSize = new Vector2(0, 32)
                };
                GreyboxThemeFactory.ApplyDarkInkButton(rmBtn);
                rmBtn.Pressed += () =>
                {
                    _run!.RemoveMarketCard(idx);
                    _showMarketRemovePicker = false;
                    RefreshView();
                };
                _contentVBox.AddChild(rmBtn);
            }
        }

        var leaveBtn = new Button { Text = "离开鬼市 · 继续上山", CustomMinimumSize = new Vector2(200, 36) };
        GreyboxThemeFactory.ApplyDarkInkButton(leaveBtn, accentCrimson: true);
        leaveBtn.Pressed += () =>
        {
            _run!.LeaveMarket();
            RefreshView();
        };
        _contentVBox.AddChild(leaveBtn);
    }

    private void BuildDeckAndKungFuInspector(RunState s, Color primary, bool corrupted)
    {
        var hdr = new Label { Text = $"当前完整牌库（共 {s.Deck.Count} 张）与丹田内功 / 丹药" };
        hdr.AddThemeFontSizeOverride("font_size", 16);
        hdr.AddThemeColorOverride("font_color", GreyboxThemeFactory.GoldFlameAccent);
        _contentVBox!.AddChild(hdr);

        string mainKf = s.KungFu.MainSlot is { } mk ? $"{mk.Definition.Normal.Name} {mk.Level}重" : "无";
        string subKf = s.KungFu.SubSlot is { } sk ? $"{sk.Definition.Normal.Name} {sk.Level}重" : "无";
        string ult = s.Ultimate.SlottedUltimate is { } u ? u.NormalState.Name : "未习得";
        string clueText = StoryClueFormatter.FormatFlagsSummary(s.StoryFlags);
        string cluePart = string.IsNullOrEmpty(clueText) ? "暂无" : clueText;
        var kfLbl = new Label
        {
            Text = $"主修：{mainKf}  |  辅修：{subKf}  |  绝学：{ult}  |  线索：{cluePart}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        kfLbl.AddThemeColorOverride("font_color", primary);
        _contentVBox.AddChild(kfLbl);

        if (s.Potions.Count > 0)
        {
            var potRow = new HBoxContainer();
            potRow.AddThemeConstantOverride("separation", 6);
            _contentVBox.AddChild(potRow);
            for (int i = 0; i < s.Potions.Count; i++)
            {
                int slotIdx = i;
                if (!PotionCatalog.TryGet(s.Potions[i], out PotionDefinition? def) || def is null) continue;
                var pBtn = new Button
                {
                    Text = def.CombatOnly ? $"丹:{def.Name}（战中用）" : $"使用 {def.Name}",
                    Disabled = def.CombatOnly,
                    TooltipText = def.Description
                };
                GreyboxThemeFactory.ApplyDarkInkButton(pBtn);
                pBtn.Pressed += () =>
                {
                    _run!.UsePotion(slotIdx);
                    RefreshView();
                };
                potRow.AddChild(pBtn);
            }
        }

        for (int i = 0; i < s.Deck.Count; i++)
        {
            CardDefinition c = s.Deck[i];
            bool upg = s.IsDeckCardUpgraded(i);
            CardStateDefinition face = corrupted && c.AltState is not null ? c.AltState : c.NormalState;
            string plus = upg ? "+" : "";
            string roleCn = CardTextFormatter.FormatComboRoleCn(c.ComboRole);
            string parryCn = CardTextFormatter.FormatParryStyleCn(c.ParryStyle);
            string tag = BuildCombinedRoleBadge(c.ComboRole, c.ParryStyle, c.CardType);
            string rarityCn = CardTextFormatter.FormatRarityCn(c.Rarity);
            string rules = CardTextFormatter.FormatCardRules(c, corrupted, upg);
            var lbl = new Label
            {
                Text = $"{i + 1,2}. [{face.Cost}气] {face.Name}{plus}（{tag} · {rarityCn}）— {rules}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            lbl.AddThemeFontSizeOverride("font_size", 13);
            lbl.AddThemeColorOverride("font_color", primary);
            _contentVBox.AddChild(lbl);
        }

        var closeBtn = new Button { Text = "返回当前界面", CustomMinimumSize = new Vector2(180, 36) };
        GreyboxThemeFactory.ApplyDarkInkButton(closeBtn);
        closeBtn.Pressed += OnDeckTogglePressed;
        _contentVBox.AddChild(closeBtn);
    }

    private void BuildEndView(RunState s, Color primary)
    {
        var title = new Label
        {
            Text = s.Phase == RunPhase.Victory ? "第一幕 · 讨薪大捷" : "败退山脚破庙",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        title.AddThemeFontSizeOverride("font_size", 22);
        title.AddThemeColorOverride("font_color", s.Phase == RunPhase.Victory ? GreyboxThemeFactory.GoldFlameAccent : GreyboxThemeFactory.CrimsonFlameAccent);
        _contentVBox!.AddChild(title);

        var epiloguePlaque = new PanelContainer();
        epiloguePlaque.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateRulesPlaqueStyle());
        _contentVBox.AddChild(epiloguePlaque);

        var pad = new MarginContainer();
        pad.AddThemeConstantOverride("margin_left", 18);
        pad.AddThemeConstantOverride("margin_right", 18);
        pad.AddThemeConstantOverride("margin_top", 14);
        pad.AddThemeConstantOverride("margin_bottom", 14);
        epiloguePlaque.AddChild(pad);

        var epilogue = new Label
        {
            Text = StoryClueFormatter.GetRunEndNarrative(s),
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        epilogue.AddThemeFontSizeOverride("font_size", 16);
        epilogue.AddThemeColorOverride("font_color", primary);
        pad.AddChild(epilogue);

        string clues = StoryClueFormatter.FormatFlagsSummary(s.StoryFlags);
        string clueInfo = string.IsNullOrEmpty(clues) ? "未获额外线索" : clues;
        var summary = new Label
        {
            Text = $"行程推进：{s.VisitedNodeIds.Count} 处节点   |   剩余气血：{s.CurrentHp}/{s.MaxHp}   |   盘缠：{s.Silver} 文   |   窥真：{s.Insight}/100   |   线索：{clueInfo}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        summary.AddThemeFontSizeOverride("font_size", 13);
        summary.AddThemeColorOverride("font_color", new Color("d6cbb8"));
        _contentVBox.AddChild(summary);

        if (_onReturnToTemple is not null)
        {
            var settleBtn = new Button { Text = "回到破庙结算感悟与残卷", CustomMinimumSize = new Vector2(250, 40) };
            GreyboxThemeFactory.ApplyDarkInkButton(settleBtn, accentCrimson: true);
            settleBtn.Pressed += OnReturnTemplePressed;
            _contentVBox.AddChild(settleBtn);
        }
    }

    private static CardViewControl CreateCatalogCardWidget(CardDefinition card, bool isCorrupted, bool upgraded, int idSeed, bool clickable = true)
    {
        bool useAlt = isCorrupted && card.AltState is not null;
        CardStateDefinition face = useAlt ? card.AltState! : card.NormalState;
        bool isPurify = useAlt && string.Equals(card.CorruptionBehavior, "AWAKEN_PURIFY", StringComparison.OrdinalIgnoreCase);

        GreyboxThemeFactory.CardVisualStyle style = card.IsPollution
            ? GreyboxThemeFactory.CardVisualStyle.PollutionTainted
            : isPurify
                ? GreyboxThemeFactory.CardVisualStyle.PurifyVermilion
                : useAlt
                    ? GreyboxThemeFactory.CardVisualStyle.CorruptedBlood
                    : card.ComboRole?.ToUpperInvariant() switch
                    {
                        "OPENER" => GreyboxThemeFactory.CardVisualStyle.ComboOpenerReady,
                        "CHAINER" => GreyboxThemeFactory.CardVisualStyle.ComboChainerCyan,
                        "FINISHER" => GreyboxThemeFactory.CardVisualStyle.ComboFinisherFlame,
                        _ => GreyboxThemeFactory.CardVisualStyle.NormalPaper
                    };

        string title = upgraded ? $"{face.Name}+" : face.Name;
        string roleTag = BuildCombinedRoleBadge(card.ComboRole, card.ParryStyle, card.CardType);
        string statusHint = useAlt ? (isPurify ? "凡心定锚" : "高窥真异变") : string.Empty;
        string rules = CardTextFormatter.FormatCardRules(card, isCorrupted, upgraded);

        var widget = new CardViewControl { CustomMinimumSize = new Vector2(186, 236) };
        widget.Bind(
            instanceId: idSeed,
            name: title,
            cost: face.Cost,
            roleTag: roleTag,
            flavorText: face.FlavorText,
            statusHint: statusHint,
            canPlay: clickable,
            style: style,
            isCorruptedTier: isCorrupted,
            previewSummary: rules,
            rulesDescription: rules,
            cardId: card.Id,
            archetype: card.Archetype,
            cardType: card.CardType,
            isUltimate: card.CanSlotAsUltimate,
            isPollution: card.IsPollution,
            isPurifyAwakened: isPurify,
            mutationAmount: isCorrupted ? 0.85f : 0f);
        return widget;
    }

    private static string BuildCombinedRoleBadge(string? comboRole, string? parryStyle, string? cardType)
    {
        var parts = new List<string>(2);
        string comboCn = CardTextFormatter.FormatComboRoleCn(comboRole);
        string parryCn = CardTextFormatter.FormatParryStyleCn(parryStyle);
        if (!string.IsNullOrEmpty(comboCn)) parts.Add(comboCn);
        if (!string.IsNullOrEmpty(parryCn)) parts.Add(parryCn);
        if (parts.Count == 0)
        {
            string typeCn = CardTextFormatter.FormatCardTypeCn(cardType);
            if (!string.IsNullOrEmpty(typeCn)) parts.Add(typeCn);
        }
        return string.Join(" · ", parts);
    }

    private void OnDeckTogglePressed()
    {
        _showDeckInspector = !_showDeckInspector;
        RefreshView();
    }

    private void OnReturnTemplePressed() => _onReturnToTemple?.Invoke();
    private void OnRestartQcPressed() => InitializeRun("QINGCHENG", 202604UL);
    private void OnRestartSjPressed() => InitializeRun("COMMONER", 202604UL);

    private static string ReadRequiredJson(string path)
    {
        if (!Godot.FileAccess.FileExists(path))
            throw new InvalidOperationException($"Missing required data file: {path}");
        return Godot.FileAccess.GetFileAsString(path);
    }
}
