namespace WenJianLu.Core.Events;

/// <summary>Which side of a combat owns an action or turn.</summary>
public enum CombatSide
{
    Player,
    Enemy,
}

/// <summary>Terminal or running state of a combat.</summary>
public enum CombatOutcome
{
    Ongoing,
    Victory,
    Defeat,
}

/// <summary>The five mutually exclusive card zones of a combat.</summary>
public enum CardZone
{
    DrawPile,
    Hand,
    Limbo,
    DiscardPile,
    ExhaustPile,
}

/// <summary>Three-stage combo progression within a single player turn.</summary>
public enum ComboStage
{
    Idle,
    Opened,
    Chained,
    Finished,
}

/// <summary>The combo slot a card occupies: opener, chainer, finisher, or none.</summary>
public enum ComboRole
{
    None,
    Opener,
    Chainer,
    Finisher,
}

/// <summary>Defensive parry style mounted by a player card.</summary>
public enum ParryStyle
{
    None,
    Soft,
    Hard,
}

/// <summary>Enemy attack intent style used by the parry counter-match table.</summary>
public enum IntentStyle
{
    Hard,
    Fast,
    Toxic,
    Buff,
}
