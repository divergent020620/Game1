using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace WenJianLu.Core.Persistence;

public sealed class RngStateDto
{
    public string S0 { get; set; } = "0";
    public string S1 { get; set; } = "0";
    public string S2 { get; set; } = "0";
    public string S3 { get; set; } = "0";

    public static RngStateDto FromTuple((ulong S0, ulong S1, ulong S2, ulong S3) state) => new()
    {
        S0 = state.S0.ToString(CultureInfo.InvariantCulture),
        S1 = state.S1.ToString(CultureInfo.InvariantCulture),
        S2 = state.S2.ToString(CultureInfo.InvariantCulture),
        S3 = state.S3.ToString(CultureInfo.InvariantCulture),
    };

    public (ulong S0, ulong S1, ulong S2, ulong S3) ToTuple()
    {
        if (!ulong.TryParse(S0, NumberStyles.None, CultureInfo.InvariantCulture, out ulong s0)
            || !ulong.TryParse(S1, NumberStyles.None, CultureInfo.InvariantCulture, out ulong s1)
            || !ulong.TryParse(S2, NumberStyles.None, CultureInfo.InvariantCulture, out ulong s2)
            || !ulong.TryParse(S3, NumberStyles.None, CultureInfo.InvariantCulture, out ulong s3)
            || (s0 | s1 | s2 | s3) == 0UL)
        {
            throw new InvalidDataException("Invalid serialized RNG state tuple.");
        }

        return (s0, s1, s2, s3);
    }
}

public sealed class KungFuSlotDto
{
    public string Id { get; set; } = string.Empty;
    public int Level { get; set; } = 1;
    public int BreakthroughProgress { get; set; }
}

/// <summary>
/// Node-boundary snapshot DTO for <c>run_state.json</c>.
/// Stores 64-bit seeds and RNG state words as decimal strings and never serializes mid-turn combat action queues.
/// </summary>
public sealed class RunStateSnapshot
{
    public const int CurrentSaveVersion = 1;

    public int SaveVersion { get; set; } = CurrentSaveVersion;
    public string MasterSeed { get; set; } = "0";
    public string Archetype { get; set; } = "QINGCHENG";
    public int Act { get; set; } = 1;
    public string Phase { get; set; } = "MapNavigation";
    public int MaxHp { get; set; } = 60;
    public int CurrentHp { get; set; } = 60;
    public int Silver { get; set; } = 40;
    public int Insight { get; set; }
    public int InsightThreshold { get; set; } = 60;
    public int CombatInsightPoints { get; set; }
    public int PostCombatHeal { get; set; }
    public int InnHealPercent { get; set; } = 30;
    public int MarketCardPrice { get; set; } = 55;
    public int MarketRemoveCost { get; set; } = 60;
    public string? OriginTokenId { get; set; }
    public string? CurrentNodeId { get; set; }
    public List<string> VisitedNodeIds { get; set; } = new();
    public List<string> CompletedEncounterIds { get; set; } = new();
    public List<string> StoryFlags { get; set; } = new();
    public List<string> DeckCardIds { get; set; } = new();
    public List<bool> DeckUpgradedFlags { get; set; } = new();
    public List<string> Potions { get; set; } = new();
    public int MaxPotionSlots { get; set; } = 2;
    public List<string> PendingRewardCardIds { get; set; } = new();
    public int PendingRewardSilver { get; set; }
    public string? PendingRewardPotionId { get; set; }
    public bool RewardSilverClaimed { get; set; }
    public bool RewardPotionClaimed { get; set; }
    public bool RewardCardClaimed { get; set; }
    public List<string> MarketCardIds { get; set; } = new();
    public string? MarketPotionId { get; set; }
    public int MarketRemovalCount { get; set; }
    public int FreeMarketRefreshRemaining { get; set; }
    public bool InnActionUsed { get; set; }
    public bool SubKungFuSlotUnlocked { get; set; } = true;
    public int MaxRespecTraits { get; set; } = 2;
    public bool UltimateSlotUnlocked { get; set; } = true;
    public bool UltimateStartReady { get; set; } = true;
    public int BreakthroughThresholdReductionPercent { get; set; }
    public bool InnMartialFusionUnlocked { get; set; } = true;
    public int FirstTurnExtraDraw { get; set; }
    public int StartingGrudge { get; set; }
    public string? ActiveEncounterId { get; set; }
    public string? LastEncounterResultText { get; set; }
    public bool IsAmbushCombat { get; set; }
    public bool BorrowedToolsActive { get; set; }
    public bool ForceOpeningGatekeeper { get; set; }
    public KungFuSlotDto? MainKungFu { get; set; }
    public KungFuSlotDto? SubKungFu { get; set; }
    public List<string> PermanentTraitIds { get; set; } = new();
    public string? UltimateCardId { get; set; }
    public int CombatCounter { get; set; }
    public RngStateDto MapRngState { get; set; } = new();
    public RngStateDto DeckRngState { get; set; } = new();
    public RngStateDto AiRngState { get; set; } = new();
}

/// <summary>Versioned atomic serializer for node-level <c>run_state.json</c> snapshots.</summary>
public static class RunStateSerializer
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Serialize(RunStateSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ValidateSnapshot(snapshot);
        snapshot.SaveVersion = RunStateSnapshot.CurrentSaveVersion;
        return JsonSerializer.Serialize(snapshot, JsonOptions);
    }

    public static RunStateSnapshot Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidDataException("Run state JSON is empty.");
        }

        using (var doc = JsonDocument.Parse(json))
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException("Run state root must be a JSON object.");
            }

            if (!doc.RootElement.TryGetProperty("saveVersion", out var versionProp)
                || versionProp.ValueKind != JsonValueKind.Number
                || !versionProp.TryGetInt32(out int foundVersion))
            {
                throw new InvalidDataException("Run state is missing integer 'saveVersion'.");
            }

            if (foundVersion > RunStateSnapshot.CurrentSaveVersion)
            {
                throw new SaveVersionTooNewException(foundVersion, RunStateSnapshot.CurrentSaveVersion);
            }

            if (foundVersion <= 0)
            {
                throw new InvalidDataException($"Invalid run state version: {foundVersion}.");
            }
        }

        var snapshot = JsonSerializer.Deserialize<RunStateSnapshot>(json, JsonOptions)
            ?? throw new InvalidDataException("Failed to deserialize RunStateSnapshot.");

        ValidateSnapshot(snapshot);
        return snapshot;
    }

    public static void SaveToFile(string path, RunStateSnapshot snapshot)
    {
        string json = Serialize(snapshot);
        AtomicJsonStorage.SaveAtomic(path, json);
    }

    public static SaveLoadOutcome<RunStateSnapshot> LoadFromFile(string path)
        => AtomicJsonStorage.LoadWithBackupFallback(path, Deserialize);

    private static void ValidateSnapshot(RunStateSnapshot snapshot)
    {
        if (!ulong.TryParse(snapshot.MasterSeed, NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            throw new InvalidDataException($"Invalid masterSeed '{snapshot.MasterSeed}'.");
        }

        if (string.Equals(snapshot.Phase, "InCombat", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("RunStateSnapshot must be captured at node boundaries, never mid-combat.");
        }

        if (snapshot.MaxHp <= 0 || snapshot.CurrentHp < 0 || snapshot.CurrentHp > snapshot.MaxHp)
        {
            throw new InvalidDataException($"Invalid HP range {snapshot.CurrentHp}/{snapshot.MaxHp}.");
        }

        if (snapshot.MapRngState is null || snapshot.DeckRngState is null || snapshot.AiRngState is null)
        {
            throw new InvalidDataException("RunStateSnapshot is missing RNG stream state.");
        }

        _ = snapshot.MapRngState.ToTuple();
        _ = snapshot.DeckRngState.ToTuple();
        _ = snapshot.AiRngState.ToTuple();
    }
}
