namespace WenJianLu.Core.Events;

/// <summary>Canonical <see cref="CombatEvent.EventType"/> names for the frozen Sprint 1 event set.</summary>
public static class CombatEventTypes
{
    public const string CombatStarted = "CombatStarted";
    public const string TurnStarted = "TurnStarted";
    public const string DeckReshuffled = "DeckReshuffled";
    public const string CardZoneChanged = "CardZoneChanged";
    public const string CardDrawn = "CardDrawn";
    public const string CardPlayed = "CardPlayed";
    public const string DamageDealt = "DamageDealt";
    public const string BlockGained = "BlockGained";
    public const string EnemyIntentDeclared = "EnemyIntentDeclared";
    public const string TurnEnded = "TurnEnded";
    public const string CombatEnded = "CombatEnded";
    public const string TriggerDepthCapReached = "TriggerDepthCapReached";

    // Sprint 2 core-mechanics events.
    public const string ComboStateChanged = "ComboStateChanged";
    public const string ResourceChanged = "ResourceChanged";
    public const string ParryStanceApplied = "ParryStanceApplied";
    public const string ParryTriggered = "ParryTriggered";
    public const string PostureChanged = "PostureChanged";
    public const string StaggerBreakTriggered = "StaggerBreakTriggered";
    public const string InsightChanged = "InsightChanged";
    public const string InsightTierChanged = "InsightTierChanged";
    public const string LedgerGrudgeChanged = "LedgerGrudgeChanged";
    public const string LedgerAudited = "LedgerAudited";
    public const string CardInjected = "CardInjected";
    public const string PollutionBurned = "PollutionBurned";
    public const string StatusApplied = "StatusApplied";
    public const string EnemySpawned = "EnemySpawned";

    // Sprint 3 events.
    public const string KungFuBreakthrough = "KungFuBreakthrough";
    public const string UltimateCast = "UltimateCast";
    public const string PowerRegistered = "PowerRegistered";
    public const string DebtAccrued = "DebtAccrued";

    // Sprint 4 Boss AI events.
    public const string BossPhaseTransition = "BossPhaseTransition";
    public const string BossAuraChanged = "BossAuraChanged";
    public const string BossSpecialHookTriggered = "BossSpecialHookTriggered";
}

/// <summary>
/// Immutable base of every combat event. <see cref="Sequence"/> is monotonically
/// increasing (starting at 1) within a single combat and lets the presentation
/// layer replay a <see cref="CommandResult"/> batch in order.
/// </summary>
public abstract record CombatEvent(long Sequence, int TurnNumber, string EventType);

public sealed record CombatStartedEvent(
    long Sequence,
    int TurnNumber,
    ulong MasterSeed,
    int PlayerMaxHp,
    IReadOnlyList<string> EnemyIds)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.CombatStarted);

public sealed record TurnStartedEvent(
    long Sequence,
    int TurnNumber,
    CombatSide ActorSide,
    int CurrentQi)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.TurnStarted);

public sealed record DeckReshuffledEvent(
    long Sequence,
    int TurnNumber,
    int CardCount)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.DeckReshuffled);

public sealed record CardZoneChangedEvent(
    long Sequence,
    int TurnNumber,
    int CardInstanceId,
    string CardId,
    CardZone FromZone,
    CardZone ToZone,
    string Reason)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.CardZoneChanged);

public sealed record CardDrawnEvent(
    long Sequence,
    int TurnNumber,
    int CardInstanceId,
    string CardId,
    bool BurnedToDiscard)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.CardDrawn);

public sealed record CardPlayedEvent(
    long Sequence,
    int TurnNumber,
    int CardInstanceId,
    string CardId,
    int CostPaid,
    int? TargetEnemyIndex)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.CardPlayed);

public sealed record DamageDealtEvent(
    long Sequence,
    int TurnNumber,
    string SourceId,
    string TargetId,
    int RawAmount,
    int BlockedAmount,
    int HpLoss,
    int RemainingHp,
    int RemainingBlock)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.DamageDealt);

public sealed record BlockGainedEvent(
    long Sequence,
    int TurnNumber,
    string TargetId,
    int Amount,
    int TotalBlock)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.BlockGained);

public sealed record EnemyIntentDeclaredEvent(
    long Sequence,
    int TurnNumber,
    string EnemyId,
    string IntentName,
    string Style,
    int Damage,
    int Block)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.EnemyIntentDeclared);

public sealed record TurnEndedEvent(
    long Sequence,
    int TurnNumber,
    CombatSide ActorSide)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.TurnEnded);

public sealed record CombatEndedEvent(
    long Sequence,
    int TurnNumber,
    CombatOutcome Outcome)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.CombatEnded);

/// <summary>
/// Emitted directly into the output stream (never broadcast on <see cref="CombatEventBus"/>)
/// when a derived action exceeds the trigger-depth cap or the per-resolution action budget.
/// </summary>
public sealed record TriggerDepthCapReachedEvent(
    long Sequence,
    int TurnNumber,
    int TriggerDepth,
    int DepthCap,
    int ProcessedActions,
    int ActionBudget,
    string SourceAction)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.TriggerDepthCapReached);

// ---- Sprint 2 immutable event contracts (design.md §1) ----

public sealed record ComboStateChangedEvent(
    long Sequence,
    int TurnNumber,
    ComboStage PreviousStage,
    ComboStage CurrentStage,
    int ChainCount,
    ComboRole TriggeredRole)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.ComboStateChanged);

public sealed record ResourceChangedEvent(
    long Sequence,
    int TurnNumber,
    string ResourceName,
    int Delta,
    int NewValue)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.ResourceChanged);

public sealed record ParryStanceAppliedEvent(
    long Sequence,
    int TurnNumber,
    ParryStyle ParryStyle,
    string SourceCardId)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.ParryStanceApplied);

public sealed record ParryTriggeredEvent(
    long Sequence,
    int TurnNumber,
    ParryStyle ParryStyle,
    string AttackerId,
    int CounterDamage,
    int PostureBroken)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.ParryTriggered);

public sealed record PostureChangedEvent(
    long Sequence,
    int TurnNumber,
    string EnemyId,
    int Delta,
    int CurrentPosture,
    int MaxPosture)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.PostureChanged);

public sealed record StaggerBreakTriggeredEvent(
    long Sequence,
    int TurnNumber,
    string EnemyId,
    string CancelledIntentName,
    int VulnerableTurns)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.StaggerBreakTriggered);

public sealed record InsightChangedEvent(
    long Sequence,
    int TurnNumber,
    int Delta,
    int OldInsight,
    int NewInsight,
    int Threshold)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.InsightChanged);

public sealed record InsightTierChangedEvent(
    long Sequence,
    int TurnNumber,
    int OldInsight,
    int NewInsight,
    int Threshold,
    bool IsCorruptedTier)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.InsightTierChanged);

public sealed record LedgerGrudgeChangedEvent(
    long Sequence,
    int TurnNumber,
    int Delta,
    int CurrentGrudge,
    int MaxGrudge,
    string Reason)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.LedgerGrudgeChanged);

public sealed record LedgerAuditedEvent(
    long Sequence,
    int TurnNumber,
    int GrudgeSpent,
    int BurnedPollutionCount,
    int BonusTrueDamage,
    string BarkText)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.LedgerAudited);

public sealed record CardInjectedEvent(
    long Sequence,
    int TurnNumber,
    int CardInstanceId,
    string CardId,
    CardZone TargetZone)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.CardInjected);

public sealed record PollutionBurnedEvent(
    long Sequence,
    int TurnNumber,
    int CardInstanceId,
    string CardId,
    string SourceReason)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.PollutionBurned);

public sealed record StatusAppliedEvent(
    long Sequence,
    int TurnNumber,
    string TargetId,
    string StatusId,
    int Delta,
    int TotalStacks)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.StatusApplied);

public sealed record EnemySpawnedEvent(
    long Sequence,
    int TurnNumber,
    string EnemyId,
    string DefinitionId,
    int MaxHp,
    string Reason)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.EnemySpawned);

// ---- Sprint 3 immutable event contracts (design.md §4) ----

public sealed record KungFuBreakthroughEvent(
    long Sequence,
    int TurnNumber,
    string KungFuId,
    string KungFuName,
    int NewLevel,
    bool IsSubSlot)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.KungFuBreakthrough);

public sealed record UltimateCastEvent(
    long Sequence,
    int TurnNumber,
    string CardId,
    string CardName,
    int CostPaid,
    int? TargetEnemyIndex)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.UltimateCast);

public sealed record PowerRegisteredEvent(
    long Sequence,
    int TurnNumber,
    string PowerId,
    string PowerName)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.PowerRegistered);

public sealed record DebtAccruedEvent(
    long Sequence,
    int TurnNumber,
    string EnemyId,
    int Delta,
    int TotalDebt,
    string Reason)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.DebtAccrued);

// ---- Sprint 4 immutable Boss AI event contracts ----

public sealed record BossPhaseTransitionEvent(
    long Sequence,
    int TurnNumber,
    string EnemyId,
    string NewPhaseId,
    string TransitionIntentName)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.BossPhaseTransition);

public sealed record BossAuraChangedEvent(
    long Sequence,
    int TurnNumber,
    string EnemyId,
    string AuraId,
    bool Active,
    int SuspendedTurns)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.BossAuraChanged);

public sealed record BossSpecialHookTriggeredEvent(
    long Sequence,
    int TurnNumber,
    string EnemyId,
    string HookId,
    string Summary)
    : CombatEvent(Sequence, TurnNumber, CombatEventTypes.BossSpecialHookTriggered);
