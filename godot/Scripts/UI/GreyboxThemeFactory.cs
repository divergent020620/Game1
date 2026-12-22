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

    // Dual-state background & panel colors (Rich dark ink-wash Wuxia palette — never bright beige frames)
    public static readonly Color PaperBackground = new("12100f");
    public static readonly Color PaperPanel = new("1d1916");
    public static readonly Color PaperBorder = new("6c5b48");
    public static readonly Color PaperText = new("f5ede0");
    public static readonly Color PaperMutedText = new("bfb3a2");

    public static readonly Color EldritchBackground = new("170b10");
    public static readonly Color EldritchPanel = new("251219");
    public static readonly Color EldritchBorder = new("b8293d");
    public static readonly Color EldritchText = new("f6e4e8");
    public static readonly Color EldritchMutedText = new("cfa3ac");

    // Combo & special visual grammar accents
    public static readonly Color CyanInkAccent = new("17c3b2");
    public static readonly Color GoldFlameAccent = new("ffb703");
    public static readonly Color CrimsonFlameAccent = new("e63946");
    public static readonly Color VermilionPurifyBg = new("7a1622");
    public static readonly Color VermilionPurifyBorder = new("fff6e8");
    public static readonly Color PollutionBg = new("24142b");
    public static readonly Color PollutionBorder = new("9d4edd");
    public static readonly Color DebtAccent = new("d97706");
    public static readonly Color UltimateReadyBg = new("5b2116");
    public static readonly Color KungFuAwakenedAccent = new("e09f3e");

    public static StyleBoxEmpty CreateTransparentStyle() => new();

    public static StyleBoxFlat CreateRootBackground(bool isCorruptedTier)
    {
        return CreateBox(
            bg: isCorruptedTier ? EldritchBackground : PaperBackground,
            border: isCorruptedTier ? EldritchBorder : PaperBorder,
            borderWidth: 0,
            cornerRadius: 0,
            contentMargin: 0);
    }

    public static StyleBoxFlat CreateHudBarStyle(bool isCorruptedTier, bool slimOverlay = false)
    {
        var box = new StyleBoxFlat
        {
            BgColor = slimOverlay
                ? new Color(isCorruptedTier ? "170a0f" : "0e0d0c", 0.44f)
                : new Color(isCorruptedTier ? "1c0d13" : "12100e", 0.84f),
            BorderColor = isCorruptedTier ? new Color("9e2a3b", 0.7f) : new Color("4c4034", 0.7f),
            BorderWidthBottom = slimOverlay ? 0 : 1,
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = slimOverlay ? 3 : 6,
            ContentMarginBottom = slimOverlay ? 3 : 6
        };
        return box;
    }

    public static StyleBoxFlat CreateIntentPillStyle(bool isAttack, bool isStunned)
    {
        Color bg = isStunned
            ? new Color("3d2910", 0.90f)
            : (isAttack ? new Color("2a1114", 0.86f) : new Color("142428", 0.86f));
        Color border = isStunned
            ? GoldFlameAccent
            : (isAttack ? new Color("d94f5c", 0.9f) : new Color("4fb3a8", 0.85f));
        var box = CreateBox(bg, border, borderWidth: 1, cornerRadius: 12, contentMargin: 4);
        box.ContentMarginLeft = 10;
        box.ContentMarginRight = 10;
        box.ShadowSize = 4;
        box.ShadowColor = new Color(0f, 0f, 0f, 0.45f);
        return box;
    }

    public static StyleBoxFlat CreateProgressBarTrackStyle()
    {
        var box = CreateBox(new Color("171312", 0.92f), new Color("54473b", 0.85f), borderWidth: 1, cornerRadius: 4, contentMargin: 0);
        return box;
    }

    public static StyleBoxFlat CreateProgressBarFillStyle(Color fill)
    {
        return CreateBox(fill, Colors.Transparent, borderWidth: 0, cornerRadius: 3, contentMargin: 0);
    }

    public static StyleBoxFlat CreateRulesPlaqueStyle()
    {
        var box = CreateBox(new Color("0b0a09", 0.46f), new Color("5c4d3e", 0.45f), borderWidth: 1, cornerRadius: 5, contentMargin: 5);
        box.ContentMarginLeft = 6;
        box.ContentMarginRight = 6;
        return box;
    }

    public static void ApplyButtonStyle(Button btn, Color bg, Color border, Color text, int cornerRadius = 6)
    {
        var normal = CreateBox(bg, border, borderWidth: 1, cornerRadius: cornerRadius, contentMargin: 5);
        normal.ContentMarginLeft = 10;
        normal.ContentMarginRight = 10;

        var hover = CreateBox(bg.Lightened(0.14f), border.Lightened(0.22f), borderWidth: 1, cornerRadius: cornerRadius, contentMargin: 5);
        hover.ContentMarginLeft = 10;
        hover.ContentMarginRight = 10;

        var pressed = CreateBox(bg.Darkened(0.18f), border, borderWidth: 1, cornerRadius: cornerRadius, contentMargin: 5);
        pressed.ContentMarginLeft = 10;
        pressed.ContentMarginRight = 10;

        var disabled = CreateBox(new Color("24211f", 0.65f), new Color("47403a", 0.55f), borderWidth: 1, cornerRadius: cornerRadius, contentMargin: 5);
        disabled.ContentMarginLeft = 10;
        disabled.ContentMarginRight = 10;

        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", pressed);
        btn.AddThemeStyleboxOverride("focus", hover);
        btn.AddThemeStyleboxOverride("disabled", disabled);
        btn.AddThemeColorOverride("font_color", text);
        btn.AddThemeColorOverride("font_hover_color", Colors.White);
        btn.AddThemeColorOverride("font_pressed_color", text);
        btn.AddThemeColorOverride("font_disabled_color", new Color("857c73"));
    }

    public static void ApplyDarkInkButton(Button btn, bool accentCrimson = false)
    {
        if (accentCrimson)
        {
            ApplyButtonStyle(btn, new Color("6e1e26", 0.94f), GoldFlameAccent, new Color("fff5e0"), cornerRadius: 8);
        }
        else
        {
            ApplyButtonStyle(btn, new Color("1f1b18", 0.88f), new Color("6e5d4b", 0.9f), new Color("efe6d8"), cornerRadius: 6);
        }
    }

    public static StyleBoxFlat CreatePanelStyle(bool isCorruptedTier, bool highlighted = false)
    {
        Color bg = isCorruptedTier ? new Color("221017", 0.88f) : new Color("181513", 0.88f);
        Color border = highlighted
            ? (isCorruptedTier ? GoldFlameAccent : CyanInkAccent)
            : (isCorruptedTier ? EldritchBorder : new Color("5c4f41", 0.85f));

        return CreateBox(
            bg: bg,
            border: border,
            borderWidth: highlighted ? 2 : 1,
            cornerRadius: 8,
            contentMargin: 8);
    }

    public static StyleBoxFlat CreateStageUnitStyle(bool isCorruptedTier, bool highlighted = false, bool isStunned = false)
    {
        // Kept for compatibility; active battle stage units use CreateTransparentStyle() + ground shadow/brackets.
        return CreateBox(Colors.Transparent, Colors.Transparent, borderWidth: 0, cornerRadius: 0, contentMargin: 2);
    }

    public static StyleBoxFlat CreateQiBadgeStyle(bool canAfford, bool isCorruptedTier)
    {
        Color bg = canAfford
            ? (isCorruptedTier ? new Color("63182b") : new Color("13484c"))
            : new Color("292624");
        Color border = canAfford
            ? (isCorruptedTier ? CrimsonFlameAccent : CyanInkAccent)
            : new Color("69625c");

        return CreateBox(
            bg: bg,
            border: border,
            borderWidth: 2,
            cornerRadius: 14,
            contentMargin: 2);
    }

    public static StyleBoxFlat CreateCardStyle(CardVisualStyle style, bool isCorruptedTier, string cardType = "ATTACK")
    {
        StyleBoxFlat box = style switch
        {
            CardVisualStyle.ComboChainerCyan => CreateBox(
                bg: new Color("122a2e", 0.97f),
                border: CyanInkAccent,
                borderWidth: 3,
                cornerRadius: 10,
                contentMargin: 7),

            CardVisualStyle.ComboFinisherFlame => CreateBox(
                bg: new Color("351912", 0.97f),
                border: GoldFlameAccent,
                borderWidth: 3,
                cornerRadius: 10,
                contentMargin: 7),

            CardVisualStyle.PurifyVermilion => CreateBox(
                bg: VermilionPurifyBg,
                border: VermilionPurifyBorder,
                borderWidth: 3,
                cornerRadius: 10,
                contentMargin: 7),

            CardVisualStyle.CorruptedBlood => CreateBox(
                bg: new Color("30121a", 0.97f),
                border: CrimsonFlameAccent,
                borderWidth: 3,
                cornerRadius: 10,
                contentMargin: 7),

            CardVisualStyle.PollutionTainted => CreateBox(
                bg: PollutionBg,
                border: PollutionBorder,
                borderWidth: 3,
                cornerRadius: 10,
                contentMargin: 7),

            CardVisualStyle.ComboOpenerReady => CreateBox(
                bg: isCorruptedTier ? new Color("2a161d", 0.96f) : new Color("241c15", 0.96f),
                border: isCorruptedTier ? new Color("d97757") : new Color("c99846"),
                borderWidth: 2,
                cornerRadius: 10,
                contentMargin: 7),

            _ => CreateDefaultCardByType(isCorruptedTier, cardType)
        };

        box.ShadowSize = 8;
        box.ShadowOffset = new Vector2(0f, 4f);
        box.ShadowColor = new Color(0f, 0f, 0f, 0.55f);
        return box;
    }

    private static StyleBoxFlat CreateDefaultCardByType(bool isCorruptedTier, string cardType)
    {
        if (isCorruptedTier)
        {
            return CreateBox(new Color("261219", 0.96f), new Color("a33548"), borderWidth: 2, cornerRadius: 10, contentMargin: 7);
        }

        string ct = cardType.ToUpperInvariant();
        return ct switch
        {
            "PARRY" => CreateBox(new Color("152122", 0.96f), new Color("3f948b"), borderWidth: 2, cornerRadius: 10, contentMargin: 7),
            "SKILL" or "POWER" => CreateBox(new Color("191c25", 0.96f), new Color("998354"), borderWidth: 2, cornerRadius: 10, contentMargin: 7),
            _ => CreateBox(new Color("221815", 0.96f), new Color("9e6143"), borderWidth: 2, cornerRadius: 10, contentMargin: 7)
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
