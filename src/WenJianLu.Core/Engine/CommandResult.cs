using WenJianLu.Core.Events;

namespace WenJianLu.Core.Engine;

public sealed record CommandResult(bool Accepted, string? RejectionReason, IReadOnlyList<CombatEvent> Events);
