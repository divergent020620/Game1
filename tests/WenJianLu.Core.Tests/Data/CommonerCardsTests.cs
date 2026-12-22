using WenJianLu.Core.Data;
using Xunit;

namespace WenJianLu.Core.Tests.Data;

public sealed class CommonerCardsTests
{
    private static readonly string[] ExpectedUltimateIds = { "sj_dingqiankun", "sj_zongqingsuan" };
    private static readonly string[] ExpectedPowerCardIds = { "sj_gongyoutongxin", "sj_tielv", "sj_youyanbujin" };
    private static readonly string[] ExpectedDebtOps = { "APPLY_DEBT", "DOUBLE_DEBT", "CONSUME_DEBT_DAMAGE" };
    private static readonly string[] ExpectedIgnoreBoneArmorAltCards =
    {
        "sj_chaidao",
        "sj_chaifang",
        "sj_dingqiankun",
        "sj_zongqingsuan",
    };

    [Fact]
    public void LoadCardsFromFile_Loads24CommonerCardsAllAwakenPurifyWithExactDistribution()
    {
        var catalog = JsonDataLoader.LoadCardsFromFile(GetDataPath("cards_commoner.json"));

        Assert.Equal(24, catalog.CardsById.Count);
        Assert.Equal(24, catalog.CardsById.Keys.Distinct(StringComparer.Ordinal).Count());
        Assert.All(catalog.CardsById.Values, card => Assert.Equal("COMMONER", card.Archetype));
        Assert.All(catalog.CardsById.Values, card => Assert.Equal("AWAKEN_PURIFY", card.CorruptionBehavior));
        Assert.Equal(0, catalog.CardsById.Values.Count(card => card.CorruptionBehavior == "CORRUPT"));

        Assert.Equal(10, catalog.CardsById.Values.Count(card => card.Rarity == "COMMON"));
        Assert.Equal(12, catalog.CardsById.Values.Count(card => card.Rarity == "RARE"));
        Assert.Equal(2, catalog.CardsById.Values.Count(card => card.Rarity == "ULTIMATE"));

        var ultimateIds = catalog.CardsById.Values
            .Where(card => card.CanSlotAsUltimate)
            .Select(card => card.Id)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(ExpectedUltimateIds, ultimateIds);

        foreach (var ultimateId in ExpectedUltimateIds)
        {
            var card = catalog.CardsById[ultimateId];
            Assert.Equal("ULTIMATE", card.Rarity);
            Assert.True(card.CanSlotAsUltimate);
        }

        Assert.Equal(2, catalog.CardsById.Values.Count(card => card.CanSlotAsUltimate));
        Assert.All(
            catalog.CardsById.Values.Where(card => !ExpectedUltimateIds.Contains(card.Id)),
            card =>
            {
                Assert.False(card.CanSlotAsUltimate);
                Assert.NotEqual("ULTIMATE", card.Rarity);
            });

        Assert.All(catalog.CardsById.Values, AssertDualStateCardIsComplete);

        Assert.NotEmpty(catalog.StarterDeckCardIds);
        Assert.All(catalog.StarterDeckCardIds, id => Assert.True(catalog.CardsById.ContainsKey(id), $"Starter deck references unknown card ID '{id}'."));
    }

    [Fact]
    public void LoadCardsFromFile_CommonerCardsCarryDebtCoreOpsPowerCardsAndAwakenedBoneArmorPiercing()
    {
        var catalog = JsonDataLoader.LoadCardsFromFile(GetDataPath("cards_commoner.json"));

        var opsByCard = catalog.CardsById.Values.ToDictionary(
            card => card.Id,
            card => CollectOps(card.NormalState).Concat(CollectOps(Assert.IsType<CardStateDefinition>(card.AltState))).ToHashSet(StringComparer.Ordinal),
            StringComparer.Ordinal);

        foreach (var debtOp in ExpectedDebtOps)
        {
            Assert.Contains(opsByCard, pair => pair.Value.Contains(debtOp));
        }

        // Every debt op must be used by at least one card in each of the two states where the design calls for it.
        Assert.Contains("sj_dengzhang", opsByCard.Where(pair => pair.Value.Contains("APPLY_DEBT")).Select(pair => pair.Key));
        Assert.Contains("sj_ligunli", opsByCard.Where(pair => pair.Value.Contains("DOUBLE_DEBT")).Select(pair => pair.Key));
        Assert.Contains("sj_zongqingsuan", opsByCard.Where(pair => pair.Value.Contains("CONSUME_DEBT_DAMAGE")).Select(pair => pair.Key));

        var powerCards = catalog.CardsById.Values.Where(card => card.CardType == "POWER").ToArray();
        Assert.Equal(3, powerCards.Length);
        Assert.Equal(ExpectedPowerCardIds, powerCards.Select(card => card.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray());
        Assert.All(powerCards, card =>
        {
            Assert.True(card.ExhaustOnPlay, $"Power card '{card.Id}' must move to the exhaust pile after resolving.");
            var normalRegisterPowers = CollectEffects(card.NormalState)
                .Where(effect => effect.Op == "REGISTER_POWER")
                .ToArray();
            Assert.NotEmpty(normalRegisterPowers);
            Assert.All(normalRegisterPowers, effect => Assert.False(string.IsNullOrWhiteSpace(effect.PowerId)));
        });

        var altCardsWithBoneArmorPiercing = catalog.CardsById.Values
            .Where(card => CollectEffects(Assert.IsType<CardStateDefinition>(card.AltState)).Any(effect => effect.IgnoreBoneArmor))
            .Select(card => card.Id)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(ExpectedIgnoreBoneArmorAltCards, altCardsWithBoneArmorPiercing);

        var chaidaoAlt = Assert.IsType<CardStateDefinition>(catalog.CardsById["sj_chaidao"].AltState);
        var chaidaoPiercingStrike = Assert.Single(chaidaoAlt.Effects, effect => effect.Op == "DEAL_DAMAGE" && effect.IgnoreBoneArmor);
        Assert.True(chaidaoPiercingStrike.IgnoreBlock);
        Assert.StartsWith("【去魅】", chaidaoAlt.Name);
    }

    [Fact]
    public void MergeCardCatalogs_Sprint2QingchengAndCommoner_ProducesUnified48CardPlusPollutionCatalog()
    {
        var sprint2 = JsonDataLoader.LoadCardsFromFile(GetDataPath("cards_sprint2.json"));
        var qingcheng = JsonDataLoader.LoadCardsFromFile(GetDataPath("cards_qingcheng.json"));
        var commoner = JsonDataLoader.LoadCardsFromFile(GetDataPath("cards_commoner.json"));

        var merged = JsonDataLoader.MergeCardCatalogs(sprint2, qingcheng, commoner);

        // 24 Qingcheng + 24 Commoner + 3 pollution cards; the 6 non-pollution Sprint 2 cards
        // share IDs with the archetype catalogs, so they collapse instead of duplicating.
        Assert.Equal(51, merged.CardsById.Count);
        Assert.Equal(24, merged.CardsById.Values.Count(card => card.Archetype == "QINGCHENG"));
        Assert.Equal(24, merged.CardsById.Values.Count(card => card.Archetype == "COMMONER"));
        var pollutionIds = merged.CardsById.Values
            .Where(card => card.IsPollution)
            .Select(card => card.Id)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(new[] { "pol_egg", "pol_madness", "pol_whisper" }, pollutionIds);

        Assert.All(qingcheng.CardsById.Keys, id => Assert.True(merged.CardsById.ContainsKey(id), $"Merged catalog is missing Qingcheng card '{id}'."));
        Assert.All(commoner.CardsById.Keys, id => Assert.True(merged.CardsById.ContainsKey(id), $"Merged catalog is missing Commoner card '{id}'."));
        Assert.All(sprint2.CardsById.Keys, id => Assert.True(merged.CardsById.ContainsKey(id), $"Merged catalog is missing Sprint 2 card '{id}'."));

        Assert.Equal(2, merged.CardsById.Values.Count(card => card.CanSlotAsUltimate && card.Archetype == "QINGCHENG"));
        Assert.Equal(2, merged.CardsById.Values.Count(card => card.CanSlotAsUltimate && card.Archetype == "COMMONER"));

        Assert.Equal(
            sprint2.StarterDeckCardIds.Concat(qingcheng.StarterDeckCardIds).Concat(commoner.StarterDeckCardIds),
            merged.StarterDeckCardIds);
        Assert.Equal(34, merged.StarterDeckCardIds.Count);
        Assert.All(merged.StarterDeckCardIds, id => Assert.True(merged.CardsById.ContainsKey(id), $"Merged starter deck references unknown card ID '{id}'."));
    }

    private static IEnumerable<CardEffectDefinition> CollectEffects(CardStateDefinition state)
        => state.Effects.SelectMany(CollectEffects);

    private static IEnumerable<CardEffectDefinition> CollectEffects(CardEffectDefinition effect)
    {
        yield return effect;

        foreach (var nested in Flatten(effect.Then)
                     .Concat(Flatten(effect.IfTrue))
                     .Concat(Flatten(effect.IfFalse))
                     .Concat(Flatten(effect.ParryCounterEffects)))
        {
            yield return nested;
        }
    }

    private static IEnumerable<CardEffectDefinition> Flatten(IReadOnlyList<CardEffectDefinition>? effects)
        => effects is null ? Enumerable.Empty<CardEffectDefinition>() : effects.SelectMany(CollectEffects);

    private static IEnumerable<string> CollectOps(CardStateDefinition state)
        => CollectEffects(state).Select(effect => effect.Op);

    private static void AssertDualStateCardIsComplete(CardDefinition card)
    {
        Assert.False(string.IsNullOrWhiteSpace(card.Id));
        Assert.False(string.IsNullOrWhiteSpace(card.CardType));
        Assert.False(string.IsNullOrWhiteSpace(card.ComboRole));
        Assert.False(string.IsNullOrWhiteSpace(card.ParryStyle));

        AssertStateIsValid(card.NormalState, card.Id, "normalState");

        var altState = Assert.IsType<CardStateDefinition>(card.AltState);
        AssertStateIsValid(altState, card.Id, "altState");
    }

    private static void AssertStateIsValid(CardStateDefinition state, string cardId, string stateName)
    {
        Assert.False(string.IsNullOrWhiteSpace(state.Name), $"Card '{cardId}' {stateName} name is empty.");
        Assert.False(string.IsNullOrWhiteSpace(state.FlavorText), $"Card '{cardId}' {stateName} flavorText is empty.");
        Assert.False(string.IsNullOrWhiteSpace(state.ArtOverlayId), $"Card '{cardId}' {stateName} artOverlayId is empty.");
        Assert.True(state.Cost >= 0, $"Card '{cardId}' {stateName} has a negative cost.");
        Assert.NotEmpty(state.Effects);
        AssertEffectsAreValid(state.Effects, cardId, stateName);
    }

    private static void AssertEffectsAreValid(IReadOnlyList<CardEffectDefinition> effects, string cardId, string stateName)
    {
        Assert.NotEmpty(effects);
        foreach (var effect in effects)
        {
            Assert.Contains(effect.Op, JsonDataLoader.DefaultAllowedOps);
            Assert.False(string.IsNullOrWhiteSpace(effect.Target), $"Card '{cardId}' {stateName} effect '{effect.Op}' has an empty target.");
            Assert.True(effect.Hits >= 1, $"Card '{cardId}' {stateName} effect '{effect.Op}' has hits < 1.");
            if (effect.Op is not ("MODIFY_INSIGHT" or "MODIFY_NEXT_CARD_COST"))
            {
                Assert.True(effect.Base >= 0, $"Card '{cardId}' {stateName} effect '{effect.Op}' has a negative base value.");
                Assert.True(effect.Upgraded >= 0, $"Card '{cardId}' {stateName} effect '{effect.Op}' has a negative upgraded value.");
            }

            if (effect.Then is not null)
            {
                AssertEffectsAreValid(effect.Then, cardId, stateName);
            }

            if (effect.IfTrue is not null)
            {
                AssertEffectsAreValid(effect.IfTrue, cardId, stateName);
            }

            if (effect.IfFalse is not null)
            {
                AssertEffectsAreValid(effect.IfFalse, cardId, stateName);
            }

            if (effect.ParryCounterEffects is not null)
            {
                AssertEffectsAreValid(effect.ParryCounterEffects, cardId, stateName);
            }
        }
    }

    private static string GetDataPath(string fileName)
    {
        var repositoryRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        return Path.Combine(repositoryRoot, "godot", "Data", fileName);
    }
}
