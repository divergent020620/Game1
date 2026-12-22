namespace WenJianLu.Core.Actions;

public interface ICombatAction
{
    void Execute(CombatActionContext context);
}

public sealed record QueuedAction(ICombatAction Action, int TriggerDepth, string SourceAction);
