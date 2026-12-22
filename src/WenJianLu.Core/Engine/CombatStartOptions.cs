namespace WenJianLu.Core.Engine;

/// <summary>
/// Optional combat-start configuration injected from <c>RunController</c> (meridian modifiers,
/// origin token effects, story flags, card upgrade flags, and whisper insight pressure).
/// All fields default to neutral values so legacy <c>StartCombat</c> callers remain 100% compatible.
/// </summary>
public sealed record CombatStartOptions(
    int FirstTurnExtraDraw = 0,
    int StartingGrudge = 0,
    bool UltimateStartReady = true,
    int BreakthroughThresholdReductionPercent = 0,
    string? OriginTokenId = null,
    bool LedgerExtraPostureBreak = false,
    IReadOnlyList<bool>? DeckUpgradedFlags = null,
    bool EnableWhisperInsightPressure = false);
