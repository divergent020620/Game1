using WenJianLu.Core.Data;
using Xunit;

namespace WenJianLu.Core.Tests.Data;

public sealed class QingChengCardsTests
{
    private static readonly string[] ExpectedUltimateIds = { "qc_renjian", "qc_wanjian" };

    [Fact]
    public void LoadCardsFromFile_Loads24QingchengCardsWithExactRarityAndUltimateDistribution()
    {
        var catalog = JsonDataLoader.LoadCardsFromFile(GetDataPath("cards_qingcheng.json"));

        Assert.Equal(24, catalog.CardsById.Count);
        Assert.Equal(24, catalog.CardsById.Keys.Distinct(StringComparer.Ordinal).Count());
        Assert.All(catalog.CardsById.Values, card => Assert.Equal("QINGCHENG", card.Archetype));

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
    public void MergeCardCatalogs_Sprint2AndQingcheng_SucceedsAndContainsAll24QingchengCards()
    {
        var sprint2 = JsonDataLoader.LoadCardsFromFile(GetDataPath("cards_sprint2.json"));
        var qingcheng = JsonDataLoader.LoadCardsFromFile(GetDataPath("cards_qingcheng.json"));

        var merged = JsonDataLoader.MergeCardCatalogs(sprint2, qingcheng);

        // sprint2 contributes 9 cards, 5 of which are also defined in cards_qingcheng.json.
        Assert.Equal(28, merged.CardsById.Count);
        Assert.All(qingcheng.CardsById.Keys, id => Assert.True(merged.CardsById.ContainsKey(id), $"Merged catalog is missing Qingcheng card '{id}'."));
        Assert.All(sprint2.CardsById.Keys, id => Assert.True(merged.CardsById.ContainsKey(id), $"Merged catalog is missing Sprint 2 card '{id}'."));
        Assert.Equal(24, merged.CardsById.Values.Count(card => card.Archetype == "QINGCHENG"));
        Assert.Equal(3, merged.CardsById.Values.Count(card => card.IsPollution));

        // First-come-first-served: earlier catalogs keep ownership of overlapping IDs.
        Assert.Same(sprint2.CardsById["qc_bajian"], merged.CardsById["qc_bajian"]);
        Assert.Same(qingcheng.CardsById["qc_wanjian"], merged.CardsById["qc_wanjian"]);
        Assert.Equal(
            sprint2.StarterDeckCardIds.Concat(qingcheng.StarterDeckCardIds),
            merged.StarterDeckCardIds);
    }

    private static void AssertDualStateCardIsComplete(CardDefinition card)
    {
        Assert.False(string.IsNullOrWhiteSpace(card.Id));
        Assert.False(string.IsNullOrWhiteSpace(card.CardType));
        Assert.False(string.IsNullOrWhiteSpace(card.ComboRole));
        Assert.False(string.IsNullOrWhiteSpace(card.ParryStyle));
        Assert.False(string.IsNullOrWhiteSpace(card.CorruptionBehavior));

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
