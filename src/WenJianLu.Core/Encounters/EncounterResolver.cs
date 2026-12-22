using WenJianLu.Core.Data;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Rng;
using WenJianLu.Core.Run;

namespace WenJianLu.Core.Encounters;

public static class EncounterResolver
{
    public static string GetEffectivePrompt(EncounterDefinition encounter, int insight, int threshold = InsightService.DefaultThreshold)
    {
        ArgumentNullException.ThrowIfNull(encounter);
        return insight >= threshold ? encounter.CorruptedText : encounter.NormalText;
    }

    public static bool IsOptionUnlocked(EncounterOptionDefinition option, RunState state)
    {
        ArgumentNullException.ThrowIfNull(option);
        ArgumentNullException.ThrowIfNull(state);

        return (option.Condition ?? "ALWAYS").Trim().ToUpperInvariant() switch
        {
            "ALWAYS" => true,
            "INSIGHT_AT_LEAST_60" => state.Insight >= state.InsightThreshold,
            "HAS_COMMONER_CARD" => state.Deck.Any(c => string.Equals(c.Archetype, "COMMONER", StringComparison.OrdinalIgnoreCase)),
            "HAS_COMMONER_OR_INSIGHT_60" => state.Insight >= state.InsightThreshold
                || state.Deck.Any(c => string.Equals(c.Archetype, "COMMONER", StringComparison.OrdinalIgnoreCase)),
            "HAS_LAOWANG_FLAG_OR_COMMONER" => state.StoryFlags.Contains("LAOWANG_CLUE_1")
                || string.Equals(state.Archetype, "COMMONER", StringComparison.OrdinalIgnoreCase),
            "HAS_SUB_SLOT_EMPTY" => state.KungFu.SubSlot is null,
            _ => false,
        };
    }

    public static EncounterResolutionResult ApplyOption(
        EncounterOptionDefinition option,
        RunState state,
        CardCatalog mergedCards,
        KungFuCatalog kungFus,
        DeterministicRng rng)
    {
        ArgumentNullException.ThrowIfNull(option);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(mergedCards);
        ArgumentNullException.ThrowIfNull(kungFus);
        ArgumentNullException.ThrowIfNull(rng);

        if (!IsOptionUnlocked(option, state))
            throw new InvalidOperationException($"Encounter option '{option.Id}' is locked.");

        var o = option.Outcome;

        if (o.MaxHpDelta != 0)
        {
            state.MaxHp = Math.Max(10, state.MaxHp + o.MaxHpDelta);
            state.CurrentHp = Math.Min(state.CurrentHp, state.MaxHp);
        }

        if (o.HpDelta != 0)
        {
            state.CurrentHp = Math.Clamp(state.CurrentHp + o.HpDelta, 1, state.MaxHp);
        }

        if (o.SilverDelta != 0)
        {
            state.Silver = Math.Max(0, state.Silver + o.SilverDelta);
        }

        if (o.InsightDelta != 0)
        {
            state.Insight = Math.Max(0, state.Insight + o.InsightDelta);
        }

        if (o.CombatInsightDelta != 0)
        {
            state.CombatInsightPoints = Math.Max(0, state.CombatInsightPoints + o.CombatInsightDelta);
        }

        if (!string.IsNullOrWhiteSpace(o.AddStoryFlag))
        {
            state.StoryFlags.Add(o.AddStoryFlag!);
        }

        if (!string.IsNullOrWhiteSpace(o.InjectCardId))
        {
            var card = BuiltinDefinitions.GetCard(o.InjectCardId!, mergedCards);
            state.Deck.Add(card);
        }

        if (!string.IsNullOrWhiteSpace(o.GrantRandomRareCardArchetype))
        {
            AddRandomRareCard(state, mergedCards, o.GrantRandomRareCardArchetype!, rng);
            if (o.GrantSecondRandomRareCard)
            {
                AddRandomRareCard(state, mergedCards, o.GrantRandomRareCardArchetype!, rng);
            }
        }

        if (o.GrantRandomUltimate)
        {
            var ults = mergedCards.CardsById.Values
                .Where(c => c.CanSlotAsUltimate)
                .OrderBy(c => c.Id, StringComparer.Ordinal)
                .ToArray();
            if (ults.Length > 0)
            {
                var chosen = ults[rng.NextInt(ults.Length)];
                state.Ultimate.Equip(chosen);
            }
        }

        if (o.RemoveBasicCard)
        {
            int idx = state.Deck.FindIndex(c => string.Equals(c.Rarity, "BASIC", StringComparison.OrdinalIgnoreCase)
                || string.Equals(c.Rarity, "COMMON", StringComparison.OrdinalIgnoreCase));
            if (idx >= 0 && state.Deck.Count > 5)
            {
                state.Deck.RemoveAt(idx);
            }
        }

        if (o.EquipRandomMainKungFu)
        {
            string? subId = state.KungFu.SubSlot?.Definition.Id;
            var candidates = kungFus.Kungfus
                .Where(k => k.Id != "kf_tuna" && k.Id != subId && k.Id != state.KungFu.MainSlot?.Definition.Id)
                .ToArray();
            if (candidates.Length > 0)
            {
                var picked = candidates[rng.NextInt(candidates.Length)];
                if (state.KungFu.MainSlot is { Level: >= 2 })
                {
                    int dummyInsight = state.Insight;
                    state.KungFu.RespecKungFu(isSubSlot: false, ref dummyInsight, insightReduction: 0);
                }
                state.KungFu.EquipMain(picked);
            }
        }

        if (o.EquipRandomSubKungFu)
        {
            string? mainId = state.KungFu.MainSlot?.Definition.Id;
            var candidates = kungFus.Kungfus
                .Where(k => k.Id != "kf_tuna" && k.Id != mainId && k.Id != state.KungFu.SubSlot?.Definition.Id)
                .ToArray();
            if (candidates.Length > 0)
            {
                state.KungFu.EquipSub(candidates[rng.NextInt(candidates.Length)]);
            }
        }

        if (o.AddBreakthroughProgressPercent > 0 && state.KungFu.MainSlot is { CanBreakthrough: true } mainSlot)
        {
            int add = Math.Max(1, mainSlot.BreakthroughTarget * o.AddBreakthroughProgressPercent / 100);
            var ready = state.KungFu.RecordAndDetectReadyBreakthroughs(mainSlot.BreakthroughEventName!, add);
            foreach (var slot in ready)
            {
                state.KungFu.CommitBreakthrough(slot);
            }
        }

        state.LastEncounterResultText = o.ResultText;
        return new EncounterResolutionResult(state.ActiveEncounter?.Id ?? string.Empty, option.Id, o.ResultText, o.TriggerAmbushEnemyId);
    }

    private static void AddRandomRareCard(RunState state, CardCatalog mergedCards, string archetypeFilter, DeterministicRng rng)
    {
        bool any = string.Equals(archetypeFilter, "ANY", StringComparison.OrdinalIgnoreCase);
        var pool = mergedCards.CardsById.Values
            .Where(c => string.Equals(c.Rarity, "RARE", StringComparison.OrdinalIgnoreCase)
                && !c.CanSlotAsUltimate
                && (any || string.Equals(c.Archetype, archetypeFilter, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .ToArray();
        if (pool.Length > 0)
        {
            state.Deck.Add(pool[rng.NextInt(pool.Length)]);
        }
    }
}
