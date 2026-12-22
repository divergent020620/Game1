namespace WenJianLu.Core.Domain;

/// <summary>
/// 工钱账本模块：维护「催债怨念」与【核对账目】的债契清算强化标记。
/// <para>
/// Stagger breaks and enemy kills feed <see cref="AddGrudge"/>. The engine spends grudge through
/// <see cref="TrySpendForAudit"/> when the player invokes AuditLedger, then calls
/// <see cref="TryConsumeAuditEmpower"/> on the next attack to obtain the true-damage bonus and
/// clear the empower flag. Pollution burning and event emission stay in the engine.
/// </para>
/// </summary>
public sealed class WageLedgerModule
{
    public const int DefaultMaxGrudge = 3;
    public const int DefaultAuditCost = 1;
    public const int DefaultAuditBonusTrueDamage = 6;
    public const string DefaultAuditBark = "少跟我念经，三月十五劈柴四十担，一共八百文！";

    public WageLedgerModule(
        int maxGrudge = DefaultMaxGrudge,
        int auditCost = DefaultAuditCost,
        int auditBonusTrueDamage = DefaultAuditBonusTrueDamage)
    {
        if (maxGrudge < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxGrudge), maxGrudge, "Max grudge must be non-negative.");
        }

        if (auditCost < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(auditCost), auditCost, "Audit cost must be at least 1.");
        }

        if (auditBonusTrueDamage < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(auditBonusTrueDamage), auditBonusTrueDamage, "Audit bonus true damage must be non-negative.");
        }

        MaxGrudge = maxGrudge;
        AuditCost = auditCost;
        AuditBonusTrueDamage = auditBonusTrueDamage;
    }

    /// <summary>Current grudge, always within <c>[0, MaxGrudge]</c>.</summary>
    public int Grudge { get; private set; }

    public int MaxGrudge { get; }

    public int AuditCost { get; }

    /// <summary>True damage appended to the next attack while <see cref="AuditEmpowerActive"/> is set.</summary>
    public int AuditBonusTrueDamage { get; }

    /// <summary>
    /// 债契清算: the next attack ignores ordinary block and uncanny bone armor and adds
    /// <see cref="AuditBonusTrueDamage"/> true damage.
    /// </summary>
    public bool AuditEmpowerActive { get; private set; }

    public bool CanAudit => Grudge >= AuditCost;

    /// <summary>
    /// Adds grudge clamped to <see cref="MaxGrudge"/> and returns the amount actually applied.
    /// Non-positive amounts are ignored.
    /// </summary>
    public int AddGrudge(int amount)
    {
        if (amount <= 0)
        {
            return 0;
        }

        var oldGrudge = Grudge;
        var newGrudge = (int)Math.Min(MaxGrudge, (long)oldGrudge + amount);
        Grudge = newGrudge;
        return newGrudge - oldGrudge;
    }

    /// <summary>
    /// Spends <see cref="AuditCost"/> grudge to arm 债契清算. When grudge is insufficient the call
    /// returns false and leaves every field untouched (including an already-active empower flag).
    /// </summary>
    public bool TrySpendForAudit(out int spentGrudge)
    {
        if (Grudge < AuditCost)
        {
            spentGrudge = 0;
            return false;
        }

        Grudge -= AuditCost;
        spentGrudge = AuditCost;
        AuditEmpowerActive = true;
        return true;
    }

    /// <summary>
    /// Consumes the armed 债契清算 flag on the next attack. Returns false (and zero bonus) when not armed.
    /// </summary>
    public bool TryConsumeAuditEmpower(out int bonusTrueDamage)
    {
        if (!AuditEmpowerActive)
        {
            bonusTrueDamage = 0;
            return false;
        }

        AuditEmpowerActive = false;
        bonusTrueDamage = AuditBonusTrueDamage;
        return true;
    }
}
