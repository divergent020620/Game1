using System.Text.Encodings.Web;
using System.Text.Json;
using WenJianLu.Core.Meta;

namespace WenJianLu.Core.Persistence;

/// <summary>Versioned atomic serializer for <c>meta_save.json</c>.</summary>
public static class MetaSaveSerializer
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Serialize(MetaSaveData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        data.SaveVersion = MetaSaveData.CurrentSaveVersion;
        MeridianService.SyncSigilRevealFlags(data);
        return JsonSerializer.Serialize(data, JsonOptions);
    }

    public static MetaSaveData Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidDataException("Meta save JSON is empty.");
        }

        using (var doc = JsonDocument.Parse(json))
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException("Meta save root must be a JSON object.");
            }

            if (!doc.RootElement.TryGetProperty("saveVersion", out var versionProp)
                || versionProp.ValueKind != JsonValueKind.Number
                || !versionProp.TryGetInt32(out int foundVersion))
            {
                throw new InvalidDataException("Meta save is missing integer 'saveVersion'.");
            }

            if (foundVersion > MetaSaveData.CurrentSaveVersion)
            {
                throw new SaveVersionTooNewException(foundVersion, MetaSaveData.CurrentSaveVersion);
            }

            if (foundVersion <= 0)
            {
                throw new InvalidDataException($"Invalid meta save version: {foundVersion}.");
            }
        }

        var data = JsonSerializer.Deserialize<MetaSaveData>(json, JsonOptions)
            ?? throw new InvalidDataException("Failed to deserialize MetaSaveData.");

        ValidateAndNormalize(data);
        return data;
    }

    public static void SaveToFile(string path, MetaSaveData data)
    {
        string json = Serialize(data);
        AtomicJsonStorage.SaveAtomic(path, json);
    }

    public static SaveLoadOutcome<MetaSaveData> LoadFromFile(string path)
        => AtomicJsonStorage.LoadWithBackupFallback(path, Deserialize);

    private static void ValidateAndNormalize(MetaSaveData data)
    {
        data.Currencies ??= new MetaCurrencies();
        if (data.Currencies.CombatInsight < 0 || data.Currencies.MartialScrolls < 0)
        {
            throw new InvalidDataException("Meta currencies cannot be negative.");
        }

        var normalizedMeridians = MetaSaveData.CreateDefaultMeridians();
        if (data.Meridians is not null)
        {
            foreach (var (id, tier) in data.Meridians)
            {
                if (!MeridianService.TryGetDefinition(id, out _))
                {
                    continue;
                }

                if (tier < 0 || tier > 3)
                {
                    throw new InvalidDataException($"Meridian '{id}' tier {tier} is out of valid range 0..3.");
                }

                normalizedMeridians[id] = tier;
            }
        }

        data.Meridians = normalizedMeridians;
        data.SigilReveal ??= new SigilRevealState();
        data.Codex ??= new LibraryCodexState();
        data.Codex.SeenCardIds = new HashSet<string>(data.Codex.SeenCardIds ?? [], StringComparer.Ordinal);
        data.Codex.UnlockedCardIds = new HashSet<string>(data.Codex.UnlockedCardIds ?? [], StringComparer.Ordinal);
        data.Codex.SeenKungFuIds = new HashSet<string>(data.Codex.SeenKungFuIds ?? [], StringComparer.Ordinal);
        data.Codex.UnlockedKungFuIds = new HashSet<string>(data.Codex.UnlockedKungFuIds ?? [], StringComparer.Ordinal);
        data.Codex.UnlockedTokenIds = new HashSet<string>(data.Codex.UnlockedTokenIds ?? [], StringComparer.Ordinal);
        data.ActiveLoadout ??= new ActiveLoadoutConfig();
        data.ActiveLoadout.ReplacedCardIds ??= new List<string>();
        data.NarrativeFlags ??= new MetaNarrativeFlags();
        data.NarrativeFlags.StoryFlags = new HashSet<string>(data.NarrativeFlags.StoryFlags ?? [], StringComparer.Ordinal);

        MeridianService.SyncSigilRevealFlags(data);
    }
}
