using Godot;

/// <summary>
/// Programmatic StyleBox &amp; color palette factory for the Sprint 2 greybox combat UI.
/// Supports the dual-state visual flip (Low Insight: Xuan-paper ink vs High Insight: Blood-stained Eldritch)
/// and the 3-stage combo hand visual grammar (Cyan ink ring for Chainer, Gold/Crimson flame for Finisher,
/// Vermilion-white for Commoner Purify Awakening).
/// </summary>
public static class GreyboxThemeFactory
{
    public enum CardVisualStyle
    {
        NormalPaper,
        ComboOpenerReady,
        ComboChainerCyan,
        ComboFinisherFlame,
        CorruptedBlood,
        PurifyVermilion,
        PollutionTainted
    }

    // Dual-state background & panel colors
    public static readonly Color PaperBackground = new("f2ece1");
    public static readonly Color PaperPanel = new("faf5eb");
    public static readonly Color PaperBorder = new("4a433a");
    public static readonly Color PaperText = new("1f1b16");
    public static readonly Color PaperMutedText = new("5a5146");

    public static readonly Color EldritchBackground = new("1a0e13");
    public static readonly Color EldritchPanel = new("2a141c");
    public static readonly Color EldritchBorder = new("b8293d");
    public static readonly Color EldritchText = new("f2dfe2");
    public static readonly Color EldritchMutedText = new("c79ba3");

    // Combo & special visual grammar accents
    public static readonly Color CyanInkAccent = new("17c3b2");
    public static readonly Color GoldFlameAccent = new("ffb703");
    public static readonly Color CrimsonFlameAccent = new("e63946");
    public static readonly Color VermilionPurifyBg = new("7a1622");
    public static readonly Color VermilionPurifyBorder = new("fff6e8");
    public static readonly Color PollutionBg = new("24182b");
    public static readonly Color PollutionBorder = new("8b3a8c");
    public static readonly Color DebtAccent = new("d97706");
    public static readonly Color UltimateReadyBg = new("5b2116");
    public static readonly Color KungFuAwakenedAccent = new("e09f3e");

    public static StyleBoxFlat CreateRootBackground(bool isCorruptedTier)
    {
        return CreateBox(
            bg: isCorruptedTier ? EldritchBackground : PaperBackground,
            border: isCorruptedTier ? EldritchBorder : PaperBorder,
            borderWidth: 0,
            cornerRadius: 0,
            contentMargin: 0);
    }

    public static StyleBoxFlat CreatePanelStyle(bool isCorruptedTier, bool highlighted = false)
    {
        Color bg = isCorruptedTier ? new Color("221017", 0.88f) : new Color("1b1917", 0.86f);
        Color border = highlighted
            ? (isCorruptedTier ? GoldFlameAccent : CyanInkAccent)
            : (isCorruptedTier ? EldritchBorder : new Color("6e6253"));

        return CreateBox(
            bg: bg,
            border: border,
            borderWidth: highlighted ? 3 : 2,
            cornerRadius: 8,
            contentMargin: 8);
    }

    public static StyleBoxFlat CreateStageUnitStyle(bool isCorruptedTier, bool highlighted = false, bool isStunned = false)
    {
        Color bg = isStunned
            ? new Color("3b2410", 0.72f)
            : (isCorruptedTier ? new Color("1f0d15", 0.62f) : new Color("121518", 0.58f));
        Color border = highlighted
            ? GoldFlameAccent
            : isStunned
                ? CrimsonFlameAccent
                : (isCorruptedTier ? new Color("9e2a3b", 0.8f) : new Color("5c5346", 0.65f));

        return CreateBox(
            bg: bg,
            border: border,
            borderWidth: highlighted || isStunned ? 3 : 2,
            cornerRadius: 10,
            contentMargin: 6);
    }

    public static StyleBoxFlat CreateQiBadgeStyle(bool canAfford, bool isCorruptedTier)
    {
        Color bg = canAfford
            ? (isCorruptedTier ? new Color("5e172a") : new Color("124447"))
            : new Color("2d2a28");
        Color border = canAfford
            ? (isCorruptedTier ? CrimsonFlameAccent : CyanInkAccent)
            : new Color("69625c");

        return CreateBox(
            bg: bg,
            border: border,
            borderWidth: 2,
            cornerRadius: 14,
            contentMargin: 3);
    }

    public static StyleBoxFlat CreateCardStyle(CardVisualStyle style, bool isCorruptedTier)
    {
        return style switch
        {
            CardVisualStyle.ComboChainerCyan => CreateBox(
                bg: isCorruptedTier ? new Color("163033") : new Color("e7f9f7"),
                border: CyanInkAccent,
                borderWidth: 4,
                cornerRadius: 8,
                contentMargin: 8),

            CardVisualStyle.ComboFinisherFlame => CreateBox(
                bg: isCorruptedTier ? new Color("3f1814") : new Color("fff3d6"),
                border: GoldFlameAccent,
                borderWidth: 4,
                cornerRadius: 8,
                contentMargin: 8),

            CardVisualStyle.PurifyVermilion => CreateBox(
                bg: VermilionPurifyBg,
                border: VermilionPurifyBorder,
                borderWidth: 4,
                cornerRadius: 8,
                contentMargin: 8),

            CardVisualStyle.CorruptedBlood => CreateBox(
                bg: new Color("32131b"),
                border: CrimsonFlameAccent,
                borderWidth: 3,
                cornerRadius: 8,
                contentMargin: 8),

            CardVisualStyle.PollutionTainted => CreateBox(
                bg: PollutionBg,
                border: PollutionBorder,
                borderWidth: 3,
                cornerRadius: 8,
                contentMargin: 8),

            CardVisualStyle.ComboOpenerReady => CreateBox(
                bg: isCorruptedTier ? new Color("2f181f") : new Color("fbf6ea"),
                border: isCorruptedTier ? new Color("d97757") : new Color("8a6d3b"),
                borderWidth: 2,
                cornerRadius: 8,
                contentMargin: 8),

            _ => CreateBox(
                bg: isCorruptedTier ? EldritchPanel : PaperPanel,
                border: isCorruptedTier ? EldritchBorder : PaperBorder,
                borderWidth: 2,
                cornerRadius: 8,
                contentMargin: 8)
        };
    }

    public static StyleBoxFlat CreateEnemyCardStyle(bool isCorruptedTier, bool isSelected, bool isStunned)
    {
        Color bg = isStunned
            ? (isCorruptedTier ? new Color("3d2912") : new Color("fff4d9"))
            : (isCorruptedTier ? EldritchPanel : PaperPanel);

        Color border = isSelected
            ? GoldFlameAccent
            : isStunned
                ? CrimsonFlameAccent
                : (isCorruptedTier ? EldritchBorder : PaperBorder);

        return CreateBox(
            bg: bg,
            border: border,
            borderWidth: isSelected || isStunned ? 3 : 2,
            cornerRadius: 6,
            contentMargin: 10);
    }

    public static StyleBoxFlat CreateLedgerButtonStyle(bool canAudit, bool empowerActive)
    {
        if (empowerActive)
        {
            return CreateBox(
                bg: new Color("8e1b24"),
                border: GoldFlameAccent,
                borderWidth: 3,
                cornerRadius: 6,
                contentMargin: 8);
        }

        if (canAudit)
        {
            return CreateBox(
                bg: new Color("6d2428"),
                border: VermilionPurifyBorder,
                borderWidth: 2,
                cornerRadius: 6,
                contentMargin: 8);
        }

        return CreateBox(
            bg: new Color("3b3530"),
            border: new Color("6b6258"),
            borderWidth: 1,
            cornerRadius: 6,
            contentMargin: 8);
    }

    public static StyleBoxFlat CreateUltimateButtonStyle(bool canCast, bool isReady)
    {
        if (canCast)
        {
            return CreateBox(
                bg: UltimateReadyBg,
                border: GoldFlameAccent,
                borderWidth: 3,
                cornerRadius: 6,
                contentMargin: 8);
        }

        if (isReady)
        {
            return CreateBox(
                bg: new Color("472822"),
                border: new Color("9e6b3b"),
                borderWidth: 2,
                cornerRadius: 6,
                contentMargin: 8);
        }

        return CreateBox(
            bg: new Color("2f2b29"),
            border: new Color("5c544e"),
            borderWidth: 1,
            cornerRadius: 6,
            contentMargin: 8);
    }

    public static Color GetPrimaryTextColor(bool isCorruptedTier)
    {
        return isCorruptedTier ? EldritchText : PaperText;
    }

    public static Color GetMutedTextColor(bool isCorruptedTier)
    {
        return isCorruptedTier ? EldritchMutedText : PaperMutedText;
    }

    public static Color GetCardTextColor(CardVisualStyle style, bool isCorruptedTier)
    {
        return style switch
        {
            CardVisualStyle.PurifyVermilion => VermilionPurifyBorder,
            CardVisualStyle.CorruptedBlood => EldritchText,
            CardVisualStyle.PollutionTainted => new Color("e9c7ef"),
            _ => GetPrimaryTextColor(isCorruptedTier)
        };
    }

    private static StyleBoxFlat CreateBox(Color bg, Color border, int borderWidth, int cornerRadius, int contentMargin)
    {
        var box = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = borderWidth,
            BorderWidthTop = borderWidth,
            BorderWidthRight = borderWidth,
            BorderWidthBottom = borderWidth,
            CornerRadiusTopLeft = cornerRadius,
            CornerRadiusTopRight = cornerRadius,
            CornerRadiusBottomRight = cornerRadius,
            CornerRadiusBottomLeft = cornerRadius,
            ContentMarginLeft = contentMargin,
            ContentMarginTop = contentMargin,
            ContentMarginRight = contentMargin,
            ContentMarginBottom = contentMargin
        };
        return box;
    }
}
