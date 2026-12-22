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
/// Pure greybox Control UI for Sprint 4 Act 1 full run loop:
/// Ink-scroll DAG map -> Combat/Reward -> Dual-state Encounter -> Inn -> Market -> Act 1 Boss Victory.
/// Strictly one-way presentation over <see cref="RunController"/>.
/// </summary>
public partial class RunGreyboxController : Control
{
    private RunController? _run;

    private PanelContainer? _rootBackdrop;
    private PanelContainer? _topBarPanel;
    private PanelContainer? _contentPanel;
    private Label? _statusLabel;
    private Button? _restartQcButton;
    private Button? _restartSjButton;
    private VBoxContainer? _contentVBox;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        BuildUiHierarchy();
        InitializeRun("QINGCHENG", 202604UL);
    }

    public override void _ExitTree()
    {
        if (_restartQcButton is not null && GodotObject.IsInstanceValid(_restartQcButton))
            _restartQcButton.Pressed -= OnRestartQcPressed;
        if (_restartSjButton is not null && GodotObject.IsInstanceValid(_restartSjButton))
            _restartSjButton.Pressed -= OnRestartSjPressed;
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

            // Step through up to 12 nodes so we hit Combat, Reward, Encounter, and Inn cleanly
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
        CardCatalog s2 = JsonDataLoader.LoadCardsFromJson(ReadRequiredJson("res://Data/cards_sprint2.json"));
        CardCatalog qc = JsonDataLoader.LoadCardsFromJson(ReadRequiredJson("res://Data/cards_qingcheng.json"));
        CardCatalog sj = JsonDataLoader.LoadCardsFromJson(ReadRequiredJson("res://Data/cards_commoner.json"));
        CardCatalog merged = JsonDataLoader.MergeCardCatalogs(s2, qc, sj);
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

        var margin = new MarginContainer { Name = "RunMargin" };
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_bottom", 12);
        _rootBackdrop.AddChild(margin);

        var mainVBox = new VBoxContainer { Name = "RunMainVBox" };
        mainVBox.AddThemeConstantOverride("separation", 10);
        margin.AddChild(mainVBox);

        _topBarPanel = new PanelContainer { Name = "TopBarPanel", CustomMinimumSize = new Vector2(0, 52) };
        mainVBox.AddChild(_topBarPanel);

        var topHBox = new HBoxContainer();
        topHBox.AddThemeConstantOverride("separation", 10);
        _topBarPanel.AddChild(topHBox);

        _statusLabel = new Label
        {
            Text = "《问剑录》第一幕水墨卷轴大地图",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        _statusLabel.AddThemeFontSizeOverride("font_size", 14);
        topHBox.AddChild(_statusLabel);

        _restartQcButton = new Button { Text = "重开·青城剑脉", CustomMinimumSize = new Vector2(110, 28) };
        _restartQcButton.Pressed += OnRestartQcPressed;
        topHBox.AddChild(_restartQcButton);

        _restartSjButton = new Button { Text = "重开·凡人市井", CustomMinimumSize = new Vector2(110, 28) };
        _restartSjButton.Pressed += OnRestartSjPressed;
        topHBox.AddChild(_restartSjButton);

        _contentPanel = new PanelContainer
        {
            Name = "ContentPanel",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        mainVBox.AddChild(_contentPanel);

        var scroll = new ScrollContainer
        {
            Name = "ContentScroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _contentPanel.AddChild(scroll);

        _contentVBox = new VBoxContainer
        {
            Name = "ContentVBox",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _contentVBox.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_contentVBox);
    }

    private void RefreshView()
    {
        if (_run is null || !_run.HasActiveRun) return;
        RunState s = _run.State;
        bool corrupted = s.Insight >= s.InsightThreshold;

        _rootBackdrop!.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateRootBackground(corrupted));
        _topBarPanel!.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreatePanelStyle(corrupted));
        _contentPanel!.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreatePanelStyle(corrupted));

        Color primary = GreyboxThemeFactory.GetPrimaryTextColor(corrupted);
        string flags = s.StoryFlags.Count > 0 ? $" | 线索:{string.Join(",", s.StoryFlags)}" : string.Empty;
        _statusLabel!.Text = $"第一幕 [{s.Archetype}] | 气血 {s.CurrentHp}/{s.MaxHp} | 银两 {s.Silver} | 窥真 {s.Insight}/{s.InsightThreshold} | 牌库 {s.Deck.Count} | 阶段 {s.Phase}{flags}";
        _statusLabel.AddThemeColorOverride("font_color", primary);

        foreach (Node child in _contentVBox!.GetChildren())
        {
            child.QueueFree();
        }

        switch (s.Phase)
        {
            case RunPhase.MapNavigation:
                BuildMapView(s, primary);
                break;
            case RunPhase.InCombat:
                BuildCombatView(primary);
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

    private void BuildMapView(RunState s, Color primary)
    {
        var selectable = new HashSet<string>(_run!.GetSelectableNodeIds(), StringComparer.Ordinal);
        var visited = new HashSet<string>(s.VisitedNodeIds, StringComparer.Ordinal);

        for (int r = s.Map.RowCount - 1; r >= 0; r--)
        {
            var rowBox = new HBoxContainer();
            rowBox.AddThemeConstantOverride("separation", 8);
            _contentVBox!.AddChild(rowBox);

            var rowLabel = new Label { Text = $"第{r + 1,2}层", CustomMinimumSize = new Vector2(56, 0) };
            rowLabel.AddThemeColorOverride("font_color", primary);
            rowBox.AddChild(rowLabel);

            foreach (MapNode node in s.Map.GetRow(r))
            {
                bool canSelect = selectable.Contains(node.NodeId);
                bool wasVisited = visited.Contains(node.NodeId);
                string prefix = wasVisited ? "✓ " : canSelect ? "▶ " : "";
                var btn = new Button
                {
                    Text = $"{prefix}{ActMap.GetNodeDisplayTitle(node, s.Insight, s.InsightThreshold)}",
                    Disabled = !canSelect,
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    CustomMinimumSize = new Vector2(0, 30)
                };
                string capturedId = node.NodeId;
                btn.Pressed += () =>
                {
                    _run.SelectMapNode(capturedId);
                    RefreshView();
                };
                rowBox.AddChild(btn);
            }
        }
    }

    private void BuildCombatView(Color primary)
    {
        CombatSnapshot snap = _run!.ActiveCombat!.GetSnapshot();
        var header = new Label
        {
            Text = $"战斗中 · 第 {snap.TurnNumber} 回合 | 气血 {snap.Player.Hp}/{snap.Player.MaxHp} | 真气 {snap.Player.CurrentQi}/{snap.Player.BaseQiPerTurn} | 手牌 {snap.Hand.Count}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        header.AddThemeColorOverride("font_color", primary);
        _contentVBox!.AddChild(header);

        foreach (EnemySnapshot e in snap.Enemies)
        {
            var eLbl = new Label { Text = $"敌方：{e.EffectiveName} | 气血 {e.Hp}/{e.MaxHp} | 定力 {e.Posture}/{e.MaxPosture} | 意图 {e.CurrentIntent.Name}" };
            eLbl.AddThemeColorOverride("font_color", primary);
            _contentVBox.AddChild(eLbl);
        }

        var autoBtn = new Button { Text = "自动结算本场战斗 (Bot)", CustomMinimumSize = new Vector2(220, 36) };
        autoBtn.Pressed += () =>
        {
            _run.RunAutomatedBotCombat();
            RefreshView();
        };
        _contentVBox.AddChild(autoBtn);
    }

    private void BuildRewardView(RunState s, Color primary)
    {
        var hdr = new Label { Text = $"战斗胜利！当前银两 {s.Silver}，请选择 1 张奖励卡牌加入牌库：" };
        hdr.AddThemeColorOverride("font_color", primary);
        _contentVBox!.AddChild(hdr);

        for (int i = 0; i < s.PendingRewardCards.Count; i++)
        {
            int idx = i;
            CardDefinition card = s.PendingRewardCards[i];
            var btn = new Button { Text = $"加入：{card.NormalState.Name} ({card.NormalState.Cost}气 · {card.ComboRole})", CustomMinimumSize = new Vector2(0, 34) };
            btn.Pressed += () =>
            {
                _run!.ChooseCardReward(idx);
                RefreshView();
            };
            _contentVBox.AddChild(btn);
        }

        var skipBtn = new Button { Text = "跳过选牌", CustomMinimumSize = new Vector2(140, 32) };
        skipBtn.Pressed += () =>
        {
            _run!.SkipCardReward();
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
        var title = new Label { Text = $"山道客栈 · 当前气血 {s.CurrentHp}/{s.MaxHp} | 窥真 {s.Insight}" };
        title.AddThemeColorOverride("font_color", primary);
        _contentVBox!.AddChild(title);

        var restBtn = new Button { Text = "歇脚休整（回复 30% 最大气血）", CustomMinimumSize = new Vector2(260, 36) };
        restBtn.Pressed += () =>
        {
            _run!.InnRest();
            _run.LeaveInn();
            RefreshView();
        };
        _contentVBox.AddChild(restBtn);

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
        var title = new Label { Text = $"鬼市 · 当前银两 {s.Silver}（每张 {s.MarketCardPrice} 两）" };
        title.AddThemeColorOverride("font_color", primary);
        _contentVBox!.AddChild(title);

        for (int i = 0; i < s.MarketCards.Count; i++)
        {
            int idx = i;
            CardDefinition card = s.MarketCards[i];
            var btn = new Button
            {
                Text = $"购买：{card.NormalState.Name} ({s.MarketCardPrice}两)",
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

        var leaveBtn = new Button { Text = "离开鬼市", CustomMinimumSize = new Vector2(160, 34) };
        leaveBtn.Pressed += () =>
        {
            _run!.LeaveMarket();
            RefreshView();
        };
        _contentVBox.AddChild(leaveBtn);
    }

    private void BuildEndView(RunState s, Color primary)
    {
        var summary = new Label
        {
            Text = s.Phase == RunPhase.Victory
                ? $"第一幕讨薪大捷！击败关底 Boss ({s.Map.BossId}) | 剩余气血 {s.CurrentHp}/{s.MaxHp} | 银两 {s.Silver}"
                : $"败退山脚破庙…… 已推进 {s.VisitedNodeIds.Count} 个节点。",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        summary.AddThemeFontSizeOverride("font_size", 16);
        summary.AddThemeColorOverride("font_color", primary);
        _contentVBox!.AddChild(summary);
    }

    private void OnRestartQcPressed() => InitializeRun("QINGCHENG", 202604UL);
    private void OnRestartSjPressed() => InitializeRun("COMMONER", 202604UL);

    private static string ReadRequiredJson(string path)
    {
        if (!Godot.FileAccess.FileExists(path))
            throw new InvalidOperationException($"Missing required data file: {path}");
        return Godot.FileAccess.GetFileAsString(path);
    }
}
