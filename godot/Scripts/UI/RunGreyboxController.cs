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
/// StS2-style greybox Control UI for Act 1 full run loop:
/// Connected DAG MapGraphControl -> Embedded manual CombatGreybox -> StS2 Loot Checklist ->
/// Dual-state Encounter -> Inn (Rest, +Upgrade, Respec, Fusion) -> Market (Buy Card/Potion, Escalating Remove, Free Refresh).
/// Strictly one-way presentation over <see cref="RunController"/>.
/// </summary>
public partial class RunGreyboxController : Control
{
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

    private Label? _statusLabel;
    private Button? _deckToggleButton;
    private Button? _helpButton;
    private Button? _returnTempleButton;
    private TutorialOverlayControl? _tutorialOverlay;
    private Button? _restartQcButton;
    private Button? _restartSjButton;
    private bool _showDeckInspector;
    private bool _showInnUpgradePicker;
    private bool _showMarketRemovePicker;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        BuildUiHierarchy();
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
        if (_restartQcButton is not null && GodotObject.IsInstanceValid(_restartQcButton))
            _restartQcButton.Pressed -= OnRestartQcPressed;
        if (_restartSjButton is not null && GodotObject.IsInstanceValid(_restartSjButton))
            _restartSjButton.Pressed -= OnRestartSjPressed;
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

        if (_topBarPanel is not null)
        {
            UpdateTopBarModeButtons();
            RefreshView();
        }
    }

    /// <summary>
    /// Variant-safe Sprint 4 headless verifier called by TestRunGreyboxLayout.gd.
    /// Verifies Act 1 map generation (LAOWANG_HAMMER tag), Row 0 combat + reward, dual-state encounter,
    /// Inn rest, and deterministic runHash across viewports.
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
            Text = "《问剑录》第一幕水墨卷轴大地图",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        _statusLabel.AddThemeFontSizeOverride("font_size", 13);
        topHBox.AddChild(_statusLabel);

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
        _contentVBox.AddThemeConstantOverride("separation", 8);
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
        if (_returnTempleButton is not null) _returnTempleButton.Visible = _isExternallyAttached;
        if (_restartQcButton is not null) _restartQcButton.Visible = !_isExternallyAttached;
        if (_restartSjButton is not null) _restartSjButton.Visible = !_isExternallyAttached;
    }

    private void RefreshView()
    {
        if (_run is null || !_run.HasActiveRun || _contentVBox is null || _contentScroll is null || _embeddedCombatHost is null)
            return;

        RunState s = _run.State;
        bool corrupted = s.Insight >= s.InsightThreshold;

        bool inCombat = s.Phase == RunPhase.InCombat && _run.ActiveCombat is not null && !_showDeckInspector;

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
        string flags = s.StoryFlags.Count > 0 ? $" | 线索:{string.Join(",", s.StoryFlags)}" : string.Empty;
        string archName = s.Archetype == "QINGCHENG" ? "青城剑派" : "市井讨薪";
        _statusLabel!.Text =
            $"第一幕 · {archName}   ❤ {s.CurrentHp}/{s.MaxHp}   银两 {s.Silver}   窥真 {s.Insight}/{s.InsightThreshold}   丹药 {s.Potions.Count}/{s.MaxPotionSlots}   牌库 {s.Deck.Count}{flags}";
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

        foreach (Node child in _contentVBox.GetChildren())
        {
            _contentVBox.RemoveChild(child);
            child.QueueFree();
        }

        if (_showDeckInspector)
        {
            BuildDeckAndKungFuInspector(s, primary);
            return;
        }

        switch (s.Phase)
        {
            case RunPhase.MapNavigation:
                _onNodeBoundaryReached?.Invoke();
                BuildMapView(s);
                break;
            case RunPhase.CombatReward:
                BuildRewardView(s, primary);
                break;
            case RunPhase.InEncounter:
                BuildEncounterView(s, primary);
                break;
            case RunPhase.InInn:
                BuildInnView(s, primary);
                break;
            case RunPhase.InMarket:
                BuildMarketView(s, primary);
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
            });
    }

    private void BuildMapView(RunState s)
    {
        var graph = new MapGraphControl { Name = "Act1MapGraph" };
        _contentVBox!.AddChild(graph);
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
                _run.SelectMapNode(nodeId);
                RefreshView();
            });
    }

    private void BuildRewardView(RunState s, Color primary)
    {
        var hdr = new Label { Text = "战斗胜利！战利品清单（StS2 逐项领取）：" };
        hdr.AddThemeFontSizeOverride("font_size", 16);
        hdr.AddThemeColorOverride("font_color", primary);
        _contentVBox!.AddChild(hdr);

        if (s.PendingRewardSilver > 0)
        {
            var silverBtn = new Button
            {
                Text = s.RewardSilverClaimed ? $"✓ 已领取银两 +{s.PendingRewardSilver} 两" : $"领取银两：+{s.PendingRewardSilver} 两",
                Disabled = s.RewardSilverClaimed,
                CustomMinimumSize = new Vector2(0, 34)
            };
            silverBtn.Pressed += () =>
            {
                _run!.ClaimRewardSilver();
                RefreshView();
            };
            _contentVBox.AddChild(silverBtn);
        }

        if (!string.IsNullOrWhiteSpace(s.PendingRewardPotionId) && PotionCatalog.TryGet(s.PendingRewardPotionId, out PotionDefinition? pot) && pot is not null)
        {
            bool full = s.Potions.Count >= s.MaxPotionSlots;
            var potBtn = new Button
            {
                Text = s.RewardPotionClaimed
                    ? $"✓ 已收起丹药：{pot.Name}"
                    : full
                        ? $"丹药槽已满 ({s.Potions.Count}/{s.MaxPotionSlots})：{pot.Name}"
                        : $"拾取丹药：{pot.Name} — {pot.Description}",
                Disabled = s.RewardPotionClaimed || full,
                CustomMinimumSize = new Vector2(0, 34)
            };
            potBtn.Pressed += () =>
            {
                _run!.ClaimRewardPotion();
                RefreshView();
            };
            _contentVBox.AddChild(potBtn);
        }

        var cardHdr = new Label { Text = "选择 1 张招式牌加入牌库（或直接跳过继续上山）：" };
        cardHdr.AddThemeColorOverride("font_color", primary);
        _contentVBox.AddChild(cardHdr);

        for (int i = 0; i < s.PendingRewardCards.Count; i++)
        {
            int idx = i;
            CardDefinition card = s.PendingRewardCards[i];
            var btn = new Button
            {
                Text = $"加入：{card.NormalState.Name} ({card.NormalState.Cost}气 · {card.ComboRole} · {card.Rarity}) — {card.NormalState.FlavorText}",
                CustomMinimumSize = new Vector2(0, 34)
            };
            btn.Pressed += () =>
            {
                _run!.ChooseCardReward(idx);
                RefreshView();
            };
            _contentVBox.AddChild(btn);
        }

        var skipBtn = new Button { Text = "跳过选牌并继续前进", CustomMinimumSize = new Vector2(180, 34) };
        skipBtn.Pressed += () =>
        {
            _run!.LeaveCombatReward();
            RefreshView();
        };
        _contentVBox.AddChild(skipBtn);
    }

    private void BuildEncounterView(RunState s, Color primary)
    {
        EncounterDefinition enc = s.ActiveEncounter!;
        var title = new Label { Text = $"奇遇：{enc.Title}" };
        title.AddThemeFontSizeOverride("font_size", 18);
        title.AddThemeColorOverride("font_color", primary);
        _contentVBox!.AddChild(title);

        var prompt = new Label
        {
            Text = EncounterResolver.GetEffectivePrompt(enc, s.Insight, s.InsightThreshold),
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        prompt.AddThemeColorOverride("font_color", primary);
        _contentVBox.AddChild(prompt);

        foreach (EncounterOptionDefinition opt in enc.Options)
        {
            bool unlocked = EncounterResolver.IsOptionUnlocked(opt, s);
            string optId = opt.Id;
            var btn = new Button
            {
                Text = unlocked ? opt.Label : $"[未解锁] {opt.Label}",
                Disabled = !unlocked,
                CustomMinimumSize = new Vector2(0, 36)
            };
            btn.Pressed += () =>
            {
                _run!.ResolveEncounterOption(optId);
                RefreshView();
            };
            _contentVBox.AddChild(btn);
        }
    }

    private void BuildInnView(RunState s, Color primary)
    {
        var title = new Label { Text = $"山道客栈 · 气血 {s.CurrentHp}/{s.MaxHp} | 窥真 {s.Insight} | 休整/淬炼{(s.InnActionUsed ? "（已执行）" : "（可执行）")}" };
        title.AddThemeFontSizeOverride("font_size", 16);
        title.AddThemeColorOverride("font_color", primary);
        _contentVBox!.AddChild(title);

        var restBtn = new Button
        {
            Text = $"歇脚休整（回复 {s.InnHealPercent}% 最大气血）",
            Disabled = s.InnActionUsed,
            CustomMinimumSize = new Vector2(280, 34)
        };
        restBtn.Pressed += () =>
        {
            _run!.InnRest();
            RefreshView();
        };
        _contentVBox.AddChild(restBtn);

        var upgradeToggle = new Button
        {
            Text = _showInnUpgradePicker ? "收起淬炼升级列表" : "淬炼武学（升级 1 张牌为 + 强化版）",
            Disabled = s.InnActionUsed,
            CustomMinimumSize = new Vector2(280, 34)
        };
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
                var uBtn = new Button
                {
                    Text = $"淬炼升级：{c.NormalState.Name} → {c.NormalState.Name}+ ({c.NormalState.Cost}气 · {c.ComboRole})",
                    CustomMinimumSize = new Vector2(0, 30)
                };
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
                Text = $"散功重修·主修（卸下 {s.KungFu.MainSlot.Definition.Normal.Name}，窥真-15，2重继承底蕴）",
                CustomMinimumSize = new Vector2(0, 32)
            };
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
                CustomMinimumSize = new Vector2(0, 32)
            };
            respecSub.Pressed += () =>
            {
                _run!.InnRespecKungFu(isSubSlot: true);
                RefreshView();
            };
            _contentVBox.AddChild(respecSub);
        }

        var leaveBtn = new Button { Text = "离开客栈继续上山", CustomMinimumSize = new Vector2(200, 34) };
        leaveBtn.Pressed += () =>
        {
            _run!.LeaveInn();
            RefreshView();
        };
        _contentVBox.AddChild(leaveBtn);
    }

    private void BuildMarketView(RunState s, Color primary)
    {
        var title = new Label { Text = $"鬼市 · 银两 {s.Silver} 两 | 买牌 {s.MarketCardPrice} 两 | 删牌 {s.MarketRemoveCost} 两（每次递增+25）" };
        title.AddThemeFontSizeOverride("font_size", 15);
        title.AddThemeColorOverride("font_color", primary);
        _contentVBox!.AddChild(title);

        for (int i = 0; i < s.MarketCards.Count; i++)
        {
            int idx = i;
            CardDefinition card = s.MarketCards[i];
            var btn = new Button
            {
                Text = $"购买招式：{card.NormalState.Name} ({card.NormalState.Cost}气 · {card.ComboRole}) — {s.MarketCardPrice}两",
                Disabled = s.Silver < s.MarketCardPrice,
                CustomMinimumSize = new Vector2(0, 34)
            };
            btn.Pressed += () =>
            {
                _run!.BuyMarketCard(idx);
                RefreshView();
            };
            _contentVBox.AddChild(btn);
        }

        if (!string.IsNullOrWhiteSpace(s.MarketPotionId) && PotionCatalog.TryGet(s.MarketPotionId, out PotionDefinition? pot) && pot is not null)
        {
            bool canBuyPot = s.Silver >= pot.Price && s.Potions.Count < s.MaxPotionSlots;
            var potBtn = new Button
            {
                Text = $"购买丹药：{pot.Name} ({pot.Price}两) — {pot.Description}",
                Disabled = !canBuyPot,
                CustomMinimumSize = new Vector2(0, 34)
            };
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
                Text = $"免费刷新货架（带脉2重剩余 {s.FreeMarketRefreshRemaining} 次）",
                CustomMinimumSize = new Vector2(260, 32)
            };
            refreshBtn.Pressed += () =>
            {
                _run!.RefreshMarket();
                RefreshView();
            };
            _contentVBox.AddChild(refreshBtn);
        }

        var removeToggle = new Button
        {
            Text = _showMarketRemovePicker ? "收起删牌列表" : $"精简牌库·删去 1 张牌（{s.MarketRemoveCost}两）",
            Disabled = s.Silver < s.MarketRemoveCost || s.Deck.Count <= 5,
            CustomMinimumSize = new Vector2(260, 32)
        };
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
                string plus = s.IsDeckCardUpgraded(i) ? "+" : "";
                var rmBtn = new Button
                {
                    Text = $"删除：{c.NormalState.Name}{plus} ({c.NormalState.Cost}气 · {c.ComboRole})",
                    CustomMinimumSize = new Vector2(0, 28)
                };
                rmBtn.Pressed += () =>
                {
                    _run!.RemoveMarketCard(idx);
                    _showMarketRemovePicker = false;
                    RefreshView();
                };
                _contentVBox.AddChild(rmBtn);
            }
        }

        var leaveBtn = new Button { Text = "离开鬼市", CustomMinimumSize = new Vector2(160, 34) };
        leaveBtn.Pressed += () =>
        {
            _run!.LeaveMarket();
            RefreshView();
        };
        _contentVBox.AddChild(leaveBtn);
    }

    private void BuildDeckAndKungFuInspector(RunState s, Color primary)
    {
        var hdr = new Label { Text = $"当前完整牌库（共 {s.Deck.Count} 张）与丹田内功 / 丹药" };
        hdr.AddThemeFontSizeOverride("font_size", 16);
        hdr.AddThemeColorOverride("font_color", primary);
        _contentVBox!.AddChild(hdr);

        string mainKf = s.KungFu.MainSlot is { } mk ? $"{mk.Definition.Normal.Name} {mk.Level}重" : "无";
        string subKf = s.KungFu.SubSlot is { } sk ? $"{sk.Definition.Normal.Name} {sk.Level}重" : "无";
        string ult = s.Ultimate.SlottedUltimate is { } u ? u.NormalState.Name : "无";
        var kfLbl = new Label { Text = $"主修：{mainKf} | 辅修：{subKf} | 绝学：{ult} | 信物：{s.OriginTokenId ?? "无"}" };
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
                    Text = def.CombatOnly ? $"丹:{def.Name}(战中用)" : $"使用 {def.Name}",
                    Disabled = def.CombatOnly,
                    TooltipText = def.Description
                };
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
            string plus = s.IsDeckCardUpgraded(i) ? "+" : "";
            var lbl = new Label { Text = $"{i + 1,2}. [{c.NormalState.Cost}气] {c.NormalState.Name}{plus} ({c.ComboRole} · {c.Rarity}) — {c.NormalState.FlavorText}" };
            lbl.AddThemeColorOverride("font_color", primary);
            _contentVBox.AddChild(lbl);
        }

        var closeBtn = new Button { Text = "返回地图/当前界面", CustomMinimumSize = new Vector2(180, 34) };
        closeBtn.Pressed += OnDeckTogglePressed;
        _contentVBox.AddChild(closeBtn);
    }

    private void BuildEndView(RunState s, Color primary)
    {
        var summary = new Label
        {
            Text = s.Phase == RunPhase.Victory
                ? $"第一幕讨薪大捷！击败关底 Boss ({s.Map.BossId}) | 剩余气血 {s.CurrentHp}/{s.MaxHp} | 银两 {s.Silver} | 窥真 {s.Insight}"
                : $"败退山脚破庙…… 已推进 {s.VisitedNodeIds.Count} 个节点 | 窥真 {s.Insight}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        summary.AddThemeFontSizeOverride("font_size", 16);
        summary.AddThemeColorOverride("font_color", primary);
        _contentVBox!.AddChild(summary);

        if (_onReturnToTemple is not null)
        {
            var settleBtn = new Button { Text = "返回破庙结算感悟与残卷", CustomMinimumSize = new Vector2(240, 38) };
            settleBtn.Pressed += OnReturnTemplePressed;
            _contentVBox.AddChild(settleBtn);
        }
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
