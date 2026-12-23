using System.Text.RegularExpressions;
using WenJianLu.Core.Data;
using WenJianLu.Core.Deck;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;
using Xunit;

namespace WenJianLu.Core.Tests;

public sealed class CardRulesAndStatusAuditTests
{
    private static CardCatalog LoadQingCheng() => JsonDataLoader.LoadCardsFromFile(Fixture.DataPath("cards_qingcheng.json"));
    private static CardCatalog LoadCommoner() => JsonDataLoader.LoadCardsFromFile(Fixture.DataPath("cards_commoner.json"));
    private static EnemyCatalog LoadAct1Enemies() => JsonDataLoader.LoadEnemiesFromFile(Fixture.DataPath("enemies_act1.json"));

    private static CardDefinition MakeCard(string id, string comboRole = "NONE", int cost = 0, params CardEffectDefinition[] effects)
        => new(id, "NONE", "BASIC", "SKILL", comboRole, "NONE", false, "NONE",
            new CardStateDefinition(id, "", "", cost, effects), null);

    private static EnemyDefinition MakeEnemy(string id, string intentName, string style, int damage, int hp = 100,
        int posture = 6, int hits = 1, int block = 0)
        => new(id, 1, "DUMMY", hp, posture, id, id,
            [new EnemyLoopActionDefinition(0, new EnemyIntentDefinition(intentName, style, damage, block, hits: hits), null)]);

    private static CardInstanceSnapshot HandCard(CombatEngine engine, string cardId)
        => engine.GetSnapshot().Hand.First(c => c.Definition.Id == cardId);

    private static void CollectStatuses(IReadOnlyList<CardEffectDefinition>? effects, HashSet<string> statuses)
    {
        if (effects is null) return;
        foreach (var effect in effects)
        {
            if (effect is null) continue;
            if (string.Equals(effect.Op, "APPLY_STATUS", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(effect.Status))
            {
                statuses.Add(effect.Status!.Trim().ToUpperInvariant());
            }
            CollectStatuses(effect.Then, statuses);
            CollectStatuses(effect.IfTrue, statuses);
            CollectStatuses(effect.IfFalse, statuses);
            CollectStatuses(effect.ParryCounterEffects, statuses);
        }
    }

    // ---- Task 1 & 4: 192 dual-state/upgrade rule-text combinations ----

    [Fact]
    public void All48Cards_DualState_UpgradeCombinations_ProduceRealChineseRulesText()
    {
        var cards = LoadQingCheng().CardsById.Values.Concat(LoadCommoner().CardsById.Values).ToList();
        Assert.Equal(48, cards.Count);

        var leakedEnum = new Regex(@"[A-Z]{2,}(_[A-Z0-9]+)+|[A-Z]{4,}", RegexOptions.CultureInvariant);
        int combinations = 0;

        foreach (var card in cards)
        {
            foreach (bool corrupted in new[] { false, true })
            {
                var state = corrupted && card.AltState is not null ? card.AltState : card.NormalState;
                foreach (bool upgraded in new[] { false, true })
                {
                    combinations++;
                    string rules = CardTextFormatter.FormatCardRules(card, corrupted, upgraded);
                    Assert.False(string.IsNullOrWhiteSpace(rules), $"{card.Id} produced empty rules.");
                    Assert.NotEqual(state.FlavorText, rules);
                    Assert.Contains(rules, ch => ch >= 0x4E00 && ch <= 0x9FFF);
                    var match = leakedEnum.Match(rules);
                    Assert.False(match.Success, $"{card.Id} (corrupted={corrupted}, upgraded={upgraded}) leaked enum '{match.Value}': {rules}");
                }
            }

            string diff = CardTextFormatter.FormatCardUpgradeDiff(card, false);
            Assert.Contains("原版 → 升级(+)", diff);
            Assert.False(string.IsNullOrWhiteSpace(diff));
        }

        Assert.Equal(192, combinations);
    }

    [Fact]
    public void CardTextFormatter_MapsRolesRaritiesParryStylesAndCardTypes()
    {
        Assert.Equal("一·起手", CardTextFormatter.FormatComboRoleCn("OPENER"));
        Assert.Equal("二·承接", CardTextFormatter.FormatComboRoleCn("chainER"));
        Assert.Equal("三·收势", CardTextFormatter.FormatComboRoleCn("FINISHER"));
        Assert.Equal(string.Empty, CardTextFormatter.FormatComboRoleCn("NONE"));
        Assert.Equal("基础", CardTextFormatter.FormatRarityCn("BASIC"));
        Assert.Equal("基础", CardTextFormatter.FormatRarityCn("STARTER"));
        Assert.Equal("寻常", CardTextFormatter.FormatRarityCn("COMMON"));
        Assert.Equal("珍稀", CardTextFormatter.FormatRarityCn("RARE"));
        Assert.Equal("绝学", CardTextFormatter.FormatRarityCn("ULTIMATE"));
        Assert.Equal("污染", CardTextFormatter.FormatRarityCn("POLLUTION"));
        Assert.Equal("柔破刚", CardTextFormatter.FormatParryStyleCn("SOFT"));
        Assert.Equal("刚破快", CardTextFormatter.FormatParryStyleCn("HARD"));
        Assert.Equal("攻招", CardTextFormatter.FormatCardTypeCn("ATTACK"));
        Assert.Equal("招架", CardTextFormatter.FormatCardTypeCn("PARRY"));
        Assert.Equal("身法", CardTextFormatter.FormatCardTypeCn("SKILL"));
        Assert.Equal("功法", CardTextFormatter.FormatCardTypeCn("POWER"));
        Assert.Equal("污染", CardTextFormatter.FormatCardTypeCn("POLLUTION"));
    }

    [Fact]
    public void BranchAndConditionalRules_IncludeBothOutcomes()
    {
        var qc = LoadQingCheng();
        var sj = LoadCommoner();

        string yunlong = CardTextFormatter.FormatCardRules(qc.CardsById["qc_yunlong"], false, false);
        Assert.Contains("单出 6 伤；承接改为 6×2 伤并削 1 定力", yunlong);

        string nigu = CardTextFormatter.FormatCardRules(qc.CardsById["qc_yunlong"], true, false);
        Assert.Contains("单出 8×2 伤并削 2 定力", nigu);
        Assert.Contains("承接改为 8×3 伤、自损 2 血", nigu);

        string chaidao = CardTextFormatter.FormatCardRules(sj.CardsById["sj_chaidao"], false, false);
        Assert.Contains("造成 7 伤；对手有架势或防守时改为 11 伤并削 1 定力", chaidao);

        string qingfeng = CardTextFormatter.FormatCardRules(qc.CardsById["qc_qingfeng"], false, false);
        Assert.Contains("仅本回合首张牌可打出", qingfeng);
        Assert.Contains("视为满足起手条件", qingfeng);
    }

    // ---- Task 3: all JSON APPLY_STATUS values have explicit branches ----

    [Fact]
    public void EveryJsonApplyStatusValue_HasExplicitCaseBranchInApplyStatus()
    {
        var statuses = new HashSet<string>(StringComparer.Ordinal);
        foreach (var catalog in new[] { LoadQingCheng(), LoadCommoner() })
        {
            foreach (var card in catalog.CardsById.Values)
            {
                CollectStatuses(card.NormalState.Effects, statuses);
                if (card.AltState is not null) CollectStatuses(card.AltState.Effects, statuses);
            }
        }

        Assert.True(statuses.Count >= 36, $"Expected at least 36 distinct APPLY_STATUS values, got {statuses.Count}.");

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "WenJianLu.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        string path = Path.Combine(dir!.FullName, "src", "WenJianLu.Core", "Actions", "CombatActionContext.cs");
        string source = File.ReadAllText(path);
        int start = source.IndexOf("public void ApplyStatus(", StringComparison.Ordinal);
        int end = source.IndexOf("public bool EvaluateCondition(", start, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        string methodBody = source[start..end];

        foreach (string status in statuses)
        {
            Assert.Contains($"case \"{status}\":", methodBody);
        }
    }

    // ---- Task 2 & 4: preview matches actual settlement ----

    [Fact]
    public void ComboPreview_MatchesActualDamage_AgainstUnarmoredNonStaggeredSweeper()
    {
        var qc = LoadQingCheng();
        var enemies = LoadAct1Enemies();
        var sweeper = enemies.EnemiesById["enemy_03_sweeper"];
        var deck = new[] { qc.CardsById["qc_bajian"], qc.CardsById["qc_yunlong"], qc.CardsById["qc_guiqiao"] };

        var engine = new CombatEngine();
        var start = engine.StartCombat(4242UL, deck, [sweeper], cardCatalog: qc, enemyCatalog: enemies);
        Assert.True(start.Accepted, start.RejectionReason);

        Assert.Equal(48, engine.GetSnapshot().Enemies[0].Hp);
        Assert.Equal(0, engine.GetSnapshot().Enemies[0].Block);
        Assert.Equal(0, engine.GetSnapshot().Enemies[0].BoneArmor);
        Assert.False(engine.GetSnapshot().Enemies[0].IsStunned);

        // 1) 拔剑式: preview 5, actual 5.
        var bajian = HandCard(engine, "qc_bajian");
        var bajianView = engine.GetEffectiveCardView(bajian, 0);
        Assert.Equal(5, bajianView.PreviewDamage);
        Assert.Equal(1, bajianView.PreviewHits);
        int hpBefore = engine.GetSnapshot().Enemies[0].Hp;
        var r1 = engine.PlayCard(bajian.InstanceId, 0);
        Assert.True(r1.Accepted, r1.RejectionReason);
        Assert.Equal(bajianView.PreviewDamage, hpBefore - engine.GetSnapshot().Enemies[0].Hp);
        Assert.Equal(43, engine.GetSnapshot().Enemies[0].Hp);
        Assert.Equal(1, engine.GetSnapshot().Player.SwordIntent);

        // 2) 云龙三折 (chained): preview 6×2, actual 12.
        var yunlong = HandCard(engine, "qc_yunlong");
        var yunlongView = engine.GetEffectiveCardView(yunlong, 0);
        Assert.Equal("云龙三折", yunlongView.Name);
        Assert.Equal(6, yunlongView.PreviewDamage);
        Assert.Equal(2, yunlongView.PreviewHits);
        Assert.Contains("单出 6 伤", yunlongView.RulesDescription);
        Assert.Contains("承接改为 6×2 伤", yunlongView.RulesDescription);
        hpBefore = engine.GetSnapshot().Enemies[0].Hp;
        var r2 = engine.PlayCard(yunlong.InstanceId, 0);
        Assert.True(r2.Accepted, r2.RejectionReason);
        Assert.Equal(yunlongView.PreviewDamage * yunlongView.PreviewHits, hpBefore - engine.GetSnapshot().Enemies[0].Hp);
        Assert.Equal(31, engine.GetSnapshot().Enemies[0].Hp);
        Assert.Equal(4, engine.GetSnapshot().Enemies[0].Posture);

        // 3) 归鞘斩 (finisher, 1 sword intent): preview 12 (9 + 1×3), actual 12 — no hidden ×1.5.
        var guiqiao = HandCard(engine, "qc_guiqiao");
        var guiqiaoView = engine.GetEffectiveCardView(guiqiao, 0);
        Assert.Equal(12, guiqiaoView.BaseDamage);
        Assert.Equal(12, guiqiaoView.PreviewDamage);
        Assert.Equal(1, guiqiaoView.PreviewHits);
        hpBefore = engine.GetSnapshot().Enemies[0].Hp;
        var r3 = engine.PlayCard(guiqiao.InstanceId, 0);
        Assert.True(r3.Accepted, r3.RejectionReason);
        Assert.Equal(guiqiaoView.PreviewDamage, hpBefore - engine.GetSnapshot().Enemies[0].Hp);
        Assert.Equal(19, engine.GetSnapshot().Enemies[0].Hp);
        Assert.Equal(0, engine.GetSnapshot().Player.SwordIntent);
        Assert.Equal(6, engine.GetSnapshot().Player.Block);
    }

    [Fact]
    public void NiguSanCuo_UnchainedDeals16AndBreaksPosture2_ChainedDeals24AndSelfHarms2WithoutPostureBreak()
    {
        var qc = LoadQingCheng();
        var enemies = LoadAct1Enemies();
        var sweeper = enemies.EnemiesById["enemy_03_sweeper"];
        var yunlong = qc.CardsById["qc_yunlong"];
        var opener = MakeCard("test_opener", comboRole: "OPENER", cost: 0, new CardEffectDefinition("GAIN_BLOCK", "SELF", 1, 1));

        // Unchained at corrupted tier -> 逆骨三错: 8 x 2 + 2 posture break, no self damage.
        var unchained = new CombatEngine();
        Assert.True(unchained.StartCombat(5151UL, [yunlong], [sweeper], initialInsight: 60, insightThreshold: 60,
            cardCatalog: qc, enemyCatalog: enemies).Accepted);
        var unchainedCard = HandCard(unchained, "qc_yunlong");
        var unchainedView = unchained.GetEffectiveCardView(unchainedCard, 0);
        Assert.Equal("逆骨三错", unchainedView.Name);
        Assert.Equal(8, unchainedView.PreviewDamage);
        Assert.Equal(2, unchainedView.PreviewHits);
        Assert.Contains("单出 8×2 伤并削 2 定力", unchainedView.RulesDescription);
        var unchainedResult = unchained.PlayCard(unchainedCard.InstanceId, 0);
        Assert.True(unchainedResult.Accepted, unchainedResult.RejectionReason);
        var unchainedSnap = unchained.GetSnapshot();
        Assert.Equal(48 - 16, unchainedSnap.Enemies[0].Hp);
        Assert.Equal(3, unchainedSnap.Enemies[0].Posture);
        Assert.Equal(60, unchainedSnap.Player.Hp);
        Assert.Equal(16, unchainedResult.Events.OfType<DamageDealtEvent>().Where(e => e.TargetId == unchainedSnap.Enemies[0].EnemyId).Sum(e => e.HpLoss));

        // Chained at corrupted tier -> 8 x 3 + self damage 2, no posture break.
        var chained = new CombatEngine();
        Assert.True(chained.StartCombat(5152UL, [opener, yunlong], [sweeper], initialInsight: 60, insightThreshold: 60,
            cardCatalog: qc, enemyCatalog: enemies).Accepted);
        Assert.True(chained.PlayCard(HandCard(chained, "test_opener").InstanceId, null).Accepted);
        var chainedCard = HandCard(chained, "qc_yunlong");
        var chainedView = chained.GetEffectiveCardView(chainedCard, 0);
        Assert.Equal(8, chainedView.PreviewDamage);
        Assert.Equal(3, chainedView.PreviewHits);
        Assert.Contains("承接改为 8×3 伤、自损 2 血", chainedView.RulesDescription);
        var chainedResult = chained.PlayCard(chainedCard.InstanceId, 0);
        Assert.True(chainedResult.Accepted, chainedResult.RejectionReason);
        var chainedSnap = chained.GetSnapshot();
        Assert.Equal(48 - 24, chainedSnap.Enemies[0].Hp);
        Assert.Equal(5, chainedSnap.Enemies[0].Posture);
        Assert.Equal(58, chainedSnap.Player.Hp);
        Assert.Empty(chainedResult.Events.OfType<PostureChangedEvent>());
        Assert.Equal(24, chainedResult.Events.OfType<DamageDealtEvent>().Where(e => e.TargetId == chainedSnap.Enemies[0].EnemyId).Sum(e => e.HpLoss));
    }

    // ---- Task 1: enemy intent formatting ----

    [Fact]
    public void EnemyIntentFormatter_IncludesBlockAndDrawPenalty_AndStunnedLine()
    {
        var enemies = LoadAct1Enemies();
        var gatekeeper = enemies.EnemiesById["enemy_02_gatekeeper"];
        var intent = gatekeeper.LoopActions[0].Normal;
        Assert.Equal("手续未齐", intent.Name);

        string text = CardTextFormatter.FormatEnemyIntent(intent);
        Assert.Contains("手续未齐", text);
        Assert.Contains("架+8", text);
        Assert.Contains("少抽1张", text);
        Assert.Contains("蓄", text);
        Assert.Equal("✦ 门户大开 · 眩晕", CardTextFormatter.FormatEnemyIntent(intent, isStunned: true));

        var fastEnemy = enemies.EnemiesById["enemy_01_sword_boy"];
        string fastText = CardTextFormatter.FormatEnemyIntent(fastEnemy.LoopActions[0].Normal);
        Assert.Contains("快", fastText);
        Assert.Contains("伤4×2", fastText);
    }

    // ---- Task 3 & 4: missing status branches behaviour ----

    [Fact]
    public void QingFengFuXiu_OnlyPlayableAsFirstCard_AndNextTwoCardsCountAsOpener()
    {
        var qc = LoadQingCheng();
        var dummy = MakeEnemy("dummy_qf", "推搡", "HARD", 0, hp: 100);

        // Rejected when played after another card.
        var rejectedEngine = new CombatEngine();
        var qcDeck = new[]
        {
            qc.CardsById["qc_qingfeng"], qc.CardsById["qc_bajian"], qc.CardsById["qc_xuetie"],
            qc.CardsById["qc_bajian"], qc.CardsById["qc_xuetie"],
        };
        Assert.True(rejectedEngine.StartCombat(6101UL, qcDeck, [dummy], cardCatalog: qc).Accepted);
        Assert.True(rejectedEngine.PlayCard(HandCard(rejectedEngine, "qc_xuetie").InstanceId, 0).Accepted);
        var rejected = rejectedEngine.PlayCard(HandCard(rejectedEngine, "qc_qingfeng").InstanceId, null);
        Assert.False(rejected.Accepted);

        // Played first: +1 qi, next two cards satisfy the opener condition, then the buff expires.
        var engine = new CombatEngine();
        Assert.True(engine.StartCombat(6102UL, qcDeck, [dummy], cardCatalog: qc).Accepted);
        int qiBefore = engine.GetSnapshot().Player.CurrentQi;
        var first = engine.PlayCard(HandCard(engine, "qc_qingfeng").InstanceId, null);
        Assert.True(first.Accepted, first.RejectionReason);
        Assert.Equal(qiBefore + 1, engine.GetSnapshot().Player.CurrentQi);

        // 2nd card: 拔剑式 triggers its first-card conditional (draw 1 + sword intent 1).
        var second = engine.PlayCard(HandCard(engine, "qc_bajian").InstanceId, 0);
        Assert.True(second.Accepted, second.RejectionReason);
        Assert.Contains(second.Events.OfType<CardDrawnEvent>(), _ => true);
        Assert.Contains(second.Events.OfType<ResourceChangedEvent>(), e => e.ResourceName == "SWORD_INTENT" && e.Delta == 1);
        Assert.Equal(1, engine.GetSnapshot().Player.SwordIntent);

        // 3rd card: 削铁如泥 still consumes the last opener stack.
        var third = engine.PlayCard(HandCard(engine, "qc_xuetie").InstanceId, 0);
        Assert.True(third.Accepted, third.RejectionReason);

        // 4th card: buff is spent, so the second 拔剑式 no longer triggers its first-card clause.
        var fourth = engine.PlayCard(HandCard(engine, "qc_bajian").InstanceId, 0);
        Assert.True(fourth.Accepted, fourth.RejectionReason);
        Assert.Empty(fourth.Events.OfType<CardDrawnEvent>());
        Assert.DoesNotContain(fourth.Events.OfType<ResourceChangedEvent>(), e => e.ResourceName == "SWORD_INTENT");
        Assert.Equal(1, engine.GetSnapshot().Player.SwordIntent);
    }

    [Fact]
    public void HanMeiDianXue_FirstCardReducesFastIntentDamage_PerHit()
    {
        var qc = LoadQingCheng();
        var enemies = LoadAct1Enemies();
        var swordBoy = enemies.EnemiesById["enemy_01_sword_boy"]; // 青城快剑 FAST 4×2
        var hanmei = qc.CardsById["qc_hanmei"];
        var skip = MakeCard("test_skip", comboRole: "NONE", cost: 0, new CardEffectDefinition("GAIN_BLOCK", "SELF", 0, 0));

        var triggered = new CombatEngine();
        Assert.True(triggered.StartCombat(6201UL, [hanmei], [swordBoy], cardCatalog: qc, enemyCatalog: enemies).Accepted);
        Assert.True(triggered.PlayCard(HandCard(triggered, "qc_hanmei").InstanceId, 0).Accepted);
        Assert.Equal(2, triggered.GetSnapshot().Player.FastIntentDamageReduction);
        Assert.True(triggered.EndPlayerTurn().Accepted);
        Assert.Equal(60 - 4, triggered.GetSnapshot().Player.Hp); // (4-2) × 2 hits

        var control = new CombatEngine();
        Assert.True(control.StartCombat(6202UL, [skip, hanmei], [swordBoy], cardCatalog: qc, enemyCatalog: enemies).Accepted);
        Assert.True(control.PlayCard(HandCard(control, "test_skip").InstanceId, null).Accepted);
        Assert.True(control.PlayCard(HandCard(control, "qc_hanmei").InstanceId, 0).Accepted);
        Assert.Equal(0, control.GetSnapshot().Player.FastIntentDamageReduction);
        Assert.True(control.EndPlayerTurn().Accepted);
        Assert.Equal(60 - 8, control.GetSnapshot().Player.Hp); // 4 × 2 hits untouched
    }

    [Fact]
    public void SongFengAlt_TurnEndPenaltyDrawMinusOne_OnlyWhenNoComboTriggered()
    {
        var qc = LoadQingCheng();
        var dummy = MakeEnemy("dummy_sf", "推搡", "HARD", 0, hp: 100);
        var filler = MakeCard("test_filler", comboRole: "NONE", cost: 0, new CardEffectDefinition("GAIN_BLOCK", "SELF", 0, 0));
        var chainer = MakeCard("test_chainer", comboRole: "CHAINER", cost: 0, new CardEffectDefinition("GAIN_BLOCK", "SELF", 0, 0));
        var songfeng = qc.CardsById["qc_songfeng"];

        // 枯指挠门 without any combo trigger -> next turn draws 4 instead of 5.
        var noCombo = new CombatEngine();
        Assert.True(noCombo.StartCombat(6301UL, [songfeng, filler, filler, filler, filler], [dummy],
            initialInsight: 60, insightThreshold: 60, cardCatalog: qc).Accepted);
        Assert.True(noCombo.PlayCard(HandCard(noCombo, "qc_songfeng").InstanceId, null).Accepted);
        Assert.True(noCombo.EndPlayerTurn().Accepted);
        Assert.Equal(2, noCombo.GetSnapshot().TurnNumber);
        Assert.Equal(4, noCombo.GetSnapshot().Hand.Count);

        // Triggering a chainer combo this turn cancels the penalty -> next turn draws 5.
        var combo = new CombatEngine();
        Assert.True(combo.StartCombat(6302UL, [songfeng, chainer, filler, filler, filler], [dummy],
            initialInsight: 60, insightThreshold: 60, cardCatalog: qc).Accepted);
        Assert.True(combo.PlayCard(HandCard(combo, "qc_songfeng").InstanceId, null).Accepted);
        Assert.True(combo.PlayCard(HandCard(combo, "test_chainer").InstanceId, null).Accepted);
        Assert.True(combo.EndPlayerTurn().Accepted);
        Assert.Equal(2, combo.GetSnapshot().TurnNumber);
        Assert.Equal(5, combo.GetSnapshot().Hand.Count);
    }

    [Fact]
    public void PingShaLuoYan_ChainedKillRefundsHalfSwordIntent_UnchainedDoesNot()
    {
        var qc = LoadQingCheng();
        var pingsha = qc.CardsById["qc_pingsha"];
        var gainIntent = MakeCard("test_gain_intent", comboRole: "NONE", cost: 0,
            new CardEffectDefinition("GAIN_RESOURCE", "SELF", 3, 3, resource: "SWORD_INTENT"));
        var opener = MakeCard("test_opener", comboRole: "OPENER", cost: 0, new CardEffectDefinition("GAIN_BLOCK", "SELF", 0, 0));
        var chainer = MakeCard("test_chainer", comboRole: "CHAINER", cost: 0, new CardEffectDefinition("GAIN_BLOCK", "SELF", 0, 0));
        var enemies = new[] { MakeEnemy("e_a", "推搡", "HARD", 0, hp: 14), MakeEnemy("e_b", "推搡", "HARD", 0, hp: 14) };

        // Chained finisher: consume 3 sword intent -> 15 damage kills one enemy -> refund ceil(3/2)=2.
        var chained = new CombatEngine();
        Assert.True(chained.StartCombat(6401UL, [gainIntent, opener, chainer, pingsha], enemies, cardCatalog: qc).Accepted);
        Assert.True(chained.PlayCard(HandCard(chained, "test_gain_intent").InstanceId, null).Accepted);
        Assert.Equal(3, chained.GetSnapshot().Player.SwordIntent);
        Assert.True(chained.PlayCard(HandCard(chained, "test_opener").InstanceId, null).Accepted);
        Assert.True(chained.PlayCard(HandCard(chained, "test_chainer").InstanceId, null).Accepted);
        var chainedResult = chained.PlayCard(HandCard(chained, "qc_pingsha").InstanceId, null);
        Assert.True(chainedResult.Accepted, chainedResult.RejectionReason);
        var chainedSnap = chained.GetSnapshot();
        Assert.Equal(CombatOutcome.Ongoing, chainedSnap.Outcome);
        Assert.Single(chainedSnap.Enemies, e => e.Hp <= 0);
        Assert.Equal(2, chainedSnap.Player.SwordIntent);

        // Unchained: no finisher trigger, no refund.
        var unchained = new CombatEngine();
        Assert.True(unchained.StartCombat(6402UL, [gainIntent, opener, chainer, pingsha], enemies, cardCatalog: qc).Accepted);
        Assert.True(unchained.PlayCard(HandCard(unchained, "test_gain_intent").InstanceId, null).Accepted);
        var unchainedResult = unchained.PlayCard(HandCard(unchained, "qc_pingsha").InstanceId, null);
        Assert.True(unchainedResult.Accepted, unchainedResult.RejectionReason);
        var unchainedSnap = unchained.GetSnapshot();
        Assert.Single(unchainedSnap.Enemies, e => e.Hp <= 0);
        Assert.Equal(0, unchainedSnap.Player.SwordIntent);
    }

    [Fact]
    public void AnShouYin_PostureBreakAddsDebtThisTurn_OnlyWhenStatusIsActive()
    {
        var sj = LoadCommoner();
        var dummy = MakeEnemy("dummy_asy", "推搡", "HARD", 0, hp: 100);

        var triggered = new CombatEngine();
        Assert.True(triggered.StartCombat(6501UL, [sj.CardsById["sj_anshouyin"], sj.CardsById["sj_qiaomen"]], [dummy], cardCatalog: sj).Accepted);
        Assert.True(triggered.PlayCard(HandCard(triggered, "sj_anshouyin").InstanceId, null).Accepted);
        Assert.Equal(3, triggered.GetSnapshot().Enemies[0].Debt);
        Assert.True(triggered.PlayCard(HandCard(triggered, "sj_qiaomen").InstanceId, 0).Accepted);
        var triggeredSnap = triggered.GetSnapshot();
        Assert.Equal(4, triggeredSnap.Enemies[0].Posture);
        Assert.Equal(3 + 2, triggeredSnap.Enemies[0].Debt);

        var control = new CombatEngine();
        Assert.True(control.StartCombat(6502UL, [sj.CardsById["sj_qiaomen"]], [dummy], cardCatalog: sj).Accepted);
        Assert.True(control.PlayCard(HandCard(control, "sj_qiaomen").InstanceId, 0).Accepted);
        var controlSnap = control.GetSnapshot();
        Assert.Equal(4, controlSnap.Enemies[0].Posture);
        Assert.Equal(0, controlSnap.Enemies[0].Debt);
    }

    [Fact]
    public void LiGunLiAlt_ConvertsHealIntentToDebt_OnlyForHealingIntent()
    {
        var sj = LoadCommoner();
        var ligunli = sj.CardsById["sj_ligunli"]; // alt 九出十三归 at corrupted tier
        var healer = MakeEnemy("heal_dummy", "回春调息", "BUFF", 0, hp: 100);
        var attacker = MakeEnemy("atk_dummy", "重斩", "HARD", 5, hp: 100);

        var triggered = new CombatEngine();
        Assert.True(triggered.StartCombat(6601UL, [ligunli], [healer], initialInsight: 60, insightThreshold: 60, cardCatalog: sj).Accepted);
        var triggeredPlay = triggered.PlayCard(HandCard(triggered, "sj_ligunli").InstanceId, 0);
        Assert.True(triggeredPlay.Accepted, triggeredPlay.RejectionReason);
        var triggeredEnemy = triggered.GetSnapshot().Enemies[0];
        Assert.True(triggeredEnemy.HealIntentConvertedToDebt);
        Assert.Equal(3 + 3 + 1, triggeredEnemy.Debt); // 3 -> doubled 6 -> +1 converted debt

        var control = new CombatEngine();
        Assert.True(control.StartCombat(6602UL, [ligunli], [attacker], initialInsight: 60, insightThreshold: 60, cardCatalog: sj).Accepted);
        var controlPlay = control.PlayCard(HandCard(control, "sj_ligunli").InstanceId, 0);
        Assert.True(controlPlay.Accepted, controlPlay.RejectionReason);
        var controlEnemy = control.GetSnapshot().Enemies[0];
        Assert.False(controlEnemy.HealIntentConvertedToDebt);
        Assert.Equal(6, controlEnemy.Debt);
        Assert.Equal(5, controlEnemy.CurrentIntent.Damage);
    }

    [Fact]
    public void DangZhongHanYuanAlt_InterruptsChantOrChargeIntent_ButNotPlainAttackIntent()
    {
        var sj = LoadCommoner();
        var hanyuan = sj.CardsById["sj_hanyuan"]; // alt 破妄大喝 at corrupted tier
        var chanter = MakeEnemy("chant_dummy", "诵经助威", "BUFF", 0, hp: 100, posture: 10);
        var attacker = MakeEnemy("atk_dummy", "重斩", "HARD", 9, hp: 100, posture: 10);

        var triggered = new CombatEngine();
        Assert.True(triggered.StartCombat(6701UL, [hanyuan], [chanter], initialInsight: 60, insightThreshold: 60, cardCatalog: sj).Accepted);
        var chantPlay = triggered.PlayCard(HandCard(triggered, "sj_hanyuan").InstanceId, null);
        Assert.True(chantPlay.Accepted, chantPlay.RejectionReason);
        var chantEnemy = triggered.GetSnapshot().Enemies[0];
        Assert.True(chantEnemy.IntentInterruptedThisTurn);
        Assert.Equal("读条被打断", chantEnemy.CurrentIntent.Name);
        Assert.Equal(0, chantEnemy.CurrentIntent.Block);
        Assert.Equal(8, chantEnemy.Posture); // 10 - 2 posture break

        var control = new CombatEngine();
        Assert.True(control.StartCombat(6702UL, [hanyuan], [attacker], initialInsight: 60, insightThreshold: 60, cardCatalog: sj).Accepted);
        var attackPlay = control.PlayCard(HandCard(control, "sj_hanyuan").InstanceId, null);
        Assert.True(attackPlay.Accepted, attackPlay.RejectionReason);
        var attackEnemy = control.GetSnapshot().Enemies[0];
        Assert.False(attackEnemy.IntentInterruptedThisTurn);
        Assert.Equal("重斩", attackEnemy.CurrentIntent.Name);
        Assert.Equal(9, attackEnemy.CurrentIntent.Damage);
    }

    [Fact]
    public void RenJianHeYiAlt_NextTurnHandLimitMinusTwo_AndDingQianKunAltMortalBody()
    {
        var qc = LoadQingCheng();
        var sj = LoadCommoner();
        var filler = MakeCard("test_filler", comboRole: "NONE", cost: 0, new CardEffectDefinition("GAIN_BLOCK", "SELF", 0, 0));
        var dummy = MakeEnemy("dummy_rj", "推搡", "HARD", 0, hp: 200, posture: 10);

        var corrupted = new CombatEngine();
        Assert.True(corrupted.StartCombat(6801UL, [qc.CardsById["qc_renjian"], filler, filler, filler, filler], [dummy],
            initialInsight: 60, insightThreshold: 60, cardCatalog: qc).Accepted);
        var renjianPlay = corrupted.PlayCard(HandCard(corrupted, "qc_renjian").InstanceId, 0);
        Assert.True(renjianPlay.Accepted, renjianPlay.RejectionReason);
        Assert.Equal(2, corrupted.GetSnapshot().Player.NextTurnHandLimitPenalty);
        Assert.True(corrupted.EndPlayerTurn().Accepted);
        Assert.Equal(2, corrupted.GetSnapshot().TurnNumber);
        Assert.Equal(3, corrupted.GetSnapshot().Hand.Count);

        var normal = new CombatEngine();
        Assert.True(normal.StartCombat(6802UL, [qc.CardsById["qc_renjian"], filler, filler, filler, filler], [dummy],
            cardCatalog: qc).Accepted);
        Assert.True(normal.PlayCard(HandCard(normal, "qc_renjian").InstanceId, 0).Accepted);
        Assert.Equal(0, normal.GetSnapshot().Player.NextTurnHandLimitPenalty);
        Assert.True(normal.EndPlayerTurn().Accepted);
        Assert.Equal(5, normal.GetSnapshot().Hand.Count);

        // 柴刀定乾坤 alt 凡胎斩神刀 applies MORTAL_BODY 2 turns.
        var mortal = new CombatEngine();
        Assert.True(mortal.StartCombat(6803UL, [sj.CardsById["sj_dingqiankun"]], [dummy],
            initialInsight: 60, insightThreshold: 60, cardCatalog: sj).Accepted);
        var mortalPlay = mortal.PlayCard(HandCard(mortal, "sj_dingqiankun").InstanceId, 0);
        Assert.True(mortalPlay.Accepted, mortalPlay.RejectionReason);
        Assert.Equal(2, mortal.GetSnapshot().Enemies[0].MortalBodyTurns);
    }

    [Fact]
    public void FeiHongAlt_WhispersCannotBeDiscardedThisTurn()
    {
        var qc = LoadQingCheng();
        var sprint2 = JsonDataLoader.LoadCardsFromFile(Fixture.DataPath("cards_sprint2.json"));
        var whisper = sprint2.CardsById["pol_whisper"];
        var filler = MakeCard("test_filler", comboRole: "NONE", cost: 0, new CardEffectDefinition("GAIN_BLOCK", "SELF", 0, 0));
        var dummy = MakeEnemy("dummy_fh", "推搡", "HARD", 0, hp: 100);
        var deck = new[] { qc.CardsById["qc_feihong"], whisper, filler, filler, filler };

        var triggered = new CombatEngine();
        Assert.True(triggered.StartCombat(6901UL, deck, [dummy], initialInsight: 60, insightThreshold: 60, cardCatalog: qc).Accepted);
        Assert.True(triggered.PlayCard(HandCard(triggered, "qc_feihong").InstanceId, 0).Accepted);
        Assert.True(triggered.GetSnapshot().Player.WhispersCannotBeDiscardedThisTurn);
        var ended = triggered.EndPlayerTurn();
        Assert.True(ended.Accepted);
        Assert.DoesNotContain(ended.Events.OfType<CardZoneChangedEvent>(),
            e => e.CardId == "pol_whisper" && e.Reason == "EndTurn");

        var control = new CombatEngine();
        Assert.True(control.StartCombat(6902UL, deck, [dummy], initialInsight: 60, insightThreshold: 60, cardCatalog: qc).Accepted);
        var controlEnded = control.EndPlayerTurn();
        Assert.True(controlEnded.Accepted);
        Assert.Contains(controlEnded.Events.OfType<CardZoneChangedEvent>(),
            e => e.CardId == "pol_whisper" && e.Reason == "EndTurn");
    }
}
