using WenJianLu.Core.Data;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;
using WenJianLu.Core.Rng;

namespace WenJianLu.Core.Domain;

/// <summary>
/// Multi-phase Boss AI state machine &amp; Act 1 special hook controller.
/// Enforces non-interrupting phase transitions (sets PendingPhaseShift during player turn,
/// executes transition action at the start of the enemy's turn) and Boss-specific auras / hooks.
/// </summary>
public static class BossAiController
{
    public const string AuraBalanceBooks = "aura_balance_books";
    public const string AuraStarGaze = "aura_star_gaze";

    public const string PassiveQingFeng = "BOSS_QINGFENG";
    public const string PassiveXuanJiZi = "BOSS_XUANJIZI";
    public const string PassiveGatekeeper = "PASSIVE_GATEKEEPER";
    public const string PassiveSweeper = "PASSIVE_SWEEPER";
    public const string PassiveWoodenPuppet = "PASSIVE_WOODEN_PUPPET";
    public const string PassiveScribeCyst = "PASSIVE_SCRIBE_CYST";
    public const string PassiveDisciplineElder = "PASSIVE_DISCIPLINE_ELDER";
    public const string PassiveAlchemyNun = "PASSIVE_ALCHEMY_NUN";

    public static IReadOnlyList<EnemyLoopActionDefinition> GetCurrentLoopActions(EnemyState enemy)
    {
        if (enemy.Definition.Phases is { Count: > 0 } phases)
        {
            int idx = Math.Clamp(enemy.CurrentPhaseIndex, 0, phases.Count - 1);
            return phases[idx].LoopActions;
        }
        return enemy.Definition.LoopActions;
    }

    public static string GetCurrentPhaseId(EnemyState enemy)
    {
        if (enemy.Definition.Phases is { Count: > 0 } phases)
        {
            int idx = Math.Clamp(enemy.CurrentPhaseIndex, 0, phases.Count - 1);
            return phases[idx].PhaseId;
        }
        return "PHASE_1";
    }

    /// <summary>
    /// Checks if <paramref name="enemy"/> crossed its HP threshold for the next phase.
    /// Never interrupts the player's turn; only arms <see cref="EnemyState.PendingPhaseShift"/>.
    /// </summary>
    public static bool CheckPhaseThreshold(EnemyState enemy)
    {
        if (enemy.Hp <= 0 || enemy.PendingPhaseShift) return false;
        if (enemy.Definition.Phases is not { Count: > 1 } phases) return false;
        if (enemy.CurrentPhaseIndex + 1 >= phases.Count) return false;

        var currentPhase = phases[enemy.CurrentPhaseIndex];
        if (currentPhase.NextPhaseThresholdHpRatio is not double ratio) return false;

        int thresholdHp = (int)(enemy.MaxHp * ratio);
        if (enemy.Hp <= thresholdHp)
        {
            enemy.PendingPhaseShift = true;
            return true;
        }
        return false;
    }

    /// <summary>
    /// Advances to the next phase when <see cref="EnemyState.PendingPhaseShift"/> is armed
    /// and returns the effective transition intent (if any) to execute immediately on enemy turn.
    /// </summary>
    public static (bool Transitioned, string NewPhaseId, EnemyIntentDefinition? TransitionIntent)
        ConsumePendingPhaseTransition(EnemyState enemy, InsightService insight)
    {
        if (!enemy.PendingPhaseShift || enemy.Definition.Phases is not { Count: > 1 } phases)
            return (false, GetCurrentPhaseId(enemy), null);

        enemy.PendingPhaseShift = false;
        if (enemy.CurrentPhaseIndex + 1 >= phases.Count)
            return (false, GetCurrentPhaseId(enemy), null);

        enemy.CurrentPhaseIndex++;
        enemy.IntentLoopIndex = 0;
        var nextPhase = phases[enemy.CurrentPhaseIndex];
        EnemyIntentDefinition? transitionIntent = nextPhase.TransitionAction is not null
            ? insight.GetEffectiveEnemyIntent(nextPhase.TransitionAction)
            : null;
        return (true, nextPhase.PhaseId, transitionIntent);
    }

    /// <summary>
    /// Applies active Boss auras at the start of the player's turn (e.g., QingFeng's【平账】0~2 cost shuffle,
    /// XuanJiZi's【星光凝视】).
    /// </summary>
    public static void ApplyTurnStartAuras(
        CombatState state,
        InsightService insight,
        RngContext rng,
        Action<CombatEvent> emit,
        Func<long> nextSeq)
    {
        state.Player.StarGazeActiveThisTurn = false;
        foreach (var enemy in state.Enemies)
        {
            if (enemy.Hp <= 0) continue;

            if (enemy.AuraSuspendedTurns > 0)
            {
                enemy.AuraSuspendedTurns--;
                if (enemy.AuraSuspendedTurns == 0 && enemy.ActiveAuraId is not null)
                {
                    emit(new BossAuraChangedEvent(nextSeq(), state.TurnNumber, enemy.EnemyId, enemy.ActiveAuraId, true, 0));
                }
            }

            if (enemy.BlindedTurns > 0)
            {
                enemy.BlindedTurns--;
            }

            // Corrupted QingFeng 【平账】: scramble hand card costs into [0, 2] using AiRng
            if (enemy.ActiveAuraId == AuraBalanceBooks
                && enemy.AuraSuspendedTurns == 0
                && insight.IsCorruptedTier
                && !state.Player.ImmuneCostFreezeThisTurn)
            {
                foreach (var card in state.Deck.Hand)
                {
                    if (card.Definition.Unplayable) continue;
                    card.TurnCostOverride = rng.AiRng.NextInt(3); // 0, 1, or 2
                }
            }

            // Corrupted XuanJiZi 【星光凝视】: active when aura enabled (or Phase 2 even turns) and not blinded
            if (enemy.Definition.SpecialPassiveId == PassiveXuanJiZi && insight.IsCorruptedTier && enemy.BlindedTurns == 0)
            {
                bool phase2EvenTurn = enemy.CurrentPhaseIndex >= 1 && state.TurnNumber % 2 == 0;
                if ((enemy.ActiveAuraId == AuraStarGaze && enemy.AuraSuspendedTurns == 0) || phase2EvenTurn)
                {
                    state.Player.StarGazeActiveThisTurn = true;
                }
            }
        }
    }
}
