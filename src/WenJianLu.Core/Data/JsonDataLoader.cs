using System.Text.Json;

namespace WenJianLu.Core.Data;

public static class JsonDataLoader
{
    /// <summary>Maximum nesting depth of compound effect lists (root effect list counts as depth 1).</summary>
    public const int MaxEffectNestingDepth = 8;

    /// <summary>Operation codes accepted by the card loader: Sprint 1+2 core ops plus the Sprint 3 additions.</summary>
    public static IReadOnlySet<string> DefaultAllowedOps { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        // Sprint 1 + 2 core operations
        "DEAL_DAMAGE",
        "GAIN_BLOCK",
        "DRAW_CARDS",
        "BREAK_POSTURE",
        "GAIN_RESOURCE",
        "CONSUME_RESOURCE_DAMAGE",
        "APPLY_PARRY",
        "MODIFY_INSIGHT",
        "INJECT_CARD",
        "BURN_POLLUTION",
        "LOSE_HP",
        "APPLY_STATUS",
        "CONDITIONAL",
        "BRANCH_DAMAGE",
        // Sprint 3 additions (debt ledger, qi/heal, cost/pull/discard, powers, ledger grudges, mass block break)
        "APPLY_DEBT",
        "DOUBLE_DEBT",
        "CONSUME_DEBT_DAMAGE",
        "HEAL",
        "GAIN_QI",
        "MODIFY_NEXT_CARD_COST",
        "PULL_CARD",
        "DISCARD_CARDS",
        "CLEANSE_SELF_DEBUFF",
        "REGISTER_POWER",
        "GRANT_LEDGER_GRUDGE",
        "BREAK_ALL_BLOCK"
    };

    /// <summary>Cards may only carry negative magnitudes on these ops that deliberately lower a value.</summary>
    private static readonly IReadOnlySet<string> CardOpsAllowingNegativeMagnitude = new HashSet<string>(StringComparer.Ordinal)
    {
        "MODIFY_INSIGHT",
        "MODIFY_NEXT_CARD_COST"
    };

    private static readonly IReadOnlySet<string> AllowedParryStyles = new HashSet<string>(StringComparer.Ordinal)
    {
        "SOFT",
        "HARD"
    };

    public static CardCatalog LoadCardsFromJson(string json, IReadOnlySet<string>? allowedOps = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        var effectiveAllowedOps = allowedOps ?? DefaultAllowedOps;

        using var document = ParseDocument(json, "cards");
        var root = RequireObject(document.RootElement, "$root");
        ReadRequiredString(root, "$schema", "$root");
        var cardElements = ReadRequiredArray(root, "cards", "$root");
        var cardsById = new Dictionary<string, CardDefinition>(StringComparer.Ordinal);
        int index = 0;

        foreach (var cardElement in cardElements.EnumerateArray())
        {
            string itemPath = $"cards[{index}]";
            var cardObject = RequireObject(cardElement, itemPath);
            string id = ReadRequiredString(cardObject, "id", itemPath);
            string cardPath = $"{itemPath}(id='{id}')";

            if (cardsById.ContainsKey(id))
            {
                throw Invalid($"{itemPath}.id", $"Duplicate card ID '{id}'.");
            }

            string archetype = ReadRequiredString(cardObject, "archetype", cardPath);
            string rarity = ReadRequiredString(cardObject, "rarity", cardPath);
            string cardType = ReadRequiredString(cardObject, "cardType", cardPath);
            string comboRole = ReadRequiredString(cardObject, "comboRole", cardPath);
            string parryStyle = ReadRequiredString(cardObject, "parryStyle", cardPath);
            bool canSlotAsUltimate = ReadRequiredBoolean(cardObject, "canSlotAsUltimate", cardPath);
            string corruptionBehavior = ReadRequiredString(cardObject, "corruptionBehavior", cardPath);
            bool isPollution = ReadOptionalBoolean(cardObject, "isPollution", cardPath, false);
            bool unplayable = ReadOptionalBoolean(cardObject, "unplayable", cardPath, false);
            bool exhaustOnPlay = ReadOptionalBoolean(cardObject, "exhaustOnPlay", cardPath, false);
            bool retainInHand = ReadOptionalBoolean(cardObject, "retainInHand", cardPath, false);
            var normalStateElement = ReadRequiredProperty(cardObject, "normalState", cardPath);
            var normalState = ReadCardState(normalStateElement, $"{cardPath}.normalState", id, effectiveAllowedOps, unplayable);
            CardStateDefinition? altState = null;

            if (cardObject.TryGetProperty("altState", out var altStateElement) && altStateElement.ValueKind != JsonValueKind.Null)
            {
                altState = ReadCardState(altStateElement, $"{cardPath}.altState", id, effectiveAllowedOps, unplayable);
            }

            cardsById.Add(id, new CardDefinition(
                id,
                archetype,
                rarity,
                cardType,
                comboRole,
                parryStyle,
                canSlotAsUltimate,
                corruptionBehavior,
                normalState,
                altState,
                isPollution,
                unplayable,
                exhaustOnPlay,
                retainInHand));
            index++;
        }

        var starterDeckCardIds = new List<string>();
        if (root.TryGetProperty("starterDeck", out var starterDeckProperty) && starterDeckProperty.ValueKind != JsonValueKind.Null)
        {
            if (starterDeckProperty.ValueKind != JsonValueKind.Array)
            {
                throw Invalid("$root.starterDeck", "Expected a JSON array.");
            }

            int starterIndex = 0;
            foreach (var starterElement in starterDeckProperty.EnumerateArray())
            {
                string location = $"starterDeck[{starterIndex}]";
                string cardId = ReadStringValue(starterElement, location);
                if (!cardsById.ContainsKey(cardId))
                {
                    throw Invalid(location, $"Starter deck references unknown card ID '{cardId}'.");
                }

                starterDeckCardIds.Add(cardId);
                starterIndex++;
            }
        }

        return new CardCatalog(cardsById, starterDeckCardIds);
    }

    public static CardCatalog LoadCardsFromFile(string path, IReadOnlySet<string>? allowedOps = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return LoadCardsFromJson(File.ReadAllText(path), allowedOps);
    }

    /// <summary>
    /// Merges several card catalogs into one unified catalog. Card IDs already contributed by an earlier
    /// catalog win over later duplicates (first-come-first-served), and starter deck lists are concatenated
    /// in catalog order.
    /// </summary>
    public static CardCatalog MergeCardCatalogs(params CardCatalog[] catalogs)
    {
        ArgumentNullException.ThrowIfNull(catalogs);

        var cardsById = new Dictionary<string, CardDefinition>(StringComparer.Ordinal);
        var starterDeckCardIds = new List<string>();
        for (int index = 0; index < catalogs.Length; index++)
        {
            var catalog = catalogs[index]
                ?? throw new ArgumentException($"Catalog at index {index} must not be null.", nameof(catalogs));

            foreach (var pair in catalog.CardsById)
            {
                if (!cardsById.ContainsKey(pair.Key))
                {
                    cardsById.Add(pair.Key, pair.Value);
                }
            }

            starterDeckCardIds.AddRange(catalog.StarterDeckCardIds);
        }

        return new CardCatalog(cardsById, starterDeckCardIds);
    }

    public static EnemyCatalog LoadEnemiesFromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        using var document = ParseDocument(json, "enemies");
        var root = RequireObject(document.RootElement, "$root");
        ReadRequiredString(root, "$schema", "$root");
        var enemyElements = ReadRequiredArray(root, "enemies", "$root");
        var enemiesById = new Dictionary<string, EnemyDefinition>(StringComparer.Ordinal);
        int enemyIndex = 0;

        foreach (var enemyElement in enemyElements.EnumerateArray())
        {
            string itemPath = $"enemies[{enemyIndex}]";
            var enemyObject = RequireObject(enemyElement, itemPath);
            string id = ReadRequiredString(enemyObject, "id", itemPath);
            string enemyPath = $"{itemPath}(id='{id}')";

            if (enemiesById.ContainsKey(id))
            {
                throw Invalid($"{itemPath}.id", $"Duplicate enemy ID '{id}'.");
            }

            int act = ReadRequiredInt32(enemyObject, "act", enemyPath);
            if (act < 1)
            {
                throw Invalid($"{enemyPath}.act", "Act must be greater than zero.");
            }

            string role = ReadRequiredString(enemyObject, "role", enemyPath);
            int baseMaxHp = ReadRequiredInt32(enemyObject, "baseMaxHp", enemyPath);
            if (baseMaxHp <= 0)
            {
                throw Invalid($"{enemyPath}.baseMaxHp", "Enemy maximum health must be greater than zero.");
            }

            int baseMaxPosture = ReadRequiredInt32(enemyObject, "baseMaxPosture", enemyPath);
            if (baseMaxPosture <= 0)
            {
                throw Invalid($"{enemyPath}.baseMaxPosture", "Enemy maximum posture must be greater than zero.");
            }

            int? corruptedMaxPosture = ReadOptionalNullableInt32(enemyObject, "corruptedMaxPosture", enemyPath);
            if (corruptedMaxPosture is < 1)
            {
                throw Invalid($"{enemyPath}.corruptedMaxPosture", "Corrupted maximum posture must be at least 1.");
            }

            int baseBoneArmor = ReadOptionalInt32(enemyObject, "baseBoneArmor", enemyPath, 0);
            if (baseBoneArmor < 0)
            {
                throw Invalid($"{enemyPath}.baseBoneArmor", "Enemy bone armor cannot be negative.");
            }

            int onStaggerBreakSelfDamage = ReadOptionalInt32(enemyObject, "onStaggerBreakSelfDamage", enemyPath, 0);
            if (onStaggerBreakSelfDamage < 0)
            {
                throw Invalid($"{enemyPath}.onStaggerBreakSelfDamage", "Enemy stagger-break self damage cannot be negative.");
            }

            string? onFastHitInjectCardId = ReadOptionalString(enemyObject, "onFastHitInjectCardId", enemyPath);
            string? specialPassiveId = ReadOptionalString(enemyObject, "specialPassiveId", enemyPath);
            int startBlock = ReadOptionalInt32(enemyObject, "startBlock", enemyPath, 0);
            if (startBlock < 0)
            {
                throw Invalid($"{enemyPath}.startBlock", "Enemy start block cannot be negative.");
            }
            int baseThorns = ReadOptionalInt32(enemyObject, "baseThorns", enemyPath, 0);
            if (baseThorns < 0)
            {
                throw Invalid($"{enemyPath}.baseThorns", "Enemy base thorns cannot be negative.");
            }

            string normalName = ReadRequiredString(enemyObject, "normalName", enemyPath);
            string corruptedName = ReadRequiredString(enemyObject, "corruptedName", enemyPath);

            IReadOnlyList<EnemyPhaseDefinition>? phases = null;
            if (enemyObject.TryGetProperty("phases", out var phasesElement) && phasesElement.ValueKind != JsonValueKind.Null)
            {
                if (phasesElement.ValueKind != JsonValueKind.Array || phasesElement.GetArrayLength() == 0)
                {
                    throw Invalid($"{enemyPath}.phases", "Enemy phases must be a non-empty JSON array.");
                }

                var phaseList = new List<EnemyPhaseDefinition>(phasesElement.GetArrayLength());
                int phaseIndex = 0;
                foreach (var phaseElement in phasesElement.EnumerateArray())
                {
                    string phasePath = $"{enemyPath}.phases[{phaseIndex}]";
                    var phaseObj = RequireObject(phaseElement, phasePath);
                    string phaseId = ReadRequiredString(phaseObj, "phaseId", phasePath);
                    double? threshold = null;
                    if (phaseObj.TryGetProperty("nextPhaseThresholdHpRatio", out var thrEl) && thrEl.ValueKind != JsonValueKind.Null)
                    {
                        if (thrEl.ValueKind != JsonValueKind.Number || !thrEl.TryGetDouble(out double thrVal) || thrVal <= 0.0 || thrVal >= 1.0)
                        {
                            throw Invalid($"{phasePath}.nextPhaseThresholdHpRatio", "Threshold HP ratio must be between 0 and 1 (exclusive).");
                        }
                        threshold = thrVal;
                    }

                    EnemyLoopActionDefinition? transitionAction = null;
                    if (phaseObj.TryGetProperty("transitionAction", out var transEl) && transEl.ValueKind != JsonValueKind.Null)
                    {
                        transitionAction = ReadEnemyLoopAction(transEl, $"{phasePath}.transitionAction", allowDefaultStep: true);
                    }

                    var phaseLoopElements = ReadRequiredArray(phaseObj, "loopActions", phasePath);
                    if (phaseLoopElements.GetArrayLength() == 0)
                    {
                        throw Invalid($"{phasePath}.loopActions", "Phase loopActions must contain at least one action.");
                    }
                    var phaseLoops = ReadEnemyLoopActionList(phaseLoopElements, $"{phasePath}.loopActions");
                    phaseList.Add(new EnemyPhaseDefinition(phaseId, threshold, transitionAction, phaseLoops));
                    phaseIndex++;
                }
                phases = phaseList.AsReadOnly();
            }

            IReadOnlyList<EnemyLoopActionDefinition> loopActions;
            if (enemyObject.TryGetProperty("loopActions", out var loopElements) && loopElements.ValueKind != JsonValueKind.Null)
            {
                if (loopElements.ValueKind != JsonValueKind.Array || loopElements.GetArrayLength() == 0)
                {
                    throw Invalid($"{enemyPath}.loopActions", "Enemy intent loop must contain at least one action.");
                }
                loopActions = ReadEnemyLoopActionList(loopElements, $"{enemyPath}.loopActions");
            }
            else if (phases is { Count: > 0 })
            {
                loopActions = phases[0].LoopActions;
            }
            else
            {
                throw Invalid($"{enemyPath}.loopActions", "Required field is missing.");
            }

            enemiesById.Add(id, new EnemyDefinition(
                id,
                act,
                role,
                baseMaxHp,
                baseMaxPosture,
                normalName,
                corruptedName,
                loopActions,
                corruptedMaxPosture,
                baseBoneArmor,
                onStaggerBreakSelfDamage,
                onFastHitInjectCardId,
                phases,
                specialPassiveId,
                startBlock,
                baseThorns));
            enemyIndex++;
        }

        return new EnemyCatalog(enemiesById);
    }

    public static EnemyCatalog LoadEnemiesFromFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return LoadEnemiesFromJson(File.ReadAllText(path));
    }

    private static CardStateDefinition ReadCardState(
        JsonElement stateElement,
        string location,
        string cardId,
        IReadOnlySet<string> allowedOps,
        bool allowEmptyEffects)
    {
        var stateObject = RequireObject(stateElement, location);
        string name = ReadRequiredString(stateObject, "name", location);
        string flavorText = ReadRequiredString(stateObject, "flavorText", location);
        string artOverlayId = ReadRequiredString(stateObject, "artOverlayId", location);
        int cost = ReadRequiredInt32(stateObject, "cost", location);
        if (cost < 0)
        {
            throw Invalid($"{location}.cost", $"Card '{cardId}' cannot have a negative cost.");
        }

        var effectElements = ReadRequiredArray(stateObject, "effects", location);
        if (effectElements.GetArrayLength() == 0 && !allowEmptyEffects)
        {
            throw Invalid($"{location}.effects", $"Card '{cardId}' must have at least one effect.");
        }

        var effects = ReadEffectList(effectElements, $"{location}.effects", cardId, allowedOps, depth: 1);
        return new CardStateDefinition(name, flavorText, artOverlayId, cost, effects);
    }

    /// <summary>
    /// Parses one effect entry using the card schema rules. Shared by the card loader and the kungfu loader;
    /// <paramref name="ownerKind"/> only changes the wording of validation messages.
    /// </summary>
    internal static CardEffectDefinition ReadEffectForOwner(
        JsonElement effectElement,
        string effectPath,
        string ownerId,
        IReadOnlySet<string> allowedOps,
        int depth,
        string ownerKind)
    {
        return ReadEffect(effectElement, effectPath, ownerId, allowedOps, depth, ownerKind);
    }

    private static IReadOnlyList<CardEffectDefinition> ReadEffectList(
        JsonElement effectElements,
        string location,
        string cardId,
        IReadOnlySet<string> allowedOps,
        int depth,
        string ownerKind = "Card")
    {
        if (depth > MaxEffectNestingDepth)
        {
            throw Invalid(location, $"{ownerKind} '{cardId}' effect nesting exceeds maximum depth of {MaxEffectNestingDepth}.");
        }

        var effects = new List<CardEffectDefinition>(effectElements.GetArrayLength());
        int effectIndex = 0;
        foreach (var effectElement in effectElements.EnumerateArray())
        {
            string effectPath = $"{location}[{effectIndex}]";
            effects.Add(ReadEffect(effectElement, effectPath, cardId, allowedOps, depth, ownerKind));
            effectIndex++;
        }

        return Array.AsReadOnly(effects.ToArray());
    }

    private static CardEffectDefinition ReadEffect(
        JsonElement effectElement,
        string effectPath,
        string cardId,
        IReadOnlySet<string> allowedOps,
        int depth,
        string ownerKind)
    {
        var effectObject = RequireObject(effectElement, effectPath);
        string op = ReadRequiredString(effectObject, "op", effectPath);
        if (!allowedOps.Contains(op))
        {
            throw Invalid($"{effectPath}.op", $"{ownerKind} '{cardId}' uses unknown operation '{op}'.");
        }

        string target = ReadRequiredString(effectObject, "target", effectPath);
        int baseValue = ReadRequiredInt32(effectObject, "base", effectPath);
        int upgradedValue = ReadRequiredInt32(effectObject, "upgraded", effectPath);

        // Card magnitudes are non-negative except for the two ops whose whole point is lowering a value.
        // Kungfu passive modifiers (e.g. MODIFY_MAX_HP -6) may legitimately carry negative deltas.
        if (ownerKind == "Card"
            && !CardOpsAllowingNegativeMagnitude.Contains(op)
            && (baseValue < 0 || upgradedValue < 0))
        {
            throw Invalid(
                upgradedValue < 0 ? $"{effectPath}.upgraded" : $"{effectPath}.base",
                $"Card '{cardId}' operation '{op}' cannot use negative base/upgraded values.");
        }

        int hits = ReadOptionalInt32(effectObject, "hits", effectPath, 1);
        if (hits < 1)
        {
            throw Invalid($"{effectPath}.hits", $"{ownerKind} '{cardId}' effect hits must be at least 1.");
        }

        bool ignoreBlock = ReadOptionalBoolean(effectObject, "ignoreBlock", effectPath, false);
        bool ignoreBoneArmor = ReadOptionalBoolean(effectObject, "ignoreBoneArmor", effectPath, false);
        string? condition = ReadOptionalString(effectObject, "condition", effectPath);
        var then = ReadOptionalNestedEffects(effectObject, "then", effectPath, cardId, allowedOps, depth, ownerKind);
        var ifTrue = ReadOptionalNestedEffects(effectObject, "ifTrue", effectPath, cardId, allowedOps, depth, ownerKind);
        var ifFalse = ReadOptionalNestedEffects(effectObject, "ifFalse", effectPath, cardId, allowedOps, depth, ownerKind);
        string? resource = ReadOptionalString(effectObject, "resource", effectPath);
        int perStackBonus = ReadOptionalInt32(effectObject, "perStackBonus", effectPath, 0);
        if (perStackBonus < 0)
        {
            throw Invalid($"{effectPath}.perStackBonus", $"{ownerKind} '{cardId}' per-stack bonus cannot be negative.");
        }

        int perStackUpgradedBonus = ReadOptionalInt32(effectObject, "perStackUpgradedBonus", effectPath, 0);
        if (perStackUpgradedBonus < 0)
        {
            throw Invalid($"{effectPath}.perStackUpgradedBonus", $"{ownerKind} '{cardId}' upgraded per-stack bonus cannot be negative.");
        }

        string? status = ReadOptionalString(effectObject, "status", effectPath);
        string? referencedCardId = ReadOptionalString(effectObject, "cardId", effectPath);
        string? zone = ReadOptionalString(effectObject, "zone", effectPath);
        int count = ReadOptionalInt32(effectObject, "count", effectPath, 0);
        if (count < 0)
        {
            throw Invalid($"{effectPath}.count", $"{ownerKind} '{cardId}' effect count cannot be negative.");
        }

        var cardFilter = ReadOptionalStringArray(effectObject, "cardFilter", effectPath);
        string? parryStyle = ReadOptionalString(effectObject, "parryStyle", effectPath);
        if (parryStyle is not null && !AllowedParryStyles.Contains(parryStyle))
        {
            throw Invalid($"{effectPath}.parryStyle", $"{ownerKind} '{cardId}' effect parryStyle '{parryStyle}' must be SOFT or HARD.");
        }

        int counterReflectPercent = ReadOptionalInt32(effectObject, "counterReflectPercent", effectPath, 0);
        if (counterReflectPercent is < 0 or > 100)
        {
            throw Invalid($"{effectPath}.counterReflectPercent", $"{ownerKind} '{cardId}' counterReflectPercent must be between 0 and 100.");
        }

        var parryCounterEffects = ReadOptionalNestedEffects(effectObject, "parryCounterEffects", effectPath, cardId, allowedOps, depth, ownerKind);

        // Sprint 3 optional fields; every one defaults to the Sprint 1/2 behaviour.
        string? scaleBy = ReadOptionalString(effectObject, "scaleBy", effectPath);
        int scaleFactor = ReadOptionalInt32(effectObject, "scaleFactor", effectPath, 0);
        int scaleUpgradedFactor = ReadOptionalInt32(effectObject, "scaleUpgradedFactor", effectPath, 0);

        int ratioPercent = ReadOptionalInt32(effectObject, "ratioPercent", effectPath, 100);
        if (ratioPercent is < 0 or > 100)
        {
            throw Invalid($"{effectPath}.ratioPercent", $"{ownerKind} '{cardId}' ratioPercent must be between 0 and 100.");
        }

        int healPerStack = ReadOptionalInt32(effectObject, "healPerStack", effectPath, 0);
        if (healPerStack < 0)
        {
            throw Invalid($"{effectPath}.healPerStack", $"{ownerKind} '{cardId}' healPerStack cannot be negative.");
        }

        int postureBreakPerStacks = ReadOptionalInt32(effectObject, "postureBreakPerStacks", effectPath, 0);
        if (postureBreakPerStacks == 0)
        {
            postureBreakPerStacks = ReadOptionalInt32(effectObject, "breakPostureEvery", effectPath, 0);
        }
        if (postureBreakPerStacks == 0)
        {
            postureBreakPerStacks = ReadOptionalInt32(effectObject, "breakPosturePerStack", effectPath, 0);
        }
        if (postureBreakPerStacks < 0)
        {
            throw Invalid($"{effectPath}.postureBreakPerStacks", $"{ownerKind} '{cardId}' postureBreakPerStacks cannot be negative.");
        }

        int qiPerStacks = ReadOptionalInt32(effectObject, "qiPerStacks", effectPath, 0);
        if (qiPerStacks == 0)
        {
            qiPerStacks = ReadOptionalInt32(effectObject, "gainQiEvery", effectPath, 0);
        }
        if (qiPerStacks < 0)
        {
            throw Invalid($"{effectPath}.qiPerStacks", $"{ownerKind} '{cardId}' qiPerStacks cannot be negative.");
        }

        string? powerId = ReadOptionalString(effectObject, "powerId", effectPath);
        int costDelta = ReadOptionalInt32(effectObject, "costDelta", effectPath, 0);
        if (costDelta == 0)
        {
            int costReduction = ReadOptionalInt32(effectObject, "costReduction", effectPath, 0);
            if (costReduction > 0)
            {
                costDelta = -costReduction;
            }
        }

        string? filterTag = ReadOptionalString(effectObject, "filterTag", effectPath)
            ?? ReadOptionalString(effectObject, "tag", effectPath)
            ?? ReadOptionalString(effectObject, "comboRoleFilter", effectPath)
            ?? ReadOptionalString(effectObject, "cardTypeFilter", effectPath);
        bool includeBoneArmor = ReadOptionalBoolean(effectObject, "includeBoneArmor", effectPath, false)
            || ReadOptionalBoolean(effectObject, "removeBoneArmor", effectPath, false);
        int maxTriggersPerCombat = ReadOptionalInt32(effectObject, "maxTriggersPerCombat", effectPath, 0);
        if (maxTriggersPerCombat < 0)
        {
            throw Invalid($"{effectPath}.maxTriggersPerCombat", $"{ownerKind} '{cardId}' maxTriggersPerCombat cannot be negative.");
        }

        ValidateCompoundOperation(op, effectPath, cardId, ownerKind, condition, then, ifTrue, ifFalse, resource, status, referencedCardId, cardFilter, powerId);

        return new CardEffectDefinition(
            op,
            target,
            baseValue,
            upgradedValue,
            hits,
            ignoreBlock,
            ignoreBoneArmor,
            condition,
            then,
            ifTrue,
            ifFalse,
            resource,
            perStackBonus,
            perStackUpgradedBonus,
            status,
            referencedCardId,
            zone,
            count,
            cardFilter,
            parryStyle,
            counterReflectPercent,
            parryCounterEffects,
            scaleBy,
            scaleFactor,
            scaleUpgradedFactor,
            ratioPercent,
            healPerStack,
            postureBreakPerStacks,
            qiPerStacks,
            powerId,
            costDelta,
            filterTag,
            includeBoneArmor,
            maxTriggersPerCombat);
    }

    private static void ValidateCompoundOperation(
        string op,
        string effectPath,
        string cardId,
        string ownerKind,
        string? condition,
        IReadOnlyList<CardEffectDefinition>? then,
        IReadOnlyList<CardEffectDefinition>? ifTrue,
        IReadOnlyList<CardEffectDefinition>? ifFalse,
        string? resource,
        string? status,
        string? referencedCardId,
        IReadOnlyList<string>? cardFilter,
        string? powerId)
    {
        switch (op)
        {
            case "CONDITIONAL":
                if (string.IsNullOrEmpty(condition))
                {
                    throw Invalid($"{effectPath}.condition", $"{ownerKind} '{cardId}' operation 'CONDITIONAL' requires a non-empty condition.");
                }

                if (then is null)
                {
                    throw Invalid($"{effectPath}.then", $"{ownerKind} '{cardId}' operation 'CONDITIONAL' requires a non-empty then list.");
                }

                break;
            case "BRANCH_DAMAGE":
                if (string.IsNullOrEmpty(condition))
                {
                    throw Invalid($"{effectPath}.condition", $"{ownerKind} '{cardId}' operation 'BRANCH_DAMAGE' requires a non-empty condition.");
                }

                if (ifTrue is null)
                {
                    throw Invalid($"{effectPath}.ifTrue", $"{ownerKind} '{cardId}' operation 'BRANCH_DAMAGE' requires a non-empty ifTrue list.");
                }

                if (ifFalse is null)
                {
                    throw Invalid($"{effectPath}.ifFalse", $"{ownerKind} '{cardId}' operation 'BRANCH_DAMAGE' requires a non-empty ifFalse list.");
                }

                break;
            case "INJECT_CARD":
                if (string.IsNullOrEmpty(referencedCardId))
                {
                    throw Invalid($"{effectPath}.cardId", $"{ownerKind} '{cardId}' operation 'INJECT_CARD' requires a non-empty cardId.");
                }

                break;
            case "BURN_POLLUTION":
                if (string.IsNullOrEmpty(referencedCardId) && (cardFilter is null || cardFilter.Count == 0))
                {
                    throw Invalid($"{effectPath}.cardFilter", $"{ownerKind} '{cardId}' operation 'BURN_POLLUTION' requires cardId or a non-empty cardFilter.");
                }

                break;
            case "GAIN_RESOURCE":
            case "CONSUME_RESOURCE_DAMAGE":
                if (string.IsNullOrEmpty(resource))
                {
                    throw Invalid($"{effectPath}.resource", $"{ownerKind} '{cardId}' operation '{op}' requires a non-empty resource.");
                }

                break;
            case "APPLY_STATUS":
                if (string.IsNullOrEmpty(status))
                {
                    throw Invalid($"{effectPath}.status", $"{ownerKind} '{cardId}' operation 'APPLY_STATUS' requires a non-empty status.");
                }

                break;
            case "REGISTER_POWER":
                if (string.IsNullOrEmpty(powerId))
                {
                    throw Invalid($"{effectPath}.powerId", $"{ownerKind} '{cardId}' operation 'REGISTER_POWER' requires a non-empty powerId.");
                }

                break;
            case "DISCARD_CARDS":
                // Optional 'then' follow-up is already recursively parsed and validated by ReadEffect,
                // so unknown ops inside it fail with the nested path.
                break;
        }
    }

    private static IReadOnlyList<CardEffectDefinition>? ReadOptionalNestedEffects(
        JsonElement element,
        string propertyName,
        string location,
        string cardId,
        IReadOnlySet<string> allowedOps,
        int depth,
        string ownerKind)
    {
        if (!element.TryGetProperty(propertyName, out var property) || property.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        string nestedLocation = $"{location}.{propertyName}";
        if (property.ValueKind != JsonValueKind.Array)
        {
            throw Invalid(nestedLocation, "Expected a JSON array.");
        }

        if (property.GetArrayLength() == 0)
        {
            throw Invalid(nestedLocation, $"{ownerKind} '{cardId}' nested effect list must contain at least one effect.");
        }

        return ReadEffectList(property, nestedLocation, cardId, allowedOps, depth + 1, ownerKind);
    }

    private static IReadOnlyList<EnemyLoopActionDefinition> ReadEnemyLoopActionList(JsonElement loopElements, string location)
    {
        var loopActions = new List<EnemyLoopActionDefinition>();
        var steps = new HashSet<int>();
        int actionIndex = 0;
        foreach (var loopElement in loopElements.EnumerateArray())
        {
            string actionPath = $"{location}[{actionIndex}]";
            var action = ReadEnemyLoopAction(loopElement, actionPath, allowDefaultStep: false);
            if (!steps.Add(action.Step))
            {
                throw Invalid($"{actionPath}.step", $"Duplicate loop action step '{action.Step}'.");
            }
            loopActions.Add(action);
            actionIndex++;
        }
        return loopActions;
    }

    private static EnemyLoopActionDefinition ReadEnemyLoopAction(JsonElement loopElement, string actionPath, bool allowDefaultStep)
    {
        var actionObject = RequireObject(loopElement, actionPath);
        int step = allowDefaultStep
            ? ReadOptionalInt32(actionObject, "step", actionPath, 0)
            : ReadRequiredInt32(actionObject, "step", actionPath);
        if (step < 0)
        {
            throw Invalid($"{actionPath}.step", "Loop action step cannot be negative.");
        }

        var normalElement = ReadRequiredProperty(actionObject, "normal", actionPath);
        var normal = ReadEnemyIntent(normalElement, $"{actionPath}.normal");
        EnemyIntentDefinition? corrupted = null;
        if (actionObject.TryGetProperty("corrupted", out var corruptedElement) && corruptedElement.ValueKind != JsonValueKind.Null)
        {
            corrupted = ReadEnemyIntent(corruptedElement, $"{actionPath}.corrupted");
        }

        return new EnemyLoopActionDefinition(step, normal, corrupted);
    }

    private static EnemyIntentDefinition ReadEnemyIntent(JsonElement intentElement, string location)
    {
        var intentObject = RequireObject(intentElement, location);
        string name = ReadRequiredString(intentObject, "name", location);
        string style = ReadRequiredString(intentObject, "style", location);
        int damage = ReadRequiredInt32(intentObject, "damage", location);
        if (damage < 0)
        {
            throw Invalid($"{location}.damage", "Intent damage cannot be negative.");
        }

        int block = ReadRequiredInt32(intentObject, "block", location);
        if (block < 0)
        {
            throw Invalid($"{location}.block", "Intent block cannot be negative.");
        }

        int hits = ReadOptionalInt32(intentObject, "hits", location, 1);
        if (hits < 1)
        {
            throw Invalid($"{location}.hits", "Intent hits must be at least 1.");
        }

        bool pierce = ReadOptionalBoolean(intentObject, "pierce", location, false);
        string? injectCardId = ReadOptionalString(intentObject, "injectCardId", location);
        int injectCount = ReadOptionalInt32(intentObject, "injectCount", location, 0);
        if (injectCount < 0)
        {
            throw Invalid($"{location}.injectCount", "Intent inject count cannot be negative.");
        }

        string? injectZone = ReadOptionalString(intentObject, "injectZone", location);
        int internalInjury = ReadOptionalInt32(intentObject, "internalInjury", location, 0);
        if (internalInjury < 0)
        {
            throw Invalid($"{location}.internalInjury", "Intent internal injury cannot be negative.");
        }

        int selfStrength = ReadOptionalInt32(intentObject, "selfStrength", location, 0);
        bool cleanseDebuffs = ReadOptionalBoolean(intentObject, "cleanseDebuffs", location, false);
        bool resetPosture = ReadOptionalBoolean(intentObject, "resetPosture", location, false);
        int thorns = ReadOptionalInt32(intentObject, "thorns", location, 0);
        string? enableAura = ReadOptionalString(intentObject, "enableAura", location);
        int playerWeakTurns = ReadOptionalInt32(intentObject, "playerWeakTurns", location, 0);
        int playerDrawDelta = ReadOptionalInt32(intentObject, "playerDrawDelta", location, 0);
        int playerInsightDelta = ReadOptionalInt32(intentObject, "playerInsightDelta", location, 0);
        int randomHandCostMod = ReadOptionalInt32(intentObject, "randomHandCostMod", location, 0);
        int allyStrengthBuff = ReadOptionalInt32(intentObject, "allyStrengthBuff", location, 0);
        int allyBlockBuff = ReadOptionalInt32(intentObject, "allyBlockBuff", location, 0);
        bool immuneComboBonus = ReadOptionalBoolean(intentObject, "immuneComboBonus", location, false);
        bool halveSelfInternalInjury = ReadOptionalBoolean(intentObject, "halveSelfInternalInjury", location, false);
        bool discardRandomHandOnHit = ReadOptionalBoolean(intentObject, "discardRandomHandOnHit", location, false);
        bool onNotStaggeredInjectWhisper = ReadOptionalBoolean(intentObject, "onNotStaggeredInjectWhisper", location, false);

        return new EnemyIntentDefinition(
            name, style, damage, block, hits, pierce, injectCardId, injectCount, injectZone, internalInjury,
            selfStrength, cleanseDebuffs, resetPosture, thorns, enableAura, playerWeakTurns, playerDrawDelta,
            playerInsightDelta, randomHandCostMod, allyStrengthBuff, allyBlockBuff, immuneComboBonus,
            halveSelfInternalInjury, discardRandomHandOnHit, onNotStaggeredInjectWhisper);
    }

    private static JsonDocument ParseDocument(string json, string dataKind)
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
            throw new DataValidationException(location, $"Invalid {dataKind} JSON.", exception);
        }
    }

    internal static JsonElement RequireObject(JsonElement element, string location)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw Invalid(location, "Expected a JSON object.");
        }

        return element;
    }

    internal static JsonElement ReadRequiredProperty(JsonElement element, string propertyName, string location)
    {
        if (!element.TryGetProperty(propertyName, out var property))
        {
            throw Invalid($"{location}.{propertyName}", "Required field is missing.");
        }

        return property;
    }

    internal static JsonElement ReadRequiredArray(JsonElement element, string propertyName, string location)
    {
        var property = ReadRequiredProperty(element, propertyName, location);
        if (property.ValueKind != JsonValueKind.Array)
        {
            throw Invalid($"{location}.{propertyName}", "Expected a JSON array.");
        }

        return property;
    }

    internal static string ReadRequiredString(JsonElement element, string propertyName, string location)
    {
        var property = ReadRequiredProperty(element, propertyName, location);
        return ReadStringValue(property, $"{location}.{propertyName}");
    }

    internal static string ReadStringValue(JsonElement element, string location)
    {
        if (element.ValueKind != JsonValueKind.String)
        {
            throw Invalid(location, "Expected a string.");
        }

        string? value = element.GetString();
        if (string.IsNullOrWhiteSpace(value))
        {
            throw Invalid(location, "String value must not be empty.");
        }

        return value;
    }

    internal static string? ReadOptionalString(JsonElement element, string propertyName, string location)
    {
        if (!element.TryGetProperty(propertyName, out var property) || property.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return ReadStringValue(property, $"{location}.{propertyName}");
    }

    internal static int ReadRequiredInt32(JsonElement element, string propertyName, string location)
    {
        var property = ReadRequiredProperty(element, propertyName, location);
        string fieldLocation = $"{location}.{propertyName}";
        if (property.ValueKind != JsonValueKind.Number || !property.TryGetInt32(out int value))
        {
            throw Invalid(fieldLocation, "Expected a 32-bit integer.");
        }

        return value;
    }

    internal static int ReadOptionalInt32(JsonElement element, string propertyName, string location, int defaultValue)
    {
        if (!element.TryGetProperty(propertyName, out var property))
        {
            return defaultValue;
        }

        string fieldLocation = $"{location}.{propertyName}";
        if (property.ValueKind != JsonValueKind.Number || !property.TryGetInt32(out int value))
        {
            throw Invalid(fieldLocation, "Expected a 32-bit integer.");
        }

        return value;
    }

    private static int? ReadOptionalNullableInt32(JsonElement element, string propertyName, string location)
    {
        if (!element.TryGetProperty(propertyName, out var property) || property.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        string fieldLocation = $"{location}.{propertyName}";
        if (property.ValueKind != JsonValueKind.Number || !property.TryGetInt32(out int value))
        {
            throw Invalid(fieldLocation, "Expected a 32-bit integer.");
        }

        return value;
    }

    private static bool ReadRequiredBoolean(JsonElement element, string propertyName, string location)
    {
        var property = ReadRequiredProperty(element, propertyName, location);
        return property.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw Invalid($"{location}.{propertyName}", "Expected a boolean.")
        };
    }

    internal static bool ReadOptionalBoolean(JsonElement element, string propertyName, string location, bool defaultValue)
    {
        if (!element.TryGetProperty(propertyName, out var property))
        {
            return defaultValue;
        }

        return property.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw Invalid($"{location}.{propertyName}", "Expected a boolean.")
        };
    }

    internal static IReadOnlyList<string>? ReadOptionalStringArray(JsonElement element, string propertyName, string location)
    {
        if (!element.TryGetProperty(propertyName, out var property) || property.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        string fieldLocation = $"{location}.{propertyName}";
        if (property.ValueKind != JsonValueKind.Array)
        {
            throw Invalid(fieldLocation, "Expected a JSON array.");
        }

        var values = new List<string>();
        int index = 0;
        foreach (var item in property.EnumerateArray())
        {
            values.Add(ReadStringValue(item, $"{fieldLocation}[{index}]"));
            index++;
        }

        return Array.AsReadOnly(values.ToArray());
    }

    private static DataValidationException Invalid(string location, string reason) => new(location, reason);
}
