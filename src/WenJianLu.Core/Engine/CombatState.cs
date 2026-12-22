using WenJianLu.Core.Data;
using WenJianLu.Core.Deck;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Events;

namespace WenJianLu.Core.Engine;

public enum CombatPhase { NotStarted, PlayerTurn, EnemyTurn, Ended }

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
    public int BoneArmor { get; internal set; }
    public int InternalInjury { get; internal set; }
    public string EffectiveName { get; internal set; }
    public bool IsCorruptedTier { get; internal set; }
    public bool IsAlive => Hp > 0;

    internal bool DeathRecorded { get; set; }
    internal bool StaggerBreakQueued { get; set; }
}

public sealed class CombatState
{
    private readonly List<EnemyState> _enemies;

    internal CombatState(PlayerState player, IReadOnlyList<EnemyState> enemies, DeckZoneManager deck,
        ComboTracker? combo = null, InsightService? insight = null, WageLedgerModule? ledger = null,
        PostureParryResolver? parry = null)
    {
        Player = player;
        _enemies = enemies.ToList();
        Enemies = _enemies.AsReadOnly();
        Deck = deck;
        Combo = combo ?? new ComboTracker();
        Insight = insight ?? new InsightService();
        Ledger = ledger ?? new WageLedgerModule();
        Parry = parry ?? new PostureParryResolver();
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

    internal void AddEnemy(EnemyState enemy) => _enemies.Add(enemy);

    internal CombatSnapshot Snapshot()
    {
        var parries = Parry.ActiveStances;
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
                parries),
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
                e.BaseMaxPosture)).ToArray()),
            Copy(Deck.DrawPile),
            Copy(Deck.Hand),
            Copy(Deck.Limbo),
            Copy(Deck.DiscardPile),
            Copy(Deck.ExhaustPile),
            Combo.GetSnapshot());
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
    IReadOnlyList<ActiveParryStance> ActiveParries);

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
    int BaseMaxPosture);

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
    ComboSnapshot Combo);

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
    int RuntimeCounter);
