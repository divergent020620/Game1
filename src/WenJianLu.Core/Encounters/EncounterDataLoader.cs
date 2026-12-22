using System.Text.Json;
using WenJianLu.Core.Data;

namespace WenJianLu.Core.Encounters;

public static class EncounterDataLoader
{
    public static EncounterCatalog LoadFromFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return LoadFromJson(File.ReadAllText(path));
    }

    public static EncounterCatalog LoadFromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        using var doc = JsonDocument.Parse(json);
        var root = JsonDataLoader.RequireObject(doc.RootElement, "$root");
        JsonDataLoader.ReadRequiredString(root, "$schema", "$root");
        var arr = JsonDataLoader.ReadRequiredArray(root, "encounters", "$root");

        var byId = new Dictionary<string, EncounterDefinition>(StringComparer.Ordinal);
        int idx = 0;
        foreach (var el in arr.EnumerateArray())
        {
            string path = $"encounters[{idx}]";
            var obj = JsonDataLoader.RequireObject(el, path);
            string id = JsonDataLoader.ReadRequiredString(obj, "id", path);
            if (byId.ContainsKey(id))
                throw new DataValidationException($"{path}.id", $"Duplicate encounter ID '{id}'.");

            int act = JsonDataLoader.ReadRequiredInt32(obj, "act", path);
            string title = JsonDataLoader.ReadRequiredString(obj, "title", path);
            string normalText = JsonDataLoader.ReadRequiredString(obj, "normalText", path);
            string corruptedText = JsonDataLoader.ReadRequiredString(obj, "corruptedText", path);
            string? specialTag = JsonDataLoader.ReadOptionalString(obj, "specialTag", path);

            var optArr = JsonDataLoader.ReadRequiredArray(obj, "options", path);
            if (optArr.GetArrayLength() == 0)
                throw new DataValidationException($"{path}.options", $"Encounter '{id}' must have at least one option.");

            var options = new List<EncounterOptionDefinition>(optArr.GetArrayLength());
            int oIdx = 0;
            foreach (var optEl in optArr.EnumerateArray())
            {
                string optPath = $"{path}.options[{oIdx}]";
                var optObj = JsonDataLoader.RequireObject(optEl, optPath);
                string optId = JsonDataLoader.ReadRequiredString(optObj, "id", optPath);
                string label = JsonDataLoader.ReadRequiredString(optObj, "label", optPath);
                string condition = JsonDataLoader.ReadOptionalString(optObj, "condition", optPath) ?? "ALWAYS";

                var outObj = JsonDataLoader.RequireObject(JsonDataLoader.ReadRequiredProperty(optObj, "outcome", optPath), $"{optPath}.outcome");
                string outPath = $"{optPath}.outcome";
                var outcome = new EncounterOutcomeDefinition(
                    ResultText: JsonDataLoader.ReadRequiredString(outObj, "resultText", outPath),
                    HpDelta: JsonDataLoader.ReadOptionalInt32(outObj, "hpDelta", outPath, 0),
                    MaxHpDelta: JsonDataLoader.ReadOptionalInt32(outObj, "maxHpDelta", outPath, 0),
                    SilverDelta: JsonDataLoader.ReadOptionalInt32(outObj, "silverDelta", outPath, 0),
                    InsightDelta: JsonDataLoader.ReadOptionalInt32(outObj, "insightDelta", outPath, 0),
                    CombatInsightDelta: JsonDataLoader.ReadOptionalInt32(outObj, "combatInsightDelta", outPath, 0),
                    AddStoryFlag: JsonDataLoader.ReadOptionalString(outObj, "addStoryFlag", outPath),
                    InjectCardId: JsonDataLoader.ReadOptionalString(outObj, "injectCardId", outPath),
                    GrantRandomRareCardArchetype: JsonDataLoader.ReadOptionalString(outObj, "grantRandomRareCardArchetype", outPath),
                    GrantSecondRandomRareCard: ReadOptionalBool(outObj, "grantSecondRandomRareCard"),
                    GrantRandomUltimate: ReadOptionalBool(outObj, "grantRandomUltimate"),
                    RemoveBasicCard: ReadOptionalBool(outObj, "removeBasicCard"),
                    EquipRandomMainKungFu: ReadOptionalBool(outObj, "equipRandomMainKungFu"),
                    EquipRandomSubKungFu: ReadOptionalBool(outObj, "equipRandomSubKungFu"),
                    AddBreakthroughProgressPercent: JsonDataLoader.ReadOptionalInt32(outObj, "addBreakthroughProgressPercent", outPath, 0),
                    TriggerAmbushEnemyId: JsonDataLoader.ReadOptionalString(outObj, "triggerAmbushEnemyId", outPath));

                options.Add(new EncounterOptionDefinition(optId, label, condition, outcome));
                oIdx++;
            }

            byId.Add(id, new EncounterDefinition(id, act, title, normalText, corruptedText, options.AsReadOnly(), specialTag));
            idx++;
        }

        return new EncounterCatalog(byId);
    }

    private static bool ReadOptionalBool(JsonElement obj, string prop)
        => obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.True;
}
