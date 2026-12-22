using System.Text.Json.Nodes;
using WenJianLu.Core.Data;
using Xunit;

namespace WenJianLu.Core.Tests.Data;

public sealed class JsonDataLoaderTests
{
    [Fact]
    public void Loaders_ReadRepositoryCatalogsAndBuildExactStarterDeck()
    {
        var cards = JsonDataLoader.LoadCardsFromFile(GetDataPath("cards_starter.json"));
        var enemies = JsonDataLoader.LoadEnemiesFromFile(GetDataPath("enemies_dummy.json"));

        Assert.Equal(4, cards.StarterDeckCardIds.Count(id => id == "base_strike"));
        Assert.Equal(4, cards.StarterDeckCardIds.Count(id => id == "base_defend"));
        Assert.Equal(1, cards.StarterDeckCardIds.Count(id => id == "base_lunge"));
        Assert.Equal(1, cards.StarterDeckCardIds.Count(id => id == "base_breathe"));

        var deck = StarterDeckBuilder.BuildStarterDeck(cards);
        Assert.Equal(10, deck.Count);
        Assert.Equal(4, deck.Count(card => card.Id == "base_strike"));
        Assert.Equal(4, deck.Count(card => card.Id == "base_defend"));
        Assert.Single(deck, card => card.Id == "base_lunge");
        Assert.Single(deck, card => card.Id == "base_breathe");
        Assert.All(deck, card =>
        {
            Assert.Equal("NONE", card.Archetype);
            Assert.Equal("BASIC", card.Rarity);
            Assert.Equal("NONE", card.ComboRole);
            Assert.Equal("NONE", card.ParryStyle);
            Assert.False(card.CanSlotAsUltimate);
            Assert.Equal("NONE", card.CorruptionBehavior);
            Assert.Null(card.AltState);
        });

        AssertCard(cards.CardsById["base_strike"], "粗浅拳脚", "ATTACK", 1, "DEAL_DAMAGE", "SINGLE_ENEMY", 5, 8);
        AssertCard(cards.CardsById["base_defend"], "胡乱招架", "PARRY", 1, "GAIN_BLOCK", "SELF", 4, 7);
        AssertCard(cards.CardsById["base_lunge"], "猛扑", "ATTACK", 1, "DEAL_DAMAGE", "SINGLE_ENEMY", 7, 10);
        AssertCard(cards.CardsById["base_breathe"], "深呼吸", "SKILL", 0, "DRAW_CARDS", "SELF", 1, 2);

        var enemy = enemies.EnemiesById["dummy_qingcheng_puppet"];
        Assert.Equal(1, enemy.Act);
        Assert.Equal("DUMMY", enemy.Role);
        Assert.Equal(45, enemy.BaseMaxHp);
        Assert.Equal(6, enemy.BaseMaxPosture);
        Assert.Equal("青城试剑木桩", enemy.NormalName);
        Assert.Equal("缝合试剑木桩", enemy.CorruptedName);
        Assert.Equal(3, enemy.LoopActions.Count);
        Assert.Equal(new[] { 0, 1, 2 }, enemy.LoopActions.Select(action => action.Step));
        Assert.Equal(new[] { "轻拍", "蓄势", "重拍" }, enemy.LoopActions.Select(action => action.Normal.Name));
        Assert.Equal(new[] { "FAST", "BUFF", "HARD" }, enemy.LoopActions.Select(action => action.Normal.Style));
        Assert.Equal(new[] { 6, 0, 8 }, enemy.LoopActions.Select(action => action.Normal.Damage));
        Assert.Equal(new[] { 0, 5, 0 }, enemy.LoopActions.Select(action => action.Normal.Block));
    }

    [Fact]
    public void LoadCardsFromJson_PreservesAndValidatesNonNullAlternateState()
    {
        var root = JsonNode.Parse(CreateValidCardCatalogJson())!.AsObject();
        var card = root["cards"]![0]!.AsObject();
        card["altState"] = new JsonObject
        {
            ["name"] = "异化试招",
            ["flavorText"] = "骨节在袖中轻响。",
            ["artOverlayId"] = "art_sample_alt",
            ["cost"] = 2,
            ["effects"] = new JsonArray
            {
                new JsonObject
                {
                    ["op"] = "DEAL_DAMAGE",
                    ["target"] = "SINGLE_ENEMY",
                    ["base"] = 7,
                    ["upgraded"] = 10
                }
            }
        };

        var catalog = JsonDataLoader.LoadCardsFromJson(root.ToJsonString());
        var alternate = Assert.IsType<CardStateDefinition>(catalog.CardsById["sample"].AltState);

        Assert.Equal("异化试招", alternate.Name);
        Assert.Equal(2, alternate.Cost);
        Assert.Equal("DEAL_DAMAGE", Assert.Single(alternate.Effects).Op);
    }

    [Fact]
    public void LoadCardsFromJson_RejectsDuplicateIdsWithCardContext()
    {
        var root = JsonNode.Parse(CreateValidCardCatalogJson())!.AsObject();
        root["cards"]!.AsArray().Add(root["cards"]![0]!.DeepClone());

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(root.ToJsonString()));

        Assert.Contains("sample", error.Message);
        Assert.Contains("cards[1].id", error.Message);
    }

    [Fact]
    public void LoadCardsFromJson_RejectsMissingCanSlotAsUltimateWithFieldContext()
    {
        var root = JsonNode.Parse(CreateValidCardCatalogJson())!.AsObject();
        root["cards"]![0]!.AsObject().Remove("canSlotAsUltimate");

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(root.ToJsonString()));

        Assert.Contains("sample", error.Message);
        Assert.Contains("canSlotAsUltimate", error.Message);
    }

    [Fact]
    public void LoadCardsFromJson_RejectsMissingNormalStateWithFieldContext()
    {
        var root = JsonNode.Parse(CreateValidCardCatalogJson())!.AsObject();
        root["cards"]![0]!.AsObject().Remove("normalState");

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(root.ToJsonString()));

        Assert.Contains("sample", error.Message);
        Assert.Contains("normalState", error.Message);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("archetype")]
    [InlineData("rarity")]
    [InlineData("cardType")]
    [InlineData("comboRole")]
    [InlineData("parryStyle")]
    [InlineData("canSlotAsUltimate")]
    [InlineData("corruptionBehavior")]
    [InlineData("normalState")]
    [InlineData("name")]
    [InlineData("flavorText")]
    [InlineData("effects")]
    public void LoadCardsFromJson_RejectsEveryMissingRequiredFieldWithFieldContext(string field)
    {
        var root = JsonNode.Parse(CreateValidCardCatalogJson())!.AsObject();
        var card = root["cards"]![0]!.AsObject();
        if (field is "name" or "flavorText" or "effects")
        {
            card["normalState"]!.AsObject().Remove(field);
        }
        else
        {
            card.Remove(field);
        }

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(root.ToJsonString()));

        Assert.Contains(field, error.Message);
    }

    [Fact]
    public void LoadCardsFromJson_RejectsEmptyEffectsWithCardContext()
    {
        var root = JsonNode.Parse(CreateValidCardCatalogJson())!.AsObject();
        root["cards"]![0]!["normalState"]!["effects"] = new JsonArray();

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(root.ToJsonString()));

        Assert.Contains("sample", error.Message);
        Assert.Contains("normalState.effects", error.Message);
    }

    [Fact]
    public void StarterDeckBuilder_RejectsDeckWithWrongCardCount()
    {
        var catalog = JsonDataLoader.LoadCardsFromJson(CreateValidCardCatalogJson());
        var shortCatalog = new CardCatalog(catalog.CardsById, new[] { "sample" });

        var error = Assert.Throws<DataValidationException>(() => StarterDeckBuilder.BuildStarterDeck(shortCatalog));

        Assert.Contains("starterDeck", error.Message);
        Assert.Contains("exactly 10", error.Message);
    }

    [Fact]
    public void StarterDeckBuilder_RejectsCardMissingFromCatalog()
    {
        var catalog = JsonDataLoader.LoadCardsFromJson(CreateValidCardCatalogJson());
        var invalidCatalog = new CardCatalog(catalog.CardsById, Enumerable.Repeat("missing_card", 10).ToArray());

        var error = Assert.Throws<DataValidationException>(() => StarterDeckBuilder.BuildStarterDeck(invalidCatalog));

        Assert.Contains("starterDeck[0]", error.Message);
        Assert.Contains("missing_card", error.Message);
    }
    [Fact]
    public void LoadCardsFromJson_RejectsNegativeCostWithFieldContext()
    {
        var root = JsonNode.Parse(CreateValidCardCatalogJson())!.AsObject();
        root["cards"]![0]!["normalState"]!["cost"] = -1;

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(root.ToJsonString()));

        Assert.Contains("sample", error.Message);
        Assert.Contains("normalState.cost", error.Message);
    }

    [Fact]
    public void LoadCardsFromJson_RejectsUnknownOperationWithCardAndFieldContext()
    {
        var root = JsonNode.Parse(CreateValidCardCatalogJson())!.AsObject();
        root["cards"]![0]!["normalState"]!["effects"]![0]!["op"] = "UNKNOWN_OP";

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(root.ToJsonString()));

        Assert.Contains("sample", error.Message);
        Assert.Contains("normalState.effects[0].op", error.Message);
        Assert.Contains("UNKNOWN_OP", error.Message);
    }

    [Fact]
    public void LoadCardsFromJson_RejectsStarterDeckReferencesToUnknownCards()
    {
        var root = JsonNode.Parse(CreateValidCardCatalogJson())!.AsObject();
        root["starterDeck"]![0] = "missing_card";

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadCardsFromJson(root.ToJsonString()));

        Assert.Contains("starterDeck[0]", error.Message);
        Assert.Contains("missing_card", error.Message);
    }

    [Theory]
    [InlineData("baseMaxHp", 0, "baseMaxHp")]
    [InlineData("baseMaxPosture", -1, "baseMaxPosture")]
    public void LoadEnemiesFromJson_RejectsInvalidHealthOrPosture(string field, int value, string expectedLocation)
    {
        var root = JsonNode.Parse(CreateValidEnemyCatalogJson())!.AsObject();
        root["enemies"]![0]![field] = value;

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadEnemiesFromJson(root.ToJsonString()));

        Assert.Contains("enemy_sample", error.Message);
        Assert.Contains(expectedLocation, error.Message);
    }

    [Fact]
    public void LoadEnemiesFromJson_RejectsEmptyIntentLoopWithEnemyContext()
    {
        var root = JsonNode.Parse(CreateValidEnemyCatalogJson())!.AsObject();
        root["enemies"]![0]!["loopActions"] = new JsonArray();

        var error = Assert.Throws<DataValidationException>(() => JsonDataLoader.LoadEnemiesFromJson(root.ToJsonString()));

        Assert.Contains("enemy_sample", error.Message);
        Assert.Contains("loopActions", error.Message);
    }

    private static void AssertCard(
        CardDefinition card,
        string expectedName,
        string expectedType,
        int expectedCost,
        string expectedOp,
        string expectedTarget,
        int expectedBase,
        int expectedUpgraded)
    {
        Assert.Equal(expectedName, card.NormalState.Name);
        Assert.Equal(expectedType, card.CardType);
        Assert.Equal(expectedCost, card.NormalState.Cost);
        var effect = Assert.Single(card.NormalState.Effects);
        Assert.Equal(expectedOp, effect.Op);
        Assert.Equal(expectedTarget, effect.Target);
        Assert.Equal(expectedBase, effect.Base);
        Assert.Equal(expectedUpgraded, effect.Upgraded);
    }

    private static string GetDataPath(string fileName)
    {
        var repositoryRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        return Path.Combine(repositoryRoot, "godot", "Data", fileName);
    }

    private static string CreateValidCardCatalogJson() => """
        {
          "$schema": "https://wenjianlu.dev/schemas/card.v1.json",
          "starterDeck": ["sample"],
          "cards": [
            {
              "id": "sample",
              "archetype": "NONE",
              "rarity": "BASIC",
              "cardType": "ATTACK",
              "comboRole": "NONE",
              "parryStyle": "NONE",
              "canSlotAsUltimate": false,
              "corruptionBehavior": "NONE",
              "normalState": {
                "name": "测试招式",
                "flavorText": "测试说明",
                "artOverlayId": "art_sample",
                "cost": 1,
                "effects": [
                  { "op": "DEAL_DAMAGE", "target": "SINGLE_ENEMY", "base": 5, "upgraded": 8 }
                ]
              },
              "altState": null
            }
          ]
        }
        """;

    private static string CreateValidEnemyCatalogJson() => """
        {
          "$schema": "https://wenjianlu.dev/schemas/enemy.v1.json",
          "enemies": [
            {
              "id": "enemy_sample",
              "act": 1,
              "role": "DUMMY",
              "baseMaxHp": 45,
              "baseMaxPosture": 6,
              "normalName": "测试木桩",
              "corruptedName": "异化木桩",
              "loopActions": [
                { "step": 0, "normal": { "name": "轻拍", "style": "FAST", "damage": 6, "block": 0 } }
              ]
            }
          ]
        }
        """;
}

