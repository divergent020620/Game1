using System.Security.Cryptography;
using System.Text;
using WenJianLu.Core.Data;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Rng;

namespace WenJianLu.Core.Engine;

/// <summary>Canonical length-prefixed UTF-8 strings and little-endian integer state encoding.</summary>
public static class CombatStateHasher
{
    public static string ComputeHash(CombatState state, RngContext rng)
    {
        ArgumentNullException.ThrowIfNull(state);
        return ComputeHash(state.Snapshot(), rng);
    }

    public static string ComputeHash(CombatSnapshot state, RngContext rng)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(rng);
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(state.TurnNumber);
            writer.Write((int)state.Phase);
            writer.Write((int)state.Outcome);

            // ---- Player: Sprint 1 vitals + Sprint 2 resources, insight tier, ledger, parry listeners ----
            var player = state.Player;
            writer.Write(player.MaxHp);
            writer.Write(player.Hp);
            writer.Write(player.Block);
            writer.Write(player.BaseQiPerTurn);
            writer.Write(player.CurrentQi);
            writer.Write(player.CardsPerTurn);
            writer.Write(player.Insight);
            writer.Write(player.SwordIntent);
            writer.Write(player.InternalInjury);
            writer.Write(player.InsightThreshold);
            writer.Write(player.IsCorruptedTier);
            writer.Write(player.LedgerGrudge);
            writer.Write(player.LedgerMaxGrudge);
            writer.Write(player.LedgerAuditEmpowerActive);
            var parries = player.ActiveParries;
            writer.Write(parries.Count);
            foreach (var parry in parries)
            {
                writer.Write((int)parry.Style);
                writer.Write(parry.SourceCardId);
                writer.Write(parry.CounterReflectPercent);
                writer.Write(parry.ConsumeOnTrigger);
                WriteEffects(writer, parry.CounterEffects);
            }

            // ---- Combo tracker ----
            var combo = state.Combo;
            writer.Write((int)combo.Stage);
            writer.Write(combo.ChainCount);
            writer.Write(combo.CardsPlayedThisTurn);
            writer.Write(combo.KeepChainOnDefend);
            writer.Write(combo.PreserveFirstFinisher);
            writer.Write(combo.FirstFinisherPreservedThisTurn);

            // ---- Enemies: Sprint 1 fields + Sprint 2 dual-state, posture, stun/vulnerable, armor, injury ----
            writer.Write(state.Enemies.Count);
            foreach (var enemy in state.Enemies)
            {
                writer.Write(enemy.EnemyId);
                writer.Write(enemy.Definition.Id);
                writer.Write(enemy.EffectiveName);
                writer.Write(enemy.IsCorruptedTier);
                writer.Write(enemy.MaxHp);
                writer.Write(enemy.Hp);
                writer.Write(enemy.Block);
                writer.Write(enemy.MaxPosture);
                writer.Write(enemy.BaseMaxPosture);
                writer.Write(enemy.Posture);
                writer.Write(enemy.IsStunned);
                writer.Write(enemy.VulnerableTurns);
                writer.Write(enemy.BoneArmor);
                writer.Write(enemy.InternalInjury);
                writer.Write(enemy.Debt);
                writer.Write(enemy.PhaseIndex);
                writer.Write(enemy.Strength);
                writer.Write(enemy.Thorns);
                writer.Write(enemy.ActiveAuraId ?? string.Empty);
                writer.Write(enemy.AuraSuspendedTurns);
                writer.Write(enemy.IntentLoopIndex);
                writer.Write(enemy.CurrentIntent.Name);
                writer.Write(enemy.CurrentIntent.Style);
                writer.Write(enemy.CurrentIntent.Damage);
                writer.Write(enemy.CurrentIntent.Block);
                writer.Write(enemy.CurrentIntent.Hits);
                writer.Write(enemy.CurrentIntent.Pierce);
            }

            // ---- Sprint 3: KungFu slots, permanent traits, ultimate slot, active powers ----
            WriteKungFuSlot(writer, state.MainKungFu);
            WriteKungFuSlot(writer, state.SubKungFu);
            var traits = state.PermanentTraitIds;
            writer.Write(traits?.Count ?? 0);
            if (traits is not null)
            {
                foreach (var t in traits) writer.Write(t);
            }
            var ult = state.UltimateSlot;
            writer.Write(ult is not null);
            if (ult is not null)
            {
                writer.Write(ult.CardId ?? string.Empty);
                writer.Write(ult.EffectiveName ?? string.Empty);
                writer.Write(ult.Cost);
                writer.Write(ult.CooldownRemaining);
                writer.Write(ult.MaxCooldown);
                writer.Write(ult.IsReady);
            }
            var powers = state.ActivePowerIds;
            writer.Write(powers?.Count ?? 0);
            if (powers is not null)
            {
                foreach (var p in powers) writer.Write(p);
            }

            // ---- Five ordered card zones (instance id, definition id, upgraded flag, runtime counter) ----
            foreach (var zone in new[] { state.DrawPile, state.Hand, state.Limbo, state.DiscardPile, state.ExhaustPile })
            {
                writer.Write(zone.Count);
                foreach (var card in zone)
                {
                    writer.Write(card.InstanceId);
                    writer.Write(card.Definition.Id);
                    writer.Write(card.Upgraded);
                    writer.Write(card.RuntimeCounter);
                    writer.Write(card.TurnCostOverride ?? -1);
                }
            }

            // ---- Three independent deterministic RNG streams ----
            foreach (var random in new[] { rng.MapRng, rng.DeckRng, rng.AiRng })
            {
                var (s0, s1, s2, s3) = random.GetState();
                writer.Write(s0); writer.Write(s1); writer.Write(s2); writer.Write(s3);
            }
        }
        return Convert.ToHexStringLower(SHA256.HashData(stream.ToArray()));
    }

    private static void WriteEffects(BinaryWriter writer, IReadOnlyList<CardEffectDefinition>? effects)
    {
        if (effects is null)
        {
            writer.Write(-1);
            return;
        }

        writer.Write(effects.Count);
        foreach (var effect in effects)
        {
            if (effect is null)
            {
                writer.Write(false);
                continue;
            }

            writer.Write(true);
            writer.Write(effect.Op);
            writer.Write(effect.Target);
            writer.Write(effect.Base);
            writer.Write(effect.Upgraded);
            writer.Write(effect.Hits);
            writer.Write(effect.IgnoreBlock);
            writer.Write(effect.IgnoreBoneArmor);
            writer.Write(effect.Condition ?? string.Empty);
            writer.Write(effect.Resource ?? string.Empty);
            writer.Write(effect.PerStackBonus);
            writer.Write(effect.PerStackUpgradedBonus);
            writer.Write(effect.Status ?? string.Empty);
            writer.Write(effect.CardId ?? string.Empty);
            writer.Write(effect.Zone ?? string.Empty);
            writer.Write(effect.Count);
            var filter = effect.CardFilter;
            writer.Write(filter?.Count ?? -1);
            if (filter is not null)
            {
                foreach (var id in filter) writer.Write(id);
            }
            writer.Write(effect.ParryStyle ?? string.Empty);
            writer.Write(effect.CounterReflectPercent);
            WriteEffects(writer, effect.Then);
            WriteEffects(writer, effect.IfTrue);
            WriteEffects(writer, effect.IfFalse);
            WriteEffects(writer, effect.ParryCounterEffects);
        }
    }

    private static void WriteKungFuSlot(BinaryWriter writer, KungFuSlotSnapshot? slot)
    {
        writer.Write(slot is not null);
        if (slot is null) return;
        writer.Write(slot.KungFuId);
        writer.Write(slot.EffectiveName);
        writer.Write(slot.Level);
        writer.Write(slot.BreakthroughProgress);
        writer.Write(slot.BreakthroughTarget);
        writer.Write(slot.IsSubSlot);
        writer.Write(slot.IsAltStateActive);
        writer.Write(slot.EffectiveScalePercent);
    }
}
