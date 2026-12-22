using System.Collections.ObjectModel;

namespace WenJianLu.Core.Encounters;

public sealed class EncounterCatalog
{
    public EncounterCatalog(IReadOnlyDictionary<string, EncounterDefinition> encountersById)
    {
        ArgumentNullException.ThrowIfNull(encountersById);
        EncountersById = new ReadOnlyDictionary<string, EncounterDefinition>(
            new Dictionary<string, EncounterDefinition>(encountersById, StringComparer.Ordinal));
    }

    public IReadOnlyDictionary<string, EncounterDefinition> EncountersById { get; }
}

public sealed record EncounterDefinition(
    string Id,
    int Act,
    string Title,
    string NormalText,
    string CorruptedText,
    IReadOnlyList<EncounterOptionDefinition> Options,
    string? SpecialTag = null);

public sealed record EncounterOptionDefinition(
    string Id,
    string Label,
    string Condition,
    EncounterOutcomeDefinition Outcome);

public sealed record EncounterOutcomeDefinition(
    string ResultText,
    int HpDelta = 0,
    int MaxHpDelta = 0,
    int SilverDelta = 0,
    int InsightDelta = 0,
    int CombatInsightDelta = 0,
    string? AddStoryFlag = null,
    string? InjectCardId = null,
    string? GrantRandomRareCardArchetype = null,
    bool GrantSecondRandomRareCard = false,
    bool GrantRandomUltimate = false,
    bool RemoveBasicCard = false,
    bool EquipRandomMainKungFu = false,
    bool EquipRandomSubKungFu = false,
    int AddBreakthroughProgressPercent = 0,
    string? TriggerAmbushEnemyId = null);

public sealed record EncounterResolutionResult(
    string EncounterId,
    string OptionId,
    string ResultText,
    string? AmbushEnemyId);
