using System.Text.Json;

namespace WenJianLu.Core.Data;

/// <summary>
/// Loads and validates the dual-state kungfu catalog (<c>godot/Data/kungfu.json</c>, schema kungfu.v1.json).
/// Kungfu effects reuse the card effect parser, so every effect op must be registered in
/// <see cref="DefaultAllowedOps"/> (card ops plus kungfu passive-modifier ops).
/// </summary>
public static class KungFuDataLoader
{
    /// <summary>Passive-modifier ops that only kungfu triggers / respec traits use.</summary>
    public static IReadOnlySet<string> ExtraAllowedOps { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "ADD_DAMAGE",
        "ADD_SCALING_RESOURCE",
        "IMMUNE_DAMAGE",
        "IMMUNE_DEBUFF",
        "LOCK_AWAKEN_STATE",
        "MODIFY_CARD_BASE_STATS",
        "MODIFY_DEBT_APPLIED",
        "MODIFY_DEBT_INTEREST",
        "MODIFY_DEBT_RETAIN_PERCENT",
        "MODIFY_ENEMY_DAMAGE_PER_DEBT",
        "MODIFY_FINISHER_INTENT_BONUS",
        "MODIFY_GOLD",
        "MODIFY_INSIGHT_GAIN_PERCENT",
        "MODIFY_MAX_HP",
        "NEGATE_POLLUTION_INJECT",
        "PREVENT_POLLUTION_TURN_END_DAMAGE",
        "PREVENT_WHISPER_TURN_END_DAMAGE",
        "RESTRICT_HEAL",
        "TRIGGER_LEDGER_AUDIT"
    };

    /// <summary>All ops accepted in kungfu triggers and respec traits by default.</summary>
    public static IReadOnlySet<string> DefaultAllowedOps { get; } = BuildDefaultAllowedOps();

    public static KungFuCatalog LoadFromJson(string json, IReadOnlySet<string>? allowedOps = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        var effectiveAllowedOps = allowedOps ?? DefaultAllowedOps;

        using var document = ParseDocument(json);
        var root = JsonDataLoader.RequireObject(document.RootElement, "$root");
        JsonDataLoader.ReadRequiredString(root, "$schema", "$root");
        var kungfuElements = JsonDataLoader.ReadRequiredArray(root, "kungfus", "$root");

        var kungfusById = new Dictionary<string, KungFuDefinition>(StringComparer.Ordinal);
        var orderedKungfus = new List<KungFuDefinition>();
        int index = 0;

        foreach (var kungfuElement in kungfuElements.EnumerateArray())
        {
            string itemPath = $"kungfus[{index}]";
            var kungfuObject = JsonDataLoader.RequireObject(kungfuElement, itemPath);
            string id = JsonDataLoader.ReadRequiredString(kungfuObject, "id", itemPath);
            string kungFuPath = $"{itemPath}(id='{id}')";

            if (kungfusById.ContainsKey(id))
            {
                throw Invalid($"{itemPath}.id", $"Duplicate kungfu ID '{id}'.");
            }

            string archetype = JsonDataLoader.ReadRequiredString(kungfuObject, "archetype", kungFuPath);
            string rarity = JsonDataLoader.ReadRequiredString(kungfuObject, "rarity", kungFuPath);
            string element = JsonDataLoader.ReadRequiredString(kungfuObject, "element", kungFuPath);
            string corruptionBehavior = JsonDataLoader.ReadRequiredString(kungfuObject, "corruptionBehavior", kungFuPath);

            var normalElement = JsonDataLoader.ReadRequiredProperty(kungfuObject, "normal", kungFuPath);
            var normal = ReadState(normalElement, $"{kungFuPath}.normal", id, effectiveAllowedOps, isNormalState: true);

            var altElement = JsonDataLoader.ReadRequiredProperty(kungfuObject, "altState", kungFuPath);
            var altState = ReadState(altElement, $"{kungFuPath}.altState", id, effectiveAllowedOps, isNormalState: false);

            var subSlotModifier = ReadSubSlotModifier(kungfuObject, kungFuPath);

            var respecElement = JsonDataLoader.ReadRequiredProperty(kungfuObject, "respecInheritance", kungFuPath);
            var respecInheritance = ReadRespecInheritance(
                respecElement,
                $"{kungFuPath}.respecInheritance",
                id,
                effectiveAllowedOps);

            var definition = new KungFuDefinition(
                id,
                archetype,
                rarity,
                element,
                corruptionBehavior,
                normal,
                altState,
                subSlotModifier,
                respecInheritance);
            kungfusById.Add(id, definition);
            orderedKungfus.Add(definition);
            index++;
        }

        return new KungFuCatalog(kungfusById, orderedKungfus);
    }

    public static KungFuCatalog LoadFromFile(string path, IReadOnlySet<string>? allowedOps = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return LoadFromJson(File.ReadAllText(path), allowedOps);
    }

    private static IReadOnlySet<string> BuildDefaultAllowedOps()
    {
        var ops = new HashSet<string>(JsonDataLoader.DefaultAllowedOps, StringComparer.Ordinal);
        ops.UnionWith(ExtraAllowedOps);
        return ops;
    }

    private static KungFuStateDefinition ReadState(
        JsonElement stateElement,
        string location,
        string kungFuId,
        IReadOnlySet<string> allowedOps,
        bool isNormalState)
    {
        var stateObject = JsonDataLoader.RequireObject(stateElement, location);
        string name = JsonDataLoader.ReadRequiredString(stateObject, "name", location);
        string desc = JsonDataLoader.ReadOptionalString(stateObject, "desc", location) ?? string.Empty;

        var tiers = new List<KungFuTierDefinition>();
        if (stateObject.TryGetProperty("tiers", out var tiersElement) && tiersElement.ValueKind != JsonValueKind.Null)
        {
            string tiersLocation = $"{location}.tiers";
            if (tiersElement.ValueKind != JsonValueKind.Array)
            {
                throw Invalid(tiersLocation, "Expected a JSON array.");
            }

            if (tiersElement.GetArrayLength() == 0)
            {
                throw Invalid(tiersLocation, $"KungFu '{kungFuId}' state tiers must contain at least one tier.");
            }

            int tierIndex = 0;
            foreach (var tierElement in tiersElement.EnumerateArray())
            {
                string tierPath = $"{tiersLocation}[{tierIndex}]";
                tiers.Add(ReadTier(tierElement, tierPath, kungFuId, allowedOps, expectedLevel: tierIndex + 1));
                tierIndex++;
            }
        }
        else if (isNormalState)
        {
            throw Invalid(
                $"{location}.tiers",
                $"KungFu '{kungFuId}' normal state requires a non-empty tiers list.");
        }

        var triggers = ReadTriggers(stateObject, "triggers", location, kungFuId, allowedOps);

        if (!isNormalState && tiers.Count == 0 && triggers.Count == 0)
        {
            throw Invalid(
                location,
                $"KungFu '{kungFuId}' alt state requires either tiers or triggers.");
        }

        return new KungFuStateDefinition(name, desc, tiers, triggers);
    }

    private static KungFuTierDefinition ReadTier(
        JsonElement tierElement,
        string tierPath,
        string kungFuId,
        IReadOnlySet<string> allowedOps,
        int expectedLevel)
    {
        var tierObject = JsonDataLoader.RequireObject(tierElement, tierPath);
        int level = JsonDataLoader.ReadRequiredInt32(tierObject, "level", tierPath);
        if (level != expectedLevel)
        {
            throw Invalid(
                $"{tierPath}.level",
                $"KungFu '{kungFuId}' tier level must be {expectedLevel} (tiers must be numbered consecutively from 1) but was {level}.");
        }

        string desc = JsonDataLoader.ReadRequiredString(tierObject, "desc", tierPath);

        KungFuBreakthroughCondition? breakthrough = null;
        if (tierObject.TryGetProperty("breakthrough", out var breakthroughElement)
            && breakthroughElement.ValueKind != JsonValueKind.Null)
        {
            breakthrough = ReadBreakthrough(breakthroughElement, $"{tierPath}.breakthrough", kungFuId);
        }

        var triggers = ReadTriggers(tierObject, "triggers", tierPath, kungFuId, allowedOps, required: true);
        return new KungFuTierDefinition(level, desc, breakthrough, triggers);
    }

    private static KungFuBreakthroughCondition ReadBreakthrough(
        JsonElement breakthroughElement,
        string location,
        string kungFuId)
    {
        var breakthroughObject = JsonDataLoader.RequireObject(breakthroughElement, location);
        string @event = JsonDataLoader.ReadRequiredString(breakthroughObject, "event", location);
        int targetCount = JsonDataLoader.ReadRequiredInt32(breakthroughObject, "targetCount", location);
        if (targetCount <= 0)
        {
            throw Invalid(
                $"{location}.targetCount",
                $"KungFu '{kungFuId}' breakthrough targetCount must be greater than zero.");
        }

        return new KungFuBreakthroughCondition(@event, targetCount);
    }

    private static IReadOnlyList<KungFuTriggerDefinition> ReadTriggers(
        JsonElement stateObject,
        string propertyName,
        string location,
        string kungFuId,
        IReadOnlySet<string> allowedOps,
        bool required = false)
    {
        if (!stateObject.TryGetProperty(propertyName, out var triggersElement)
            || triggersElement.ValueKind == JsonValueKind.Null)
        {
            if (required)
            {
                throw Invalid(
                    $"{location}.{propertyName}",
                    $"KungFu '{kungFuId}' requires a non-empty {propertyName} list.");
            }

            return Array.Empty<KungFuTriggerDefinition>();
        }

        string triggersLocation = $"{location}.{propertyName}";
        if (triggersElement.ValueKind != JsonValueKind.Array)
        {
            throw Invalid(triggersLocation, "Expected a JSON array.");
        }

        if (triggersElement.GetArrayLength() == 0)
        {
            if (required)
            {
                throw Invalid(
                    triggersLocation,
                    $"KungFu '{kungFuId}' requires a non-empty {propertyName} list.");
            }

            return Array.Empty<KungFuTriggerDefinition>();
        }

        var triggers = new List<KungFuTriggerDefinition>(triggersElement.GetArrayLength());
        int triggerIndex = 0;
        foreach (var triggerElement in triggersElement.EnumerateArray())
        {
            string triggerPath = $"{triggersLocation}[{triggerIndex}]";
            var triggerObject = JsonDataLoader.RequireObject(triggerElement, triggerPath);
            string @event = JsonDataLoader.ReadRequiredString(triggerObject, "event", triggerPath);
            var effects = ReadEffectsArray(triggerObject, "effects", triggerPath, kungFuId, allowedOps);
            triggers.Add(new KungFuTriggerDefinition(@event, effects));
            triggerIndex++;
        }

        return Array.AsReadOnly(triggers.ToArray());
    }

    private static IReadOnlyList<KungFuEffectDefinition> ReadEffectsArray(
        JsonElement ownerObject,
        string propertyName,
        string location,
        string kungFuId,
        IReadOnlySet<string> allowedOps)
    {
        var effectsElement = JsonDataLoader.ReadRequiredProperty(ownerObject, propertyName, location);
        string effectsLocation = $"{location}.{propertyName}";
        if (effectsElement.ValueKind != JsonValueKind.Array)
        {
            throw Invalid(effectsLocation, "Expected a JSON array.");
        }

        if (effectsElement.GetArrayLength() == 0)
        {
            throw Invalid(effectsLocation, $"KungFu '{kungFuId}' effect list must contain at least one effect.");
        }

        var effects = new List<KungFuEffectDefinition>(effectsElement.GetArrayLength());
        int effectIndex = 0;
        foreach (var effectElement in effectsElement.EnumerateArray())
        {
            string effectPath = $"{effectsLocation}[{effectIndex}]";
            var effectObject = JsonDataLoader.RequireObject(effectElement, effectPath);
            string? effectEvent = JsonDataLoader.ReadOptionalString(effectObject, "event", effectPath);
            var effect = JsonDataLoader.ReadEffectForOwner(
                effectObject,
                effectPath,
                kungFuId,
                allowedOps,
                depth: 1,
                ownerKind: "KungFu");
            effects.Add(new KungFuEffectDefinition(effectEvent, effect));
            effectIndex++;
        }

        return Array.AsReadOnly(effects.ToArray());
    }

    private static KungFuSubSlotModifier? ReadSubSlotModifier(JsonElement kungfuObject, string kungFuPath)
    {
        if (!kungfuObject.TryGetProperty("subSlotModifier", out var modifierElement)
            || modifierElement.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        string location = $"{kungFuPath}.subSlotModifier";
        var modifierObject = JsonDataLoader.RequireObject(modifierElement, location);
        int scalePercent = JsonDataLoader.ReadRequiredInt32(modifierObject, "scalePercent", location);
        if (scalePercent is < 1 or > 100)
        {
            throw Invalid($"{location}.scalePercent", "Sub-slot scalePercent must be between 1 and 100.");
        }

        string desc = JsonDataLoader.ReadRequiredString(modifierObject, "desc", location);
        return new KungFuSubSlotModifier(scalePercent, desc);
    }

    private static RespecTraitDefinition ReadRespecInheritance(
        JsonElement element,
        string location,
        string kungFuId,
        IReadOnlySet<string> allowedOps)
    {
        var respecObject = JsonDataLoader.RequireObject(element, location);
        int minLevelRequired = JsonDataLoader.ReadRequiredInt32(respecObject, "minLevelRequired", location);
        if (minLevelRequired < 1)
        {
            throw Invalid(
                $"{location}.minLevelRequired",
                $"KungFu '{kungFuId}' respec minLevelRequired must be at least 1.");
        }

        string traitId = JsonDataLoader.ReadRequiredString(respecObject, "traitId", location);
        string name = JsonDataLoader.ReadRequiredString(respecObject, "name", location);
        string desc = JsonDataLoader.ReadRequiredString(respecObject, "desc", location);
        var effects = ReadEffectsArray(respecObject, "effects", location, kungFuId, allowedOps);
        return new RespecTraitDefinition(minLevelRequired, traitId, name, desc, effects);
    }

    private static JsonDocument ParseDocument(string json)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            string location = exception.LineNumber is long lineNumber
                ? $"$json(line {lineNumber + 1}, byte {exception.BytePositionInLine})"
                : "$json";
            throw new DataValidationException(location, "Invalid kungfu JSON.", exception);
        }
    }

    private static DataValidationException Invalid(string location, string reason) => new(location, reason);
}
