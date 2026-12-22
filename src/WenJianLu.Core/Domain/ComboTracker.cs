using WenJianLu.Core.Data;
using WenJianLu.Core.Events;

namespace WenJianLu.Core.Domain;

/// <summary>Pure prediction of how a card play interacts with the current combo chain.</summary>
public sealed record ComboContext(
    bool IsFirstCardOfTurn,
    ComboRole CardRole,
    bool OpenerTriggered,
    bool ChainerTriggered,
    bool FinisherTriggered,
    ComboStage StageBefore);

/// <summary>Immutable read-only view of the combo tracker exposed to engine snapshots.</summary>
public sealed record ComboSnapshot(
    ComboStage Stage,
    int ChainCount,
    int CardsPlayedThisTurn,
    bool KeepChainOnDefend,
    bool PreserveFirstFinisher,
    bool FirstFinisherPreservedThisTurn);

/// <summary>
/// Three-stage combo state machine (IDLE → OPENED → CHAINED → FINISHED) for a single player turn.
/// Turn start calls <see cref="ResetTurn"/>; the engine predicts with
/// <see cref="EvaluateForPlay"/> before enqueueing actions and commits with
/// <see cref="AdvanceAfterPlay"/> once the card resolves.
/// </summary>
public sealed class ComboTracker
{
    public ComboStage Stage { get; private set; } = ComboStage.Idle;

    public int ChainCount { get; private set; }

    public int CardsPlayedThisTurn { get; private set; }

    public bool KeepChainOnDefend { get; private set; }

    public bool PreserveFirstFinisher { get; private set; }

    public bool FirstFinisherPreservedThisTurn { get; private set; }

    /// <summary>Parses a card's comboRole field; unknown or empty values fall back to <see cref="ComboRole.None"/>.</summary>
    public static ComboRole ParseComboRole(string comboRole)
    {
        if (string.IsNullOrWhiteSpace(comboRole))
        {
            return ComboRole.None;
        }

        return comboRole.Trim().ToUpperInvariant() switch
        {
            "OPENER" => ComboRole.Opener,
            "CHAINER" => ComboRole.Chainer,
            "FINISHER" => ComboRole.Finisher,
            _ => ComboRole.None,
        };
    }

    public void ResetTurn()
    {
        Stage = ComboStage.Idle;
        ChainCount = 0;
        CardsPlayedThisTurn = 0;
        KeepChainOnDefend = false;
        PreserveFirstFinisher = false;
        FirstFinisherPreservedThisTurn = false;
    }

    /// <summary>Predicts combo triggers for playing <paramref name="card"/> next without mutating state.</summary>
    public ComboContext EvaluateForPlay(CardDefinition card)
    {
        ArgumentNullException.ThrowIfNull(card);

        var role = ParseComboRole(card.ComboRole);
        var openerTriggered = role == ComboRole.Opener;
        var chainerTriggered = role == ComboRole.Chainer && Stage is ComboStage.Opened or ComboStage.Chained;
        var finisherTriggered = role == ComboRole.Finisher && Stage == ComboStage.Chained;

        return new ComboContext(
            CardsPlayedThisTurn == 0,
            role,
            openerTriggered,
            chainerTriggered,
            finisherTriggered,
            Stage);
    }

    /// <summary>
    /// Commits a resolved card play and returns the stage transition so the engine can
    /// decide whether to emit <see cref="ComboStateChangedEvent"/>.
    /// </summary>
    public (ComboStage PreviousStage, ComboStage NewStage) AdvanceAfterPlay(CardDefinition card, ComboContext context)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(context);

        var previousStage = Stage;
        CardsPlayedThisTurn++;

        switch (context.CardRole)
        {
            case ComboRole.Opener:
                Stage = ComboStage.Opened;
                ChainCount = 0;
                break;

            case ComboRole.Chainer:
                if (context.ChainerTriggered)
                {
                    Stage = ComboStage.Chained;
                    ChainCount++;
                }
                else
                {
                    Stage = ComboStage.Idle;
                    ChainCount = 0;
                }

                break;

            case ComboRole.Finisher:
                if (context.FinisherTriggered && PreserveFirstFinisher && !FirstFinisherPreservedThisTurn)
                {
                    // Modifier keeps the chain alive for one more finisher in the same turn.
                    Stage = ComboStage.Chained;
                    FirstFinisherPreservedThisTurn = true;
                }
                else
                {
                    Stage = ComboStage.Finished;
                    ChainCount = 0;
                }

                break;

            default:
                if (card.CardType.Equals("PARRY", StringComparison.OrdinalIgnoreCase) && KeepChainOnDefend)
                {
                    // Defensive card leaves both stage and chain count untouched.
                    break;
                }

                Stage = ComboStage.Idle;
                ChainCount = 0;
                break;
        }

        return (previousStage, Stage);
    }

    public void EnableKeepChainOnDefend() => KeepChainOnDefend = true;

    public void EnablePreserveFirstFinisher() => PreserveFirstFinisher = true;

    public ComboSnapshot GetSnapshot() => new(
        Stage,
        ChainCount,
        CardsPlayedThisTurn,
        KeepChainOnDefend,
        PreserveFirstFinisher,
        FirstFinisherPreservedThisTurn);
}
