using WenJianLu.Core.Data;
using WenJianLu.Core.Deck;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Events;

namespace WenJianLu.Core.Engine;

public enum CombatPhase { NotStarted, PlayerTurn, EnemyTurn, Ended }

public sealed class RegisteredPowerState
{
    public RegisteredPowerState(
        string powerId,
        string powerName,
        int value,
        IReadOnlyList<CardEffectDefinition>? thenEffects,
        bool upgraded)
    {
        PowerId = powerId;
        PowerName = powerName;
        Value = value;
        ThenEffects = thenEffects;
        Upgraded = upgraded;
    }

    public string PowerId { get; }
    public string PowerName { get; }
    public int Value { get; }
    public IReadOnlyList<CardEffectDefinition>? ThenEffects { get; }
    public bool Upgraded { get; }
    public bool TriggeredThisTurn { get; internal set; }
}

public sealed class PlayerState
{
    public int MaxHp { get; internal set; } = 60;
    public int Hp { get; internal set; } = 60;
    public int Block { get; internal set; }
    public int BaseQiPerTurn { get; internal set; } = 3;
    public int CurrentQi { get; internal set; }
    public int CardsPerTurn { get; internal set; } = 5;
    public int Insight { get; internal set; }
    public int SwordIntent { get; internal set; }
    public int InternalInjury { get; internal set; }
    public int WeakTurns { get; internal set; }
    public int VulnerableTurns { get; internal set; }
    public int Silver { get; internal set; }

    // Sprint 3 per-turn / per-combat runtime tracking
    internal int DamageTakenCountThisCombat { get; set; }
    internal int BurnedPollutionCountThisCombat { get; set; }
    internal bool TookDamageThisTurn { get; set; }
    internal bool FirstAttackUsedThisTurn { get; set; }
    internal bool FirstOpenerPlayedThisTurn { get; set; }
    internal bool FirstFinisherPlayedThisTurn { get; set; }
    internal bool FinisherPlayedThisTurn { get; set; }
    internal bool FinisherPlayedLastTurn { get; set; }
    internal bool EnemyPollutionNegatedThisTurn { get; set; }
    internal bool PollutionDamageImmunityUsedThisCombat { get; set; }
    internal int NextCardCostDelta { get; set; }
    internal string? NextCardCostFilterTag { get; set; }
    internal int NextChainerDamageBonus { get; set; }
    internal int NextChainerPostureBreakBonus { get; set; }
    internal int NextFinisherDamagePercentBonus { get; set; }
    internal int CommonerDamageBonusThisTurn { get; set; }
    internal bool ImmuneAllDamageThisTurn { get; set; }
    internal bool ImmunePollutionThisTurn { get; set; }
    internal bool NegatePollutionThisTurn { get; set; }
    internal bool ImmuneCostFreezeThisTurn { get; set; }
    internal bool StarGazeActiveThisTurn { get; set; }
    internal bool NoBlockNextTurn { get; set; }
    internal bool NoBlockThisTurn { get; set; }
    internal int NextTurnExtraDraw { get; set; }
    internal int NextTurnDrawDelta { get; set; }
    internal int NextTurnGainQi { get; set; }
    internal int NextTurnStartSwordIntent { get; set; }
    internal bool PreventInsightReductionCombat { get; set; }
    internal bool WhisperPlayableCost0ThisTurn { get; set; }
    internal int FastIntentDamageReductionThisTurn { get; set; }
    internal bool WhispersCannotBeDiscardedThisTurn { get; set; }
    internal bool RefundSwordIntentHalfOnKillThisTurn { get; set; }
    internal int LastConsumedSwordIntentStacks { get; set; }
    internal int NextTurnHandLimitPenalty { get; set; }
    internal int FinisherKeepSwordIntentPercentThisTurn { get; set; }
    internal bool IgnoreDamageCapThisTurn { get; set; }
    internal int PostureBreakDebtBonusThisTurn { get; set; }
    internal bool TurnEndPenaltyDrawMinus1IfNoCombo { get; set; }
    internal int CommonCardsPlayedThisTurn { get; set; }
    internal int CommonOrCommonerCardsPlayedThisTurn { get; set; }
    internal Dictionary<string, int> HealTriggersByCardId { get; } = new(StringComparer.Ordinal);
    internal List<RegisteredPowerState> ActivePowers { get; } = new();
}

public sealed class EnemyState
{
    internal EnemyState(string enemyId, EnemyDefinition definition)
    {
        EnemyId = enemyId;
        Definition = definition;
        Hp = MaxHp = definition.BaseMaxHp;
        BaseMaxPosture = definition.BaseMaxPosture;
        MaxPosture = definition.BaseMaxPosture;
        Posture = definition.BaseMaxPosture;
        BoneArmor = definition.BaseBoneArmor;
        Block = definition.StartBlock;
        Thorns = definition.BaseThorns;
        EffectiveName = definition.NormalName;
        CurrentIntent = definition.LoopActions[0].Normal;
    }

    public string EnemyId { get; }
    public EnemyDefinition Definition { get; }
    public int MaxHp { get; }
    public int Hp { get; internal set; }
    public int Block { get; internal set; }
    public int MaxPosture { get; internal set; }
    public int BaseMaxPosture { get; }
    public int Posture { get; internal set; }
    public int IntentLoopIndex { get; internal set; }
    public EnemyIntentDefinition CurrentIntent { get; internal set; }
    public bool IsStunned { get; internal set; }
    public int VulnerableTurns { get; internal set; }
    public int WeakTurns { get; internal set; }
    public int AttackDownThisTurn { get; internal set; }
    public bool IntentLocked { get; internal set; }
    public int BoneArmor { get; internal set; }
    public int InternalInjury { get; internal set; }
    public int Debt { get; internal set; }
    public int CurrentPhaseIndex { get; internal set; }
    public bool PendingPhaseShift { get; internal set; }
    public int Strength { get; internal set; }
    public int Thorns { get; internal set; }
    public int TempThorns { get; internal set; }
    public bool ImmuneComboBonusThisTurn { get; internal set; }
    public bool CleanseDisabled { get; internal set; }
    public bool DanFireActive { get; internal set; }
    public string? ActiveAuraId { get; internal set; }
    public int AuraSuspendedTurns { get; internal set; }
    public int BlindedTurns { get; internal set; }
    public string EffectiveName { get; internal set; }
    public bool IsCorruptedTier { get; internal set; }
    public bool IsAlive => Hp > 0;

    internal int DivineCount { get; set; }
    internal bool HealIntentConvertedToDebt { get; set; }
    internal bool IntentInterruptedThisTurn { get; set; }
    internal int MortalBodyTurns { get; set; }

    internal bool DeathRecorded { get; set; }
    internal bool StaggerBreakQueued { get; set; }
    internal bool HadAttackActionThisTurn { get; set; }
}

public sealed class CombatState
{
    private readonly List<EnemyState> _enemies;

    internal CombatState(PlayerState player, IReadOnlyList<EnemyState> enemies, DeckZoneManager deck,
        ComboTracker? combo = null, InsightService? insight = null, WageLedgerModule? ledger = null,
        PostureParryResolver? parry = null, KungFuManager? kungFu = null, UltimateSlotModule? ultimate = null)
    {
        Player = player;
        _enemies = enemies.ToList();
        Enemies = _enemies.AsReadOnly();
        Deck = deck;
        Combo = combo ?? new ComboTracker();
        Insight = insight ?? new InsightService();
        Ledger = ledger ?? new WageLedgerModule();
        Parry = parry ?? new PostureParryResolver();
        KungFu = kungFu;
        Ultimate = ultimate;
    }

    public int TurnNumber { get; internal set; } = 1;
    public CombatPhase Phase { get; internal set; } = CombatPhase.PlayerTurn;
    public CombatOutcome Outcome { get; internal set; } = CombatOutcome.Ongoing;
    public PlayerState Player { get; }
    public IReadOnlyList<EnemyState> Enemies { get; }

    internal DeckZoneManager Deck { get; }
    internal ComboTracker Combo { get; }
    internal InsightService Insight { get; }
    internal WageLedgerModule Ledger { get; }
    internal PostureParryResolver Parry { get; }
    internal KungFuManager? KungFu { get; }
    internal UltimateSlotModule? Ultimate { get; }

    internal void AddEnemy(EnemyState enemy) => _enemies.Add(enemy);

    internal CombatSnapshot Snapshot()
    {
        var parries = Parry.ActiveStances;
        UltimateSlotSnapshot? ultimateSnap = null;
        if (Ultimate is not null)
        {
            var raw = Ultimate.GetSnapshot();
            if (Ultimate.SlottedUltimate is { } ultCard)
            {
                var eff = Insight.GetEffectiveCardState(ultCard);
                ultimateSnap = raw with { EffectiveName = eff.Name, Cost = eff.Cost };
            }
            else
            {
                ultimateSnap = raw;
            }
        }

        return new(
            TurnNumber,
            Phase,
            Outcome,
            new PlayerSnapshot(
                Player.MaxHp,
                Player.Hp,
                Player.Block,
                Player.BaseQiPerTurn,
                Player.CurrentQi,
                Player.CardsPerTurn,
                Player.Insight,
                Player.SwordIntent,
                Player.InternalInjury,
                Insight.Threshold,
                Insight.IsCorruptedTier,
                Ledger.Grudge,
                Ledger.MaxGrudge,
                Ledger.AuditEmpowerActive,
                parries,
                Player.IgnoreDamageCapThisTurn,
                Player.FastIntentDamageReductionThisTurn,
                Player.WhispersCannotBeDiscardedThisTurn,
                Player.NextTurnHandLimitPenalty),
            Array.AsReadOnly(_enemies.Select(e => new EnemySnapshot(
                e.EnemyId,
                e.Definition,
                e.MaxHp,
                e.Hp,
                e.Block,
                e.MaxPosture,
                e.Posture,
                e.IntentLoopIndex,
                e.CurrentIntent,
                e.EffectiveName,
                e.IsCorruptedTier,
                e.IsStunned,
                e.VulnerableTurns,
                e.BoneArmor,
                e.InternalInjury,
                e.BaseMaxPosture,
                e.Debt,
                e.CurrentPhaseIndex,
                e.Strength,
                e.Thorns + e.TempThorns,
                e.ActiveAuraId,
                e.AuraSuspendedTurns,
                e.DivineCount,
                e.MortalBodyTurns,
                e.IntentInterruptedThisTurn,
                e.HealIntentConvertedToDebt)).ToArray()),
            Copy(Deck.DrawPile),
            Copy(Deck.Hand),
            Copy(Deck.Limbo),
            Copy(Deck.DiscardPile),
            Copy(Deck.ExhaustPile),
            Combo.GetSnapshot(),
            KungFu?.GetSlotSnapshot(isSubSlot: false, Insight),
            KungFu?.GetSlotSnapshot(isSubSlot: true, Insight),
            KungFu is null ? Array.Empty<string>() : KungFu.PermanentTraitIds,
            ultimateSnap,
            Array.AsReadOnly(Player.ActivePowers.Select(p => p.PowerId).ToArray()));
    }

    private static IReadOnlyList<CardInstanceSnapshot> Copy(IReadOnlyList<CardInstance> cards)
        => Array.AsReadOnly(cards.Select(c => c.ToSnapshot()).ToArray());
}

public sealed record PlayerSnapshot(
    int MaxHp,
    int Hp,
    int Block,
    int BaseQiPerTurn,
    int CurrentQi,
    int CardsPerTurn,
    int Insight,
    int SwordIntent,
    int InternalInjury,
    int InsightThreshold,
    bool IsCorruptedTier,
    int LedgerGrudge,
    int LedgerMaxGrudge,
    bool LedgerAuditEmpowerActive,
    IReadOnlyList<ActiveParryStance> ActiveParries,
    bool IgnoreDamageCapThisTurn = false,
    int FastIntentDamageReduction = 0,
    bool WhispersCannotBeDiscardedThisTurn = false,
    int NextTurnHandLimitPenalty = 0);

public sealed record EnemySnapshot(
    string EnemyId,
    EnemyDefinition Definition,
    int MaxHp,
    int Hp,
    int Block,
    int MaxPosture,
    int Posture,
    int IntentLoopIndex,
    EnemyIntentDefinition CurrentIntent,
    string EffectiveName,
    bool IsCorruptedTier,
    bool IsStunned,
    int VulnerableTurns,
    int BoneArmor,
    int InternalInjury,
    int BaseMaxPosture,
    int Debt = 0,
    int PhaseIndex = 0,
    int Strength = 0,
    int Thorns = 0,
    string? ActiveAuraId = null,
    int AuraSuspendedTurns = 0,
    int DivineCount = 0,
    int MortalBodyTurns = 0,
    bool IntentInterruptedThisTurn = false,
    bool HealIntentConvertedToDebt = false);

public sealed record CombatSnapshot(
    int TurnNumber,
    CombatPhase Phase,
    CombatOutcome Outcome,
    PlayerSnapshot Player,
    IReadOnlyList<EnemySnapshot> Enemies,
    IReadOnlyList<CardInstanceSnapshot> DrawPile,
    IReadOnlyList<CardInstanceSnapshot> Hand,
    IReadOnlyList<CardInstanceSnapshot> Limbo,
    IReadOnlyList<CardInstanceSnapshot> DiscardPile,
    IReadOnlyList<CardInstanceSnapshot> ExhaustPile,
    ComboSnapshot Combo,
    KungFuSlotSnapshot? MainKungFu = null,
    KungFuSlotSnapshot? SubKungFu = null,
    IReadOnlyList<string>? PermanentTraitIds = null,
    UltimateSlotSnapshot? UltimateSlot = null,
    IReadOnlyList<string>? ActivePowerIds = null);

/// <summary>Read-only, pre-resolved card face for CLI and presentation layers (no dual-state rules on the UI side).</summary>
public sealed record EffectiveCardView(
    int InstanceId,
    string CardId,
    string Name,
    string FlavorText,
    int Cost,
    string CardType,
    ComboRole ComboRole,
    ParryStyle ParryStyle,
    bool IsPollution,
    bool Unplayable,
    bool IsCorrupted,
    bool IsPurifyAwakened,
    bool ComboHighlightChainer,
    bool ComboHighlightFinisher,
    bool ComboHighlightOpener,
    bool RequiresEnemyTarget,
    int RuntimeCounter,
    bool IsUpgraded = false,
    int PreviewDamage = 0,
    int BaseDamage = 0,
    int PreviewHits = 1,
    int PreviewBlock = 0,
    int BaseBlock = 0,
    int PreviewPostureBreak = 0,
    string PreviewSummary = "",
    string RulesDescription = "",
    IReadOnlyList<string>? KeywordIds = null);
