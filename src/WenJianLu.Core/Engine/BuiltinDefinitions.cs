using WenJianLu.Core.Data;
using WenJianLu.Core.Events;

namespace WenJianLu.Core.Engine;

/// <summary>
/// Fallback definitions for the Sprint 2 pollution cards and the hatched minion. The engine prefers the
/// caller-supplied <see cref="CardCatalog"/> / <see cref="EnemyCatalog"/>; these mirror godot/Data/*_sprint2.json
/// so injection and egg hatching also work when a caller starts a combat without catalogs.
/// </summary>
internal static class BuiltinDefinitions
{
    private static readonly CardDefinition Whisper = CreatePollution(
        "pol_whisper", "呓语", "耳边分不清是风声还是算盘声，越算越乱。", "art_pol_whisper", retainInHand: false);
    private static readonly CardDefinition Egg = CreatePollution(
        "pol_egg", "活卵", "掌心微微搏动，像有什么东西正数着日子等破壳。", "art_pol_egg", retainInHand: true);
    private static readonly CardDefinition Madness = CreatePollution(
        "pol_madness", "癫狂", "你听见自己在跟空气对账，一条一条，越对越真。", "art_pol_madness", retainInHand: true);

    private static readonly EnemyDefinition WormServant = new(
        "minion_worm_servant",
        2,
        "MINION",
        15,
        2,
        "虫侍",
        "虫侍",
        new[]
        {
            new EnemyLoopActionDefinition(0, new EnemyIntentDefinition("啃噬", "FAST", 4, 0, 1), null),
        });

    public static bool TryGetCard(string cardId, CardCatalog? catalog, out CardDefinition definition)
    {
        if (catalog is not null && catalog.CardsById.TryGetValue(cardId, out var fromCatalog))
        {
            definition = fromCatalog;
            return true;
        }

        switch (cardId)
        {
            case "pol_whisper":
                definition = Whisper;
                return true;
            case "pol_egg":
                definition = Egg;
                return true;
            case "pol_madness":
                definition = Madness;
                return true;
            default:
                definition = null!;
                return false;
        }
    }

    public static CardDefinition GetCard(string cardId, CardCatalog? catalog)
        => TryGetCard(cardId, catalog, out var definition)
            ? definition
            : throw new InvalidOperationException($"Unknown card id '{cardId}' for injection.");

    public static EnemyDefinition GetEnemy(string enemyId, EnemyCatalog? catalog)
    {
        if (catalog is not null && catalog.EnemiesById.TryGetValue(enemyId, out var fromCatalog))
        {
            return fromCatalog;
        }

        if (enemyId == "minion_worm_servant")
        {
            return WormServant;
        }

        throw new InvalidOperationException($"Unknown enemy id '{enemyId}'.");
    }

    public static CardZone ParseCardZone(string? zone)
    {
        if (string.IsNullOrWhiteSpace(zone))
        {
            return CardZone.DiscardPile;
        }

        return zone.Trim().ToUpperInvariant() switch
        {
            "HAND" => CardZone.Hand,
            "DRAW_PILE" => CardZone.DrawPile,
            "DISCARD_PILE" => CardZone.DiscardPile,
            "LIMBO" => CardZone.Limbo,
            "EXHAUST_PILE" => CardZone.ExhaustPile,
            _ => CardZone.DiscardPile,
        };
    }

    private static CardDefinition CreatePollution(string id, string name, string flavorText, string artId, bool retainInHand)
        => new(
            id,
            "NONE",
            "POLLUTION",
            "POLLUTION",
            "NONE",
            "NONE",
            false,
            "NONE",
            new CardStateDefinition(name, flavorText, artId, 0, Array.Empty<CardEffectDefinition>()),
            null,
            isPollution: true,
            unplayable: true,
            exhaustOnPlay: false,
            retainInHand: retainInHand);
}
