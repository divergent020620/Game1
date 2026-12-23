#:project ../../../src/WenJianLu.Core/WenJianLu.Core.csproj
#:property PublishAot=false
// 评审附件。仓库根目录运行 dotnet run --file docs/reviews/2026-12-23/FirstRunProbe.cs
// 只读取项目牌表，所有开局都是临时对象。输出诊断数据，不读写玩家存档。
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using WenJianLu.Core.Data;
using WenJianLu.Core.Deck;
using WenJianLu.Core.Encounters;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;
using WenJianLu.Core.Map;
using WenJianLu.Core.Meta;
using WenJianLu.Core.Run;

Console.OutputEncoding = new UTF8Encoding(false);
const ulong seed = 20261223;
const int count = 1000;
string Data(string name) => Path.Combine("godot", "Data", name + ".json");
CardCatalog Cards(string name) => JsonDataLoader.LoadCardsFromFile(Data("cards_" + name));
var starter = Cards("starter");
var qc = Cards("qingcheng");
var sj = Cards("commoner");
var all = JsonDataLoader.MergeCardCatalogs(starter, Cards("sprint2"), qc, sj);
var enemies = JsonDataLoader.LoadEnemiesFromFile(Data("enemies_act1"));
var kungFu = KungFuDataLoader.LoadFromFile(Data("kungfu"));
var encounters = EncounterDataLoader.LoadFromFile(Data("encounters_act1"));
string[] roles = ["OPENER", "CHAINER", "FINISHER"];
string[] knock = ["sj_qiaomen", "sj_biandan", "sj_lingtou"];
string[] sharpen = ["sj_modao", "sj_biandan", "sj_lingtou"];

RunController Start(ulong runSeed, string[] replacements, string? preset = null)
{
    var run = new RunController(all, qc, sj, enemies, kungFu, encounters);
    if (preset != null) run.StartNewRun(runSeed, preset);
    else run.StartNewRunWithMeta(runSeed, new MetaSaveData(), starter);
    for (int i = 0; i < replacements.Length; i++)
    {
        if (run.State.Deck[i].Id != "base_strike") throw new InvalidOperationException("起始牌序已变，请更新试验。");
        run.State.Deck[i] = all.CardsById[replacements[i]];
    }
    return run;
}

int MissingFirst(List<CardDefinition> pool, RunState state)
{
    foreach (string role in roles)
    {
        if (state.Deck.Any(c => c.ComboRole == role)) continue;
        int index = pool.FindIndex(c => c.ComboRole == role);
        if (index >= 0) return index;
    }
    return 0;
}

int Rank(RunState s, string id) => s.Map.GetNode(id).NodeType switch
{
    MapNodeType.Inn when s.CurrentHp < s.MaxHp * 0.7 => 0,
    MapNodeType.Market when s.Silver >= s.MarketCardPrice => 1,
    MapNodeType.Encounter => 2,
    MapNodeType.Inn => 3,
    MapNodeType.Combat => 4,
    MapNodeType.Market => 5,
    _ => 6
};

void Simulate(string label, string[] replace, bool fill = false, bool route = false, string? preset = null)
{
    var totals = new SortedDictionary<string, int>();
    void Add(string metric, bool happened) => totals[metric] = totals.GetValueOrDefault(metric) + (happened ? 1 : 0);
    int firstLoss = 0;
    for (int sample = 0; sample < count; sample++)
    {
        var run = Start(seed + (ulong)sample, replace, preset);
        var s = run.State;
        int fights = 0, steps = 0;
        bool combo = false, early = false, boss = false, audit = false, crossed = false, full = false;
        while (s.Phase is not (RunPhase.Victory or RunPhase.Defeat))
        {
            if (++steps > 80) throw new InvalidOperationException($"{label} seed={s.MasterSeed} 未结局");
            crossed |= s.Insight >= 60;
            switch (s.Phase)
            {
                case RunPhase.MapNavigation:
                    var options = run.GetSelectableNodeIds();
                    run.SelectMapNode(route ? options.OrderBy(id => Rank(s, id)).First() : options[0]);
                    break;
                case RunPhase.InCombat:
                    var engine = run.ActiveCombat!;
                    var before = engine.GetSnapshot();
                    fights++;
                    full |= roles.All(role => s.Deck.Any(c => c.ComboRole == role));
                    boss |= s.Map.GetNode(s.CurrentNodeId!).NodeType == MapNodeType.Boss;
                    if (route)
                    {
                        for (int i = s.Potions.Count - 1; i >= 0; i--)
                        {
                            var potion = PotionCatalog.GetRequired(s.Potions[i]);
                            if (potion.Id == PotionCatalog.IdJinChuang && before.Player.Hp > before.Player.MaxHp - 15) continue;
                            if (potion.Id == PotionCatalog.IdTieBu && before.Enemies[0].CurrentIntent.Damage <= 0) continue;
                            if (!run.UsePotion(i, potion.RequiresEnemyTarget ? 0 : null)) throw new InvalidOperationException(potion.Id);
                        }
                    }
                    if (run.RunAutomatedBotCombat() == CombatOutcome.Ongoing) throw new InvalidOperationException("战斗未结束");
                    var events = engine.AllEvents;
                    // 单出收势也可能进入 Finished，只记从承接段打出的收势。
                    bool finished = events.OfType<ComboStateChangedEvent>().Any(e =>
                        e.PreviousStage == ComboStage.Chained && e.TriggeredRole == ComboRole.Finisher);
                    early |= fights <= 3 && finished;
                    combo |= finished;
                    crossed |= events.OfType<InsightChangedEvent>().Any(e => e.NewInsight >= 60);
                    audit |= events.Any(e => e is LedgerAuditedEvent);
                    if (fights == 1)
                    {
                        firstLoss += before.Player.Hp - engine.GetSnapshot().Player.Hp;
                        Add("首胜", s.Phase == RunPhase.CombatReward);
                        Add("首战三段", finished);
                        Add("首战核账", audit);
                        Add("首战破招", events.Any(e => e is StaggerBreakTriggeredEvent));
                        Add("首战牌给怨念", events.OfType<LedgerGrudgeChangedEvent>().Any(e => e.Delta > 0 && e.Reason == "CardEffect"));
                        Add("首战奖励重样", s.PendingRewardCards.Select(c => c.Id).Distinct().Count() < s.PendingRewardCards.Count);
                    }
                    break;
                case RunPhase.CombatReward:
                    run.ClaimRewardSilver();
                    run.ClaimRewardPotion();
                    if (s.Deck.Count < 17 && s.PendingRewardCards.Count > 0)
                        run.ChooseCardReward(fill || route ? MissingFirst(s.PendingRewardCards, s) : 0);
                    else run.SkipCardReward();
                    break;
                case RunPhase.InEncounter:
                    var choice = s.ActiveEncounter!.Options.First(o => EncounterResolver.IsOptionUnlocked(o, s));
                    run.ResolveEncounterOption(choice.Id);
                    break;
                case RunPhase.InInn:
                    if (s.CurrentHp < s.MaxHp * 70 / 100) run.InnRest();
                    else run.InnUpgradeCard(0);
                    run.LeaveInn();
                    break;
                case RunPhase.InMarket:
                    while (route && s.MarketCards.Count > 0 && s.Silver >= s.MarketCardPrice && s.Deck.Count < 17)
                    {
                        int match = s.MarketCards.FindIndex(c => roles.Contains(c.ComboRole) && !s.Deck.Any(d => d.ComboRole == c.ComboRole));
                        if (!run.BuyMarketCard(Math.Max(0, match))) throw new InvalidOperationException("购牌失败");
                    }
                    run.LeaveMarket();
                    break;
            }
        }
        Add("前三战三段", early);
        Add("开战牌库曾齐", full);
        Add("全局曾三段", combo);
        Add("全局曾核账", audit);
        Add("曾到60", crossed || s.Insight >= 60);
        Add("拿过老王线索", s.StoryFlags.Contains("LAOWANG_CLUE_1"));
        Add("抵达首领", boss);
        Add("第4至6节点战败", s.Phase == RunPhase.Defeat && s.VisitedNodeIds.Count is >= 4 and <= 6);
        Add("通关", s.Phase == RunPhase.Victory);
    }
    Console.WriteLine($"{label}  首战平均净失血={firstLoss / (double)count:F2}  " + string.Join("  ", totals.Select(x => $"{x.Key}={x.Value}")));
}

void Play(CombatEngine battle, string id)
{
    var snap = battle.GetSnapshot();
    var card = snap.Hand.First(c => c.Definition.Id == id);
    var view = battle.GetEffectiveCardView(card, 0);
    var result = battle.PlayCard(card.InstanceId, view.RequiresEnemyTarget ? 0 : null);
    if (!result.Accepted) throw new InvalidOperationException(result.RejectionReason);
    var end = battle.GetSnapshot();
    var enemy = end.Enemies[0];
    Console.WriteLine($"{view.Name} 预览 {view.RulesDescription} 实扣 {snap.Enemies[0].Hp - enemy.Hp}，敌余血 {enemy.Hp}、架势 {enemy.Block}、定力 {enemy.Posture}、欠账 {enemy.Debt}，我方架势 {end.Player.Block}");
}

CombatEngine Fixture(int insight, params string[] cards)
{
    var battle = new CombatEngine();
    var result = battle.StartCombat(seed, cards.Select(id => all.CardsById[id]).ToArray(),
        [enemies.EnemiesById["enemy_03_sweeper"]], initialInsight: insight, cardCatalog: all, enemyCatalog: enemies);
    if (!result.Accepted) throw new InvalidOperationException(result.RejectionReason);
    return battle;
}

// 快照式静态排查。只检查 ApplyStatus 中显式的分支，不能替代单卡行为测试。
static IEnumerable<string> Statuses(JsonElement element)
{
    if (element.ValueKind == JsonValueKind.Array)
    {
        foreach (var child in element.EnumerateArray())
            foreach (string status in Statuses(child)) yield return status;
    }
    else if (element.ValueKind == JsonValueKind.Object)
    {
        if (element.TryGetProperty("op", out var op) && op.GetString() == "APPLY_STATUS")
            yield return element.GetProperty("status").GetString()!;
        foreach (var prop in element.EnumerateObject())
            foreach (string status in Statuses(prop.Value)) yield return status;
    }
}
var context = File.ReadAllText("src/WenJianLu.Core/Actions/CombatActionContext.cs");
var handler = context.Split("public void ApplyStatus(")[1].Split("public bool EvaluateCondition(")[0];
var cases = Regex.Matches(handler, "case \\\"([A-Z0-9_]+)\\\"").Select(m => m.Groups[1].Value).ToHashSet();
var configured = new HashSet<string>();
int affected = 0;
foreach (string file in new[] { "cards_commoner", "cards_qingcheng" })
{
    using var data = JsonDocument.Parse(File.ReadAllText(Data(file)));
    foreach (var card in data.RootElement.GetProperty("cards").EnumerateArray())
    {
        var statuses = Statuses(card).ToHashSet();
        configured.UnionWith(statuses);
        if (statuses.IsSubsetOf(cases)) continue;
        affected++;
        Console.WriteLine($"核查 {card.GetProperty("id")}  {string.Join(", ", statuses.Except(cases))}");
    }
}
Console.WriteLine($"状态 {configured.Count} 种，缺少显式分支 {configured.Except(cases).Count()} 种，涉及 {affected} 张牌");

foreach (int insight in new[] { 0, 60 })
{
    var engine = Fixture(insight, "qc_bajian", "qc_yunlong", "qc_guiqiao", "base_strike", "base_defend");
    var previews = qc.CardsById.Values.Concat(sj.CardsById.Values)
        .Select(c => engine.GetEffectiveCardView(new CardInstanceSnapshot(999, c, false, 0), 0));
    Console.WriteLine($"窥真 {insight} 仅显示风味文案的牌  " +
        string.Join("、", previews.Where(v => v.RulesDescription == v.FlavorText).Select(v => v.Name)));
    if (insight == 0) foreach (string id in new[] { "qc_bajian", "qc_yunlong", "qc_guiqiao" }) Play(engine, id);
}
// 同一张异变牌，交换出牌顺序。测试目标无甲，开局没有内功和增益。
foreach (bool chain in new[] { false, true })
{
    var fight = Fixture(60, "qc_bajian", "qc_yunlong", "qc_guiqiao", "base_strike", "base_defend");
    if (chain) Play(fight, "qc_bajian");
    var before = fight.GetSnapshot();
    Play(fight, "qc_yunlong");
    var after = fight.GetSnapshot();
    Console.WriteLine($"承接 {chain}，定力减少 {before.Enemies[0].Posture - after.Enemies[0].Posture}，自己失血 {before.Player.Hp - after.Player.Hp}");
}
var second = Fixture(0, "base_defend", "qc_qingfeng", "base_strike", "qc_yunlong", "base_breathe");
Play(second, "base_defend");
Play(second, "qc_qingfeng");

foreach (bool now in new[] { true, false })
{
    var run = Start(6, knock);
    run.SelectMapNode(run.GetSelectableNodeIds()[0]);
    var engine = run.ActiveCombat!;
    Console.WriteLine($"种子 6，{engine.GetSnapshot().Enemies[0].EffectiveName}，第 {(now ? 1 : 2)} 回合核账");
    Play(engine, knock[0]);
    if (now && !engine.AuditLedger().Accepted) throw new InvalidOperationException("核账失败");
    Play(engine, knock[1]);
    Play(engine, knock[2]);
    if (!engine.EndPlayerTurn().Accepted) throw new InvalidOperationException("回合未结束");
    if (!now && !engine.AuditLedger().Accepted) throw new InvalidOperationException("核账失败");
    Play(engine, "base_lunge");
}

Console.WriteLine($"各组 {count} 局，种子从 {seed} 递增");
Simulate("新档", []);
Simulate("新档补段", [], fill: true);
Simulate("磨刀", sharpen);
Simulate("敲门", knock);
Simulate("新档选路", [], route: true);
Simulate("敲门选路", knock, route: true);
Simulate("预设青城", [], preset: "QINGCHENG");
Simulate("预设市井", [], preset: "COMMONER");
