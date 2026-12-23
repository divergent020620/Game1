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
    ComboStage StageBefore)
{
    /// <summary>True when this play consumed one stack of "next cards count as opener".</summary>
    public bool UsedNextAsOpener { get; init; }

    /// <summary>True when this play consumed one stack of "next cards count as chainer".</summary>
    public bool UsedNextAsChainer { get; init; }
}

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

    /// <summary>Remaining cards this turn that count as satisfying the opener condition (清风拂袖).</summary>
    public int NextCardsAsOpenerCount { get; private set; }

    /// <summary>Remaining cards this turn that count as satisfying the chainer condition (黑雾吐息).</summary>
    public int NextCardsAsChainerCount { get; private set; }

    /// <summary>True once any chainer/finisher combo trigger has fired this turn.</summary>
    public bool AnyComboTriggeredThisTurn { get; private set; }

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
        NextCardsAsOpenerCount = 0;
        NextCardsAsChainerCount = 0;
        AnyComboTriggeredThisTurn = false;
    }

    public void AddNextCardsAsOpener(int count)
    {
        if (count > 0) NextCardsAsOpenerCount = checked(NextCardsAsOpenerCount + count);
    }

    public void AddNextCardsAsChainer(int count)
    {
        if (count > 0) NextCardsAsChainerCount = checked(NextCardsAsChainerCount + count);
    }

    /// <summary>Predicts combo triggers for playing <paramref name="card"/> next without mutating state.</summary>
    public ComboContext EvaluateForPlay(CardDefinition card)
    {
        ArgumentNullException.ThrowIfNull(card);

        var role = ParseComboRole(card.ComboRole);
        bool asOpener = NextCardsAsOpenerCount > 0;
        bool asChainer = NextCardsAsChainerCount > 0;
        var effectiveRole = role;
        if (role == ComboRole.None)
        {
            if (asChainer) effectiveRole = ComboRole.Chainer;
            else if (asOpener) effectiveRole = ComboRole.Opener;
        }

        var openerTriggered = effectiveRole == ComboRole.Opener || asOpener;
        var chainerTriggered = effectiveRole == ComboRole.Chainer
            && (Stage is ComboStage.Opened or ComboStage.Chained || asChainer);
        var finisherTriggered = effectiveRole == ComboRole.Finisher && Stage == ComboStage.Chained;

        return new ComboContext(
            CardsPlayedThisTurn == 0 || asOpener,
            effectiveRole,
            openerTriggered,
            chainerTriggered,
            finisherTriggered,
            Stage)
        {
            UsedNextAsOpener = asOpener,
            UsedNextAsChainer = asChainer,
        };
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
        if (context.ChainerTriggered || context.FinisherTriggered) AnyComboTriggeredThisTurn = true;
        if (context.UsedNextAsOpener && NextCardsAsOpenerCount > 0) NextCardsAsOpenerCount--;
        if (context.UsedNextAsChainer && NextCardsAsChainerCount > 0) NextCardsAsChainerCount--;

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
