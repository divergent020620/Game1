using Godot;

/// <summary>
/// Borderless Slay the Spire 2 enemy stage figure:
/// Floating top Intent pill badge -> transparent ink-wash character cutout standing on a soft ground shadow
/// (with sleek golden corner targeting brackets instead of a giant rectangle box) ->
/// compact crimson HP bar + golden Posture bar directly beneath the feet.
/// </summary>
public partial class EnemyViewControl : PanelContainer
{
    [Signal]
    public delegate void EnemySelectedEventHandler(int enemyIndex);

    private int _enemyIndex;
    private bool _isAlive = true;
    private bool _isSelected;
    private bool _isStunned;
    private float _idleTime;
    private Tween? _actionTween;

    private PanelContainer? _intentPill;
    private Label? _intentLabel;
    private TextureRect? _portraitRect;
    private Label? _nameLabel;
    private ProgressBar? _hpBar;
    private Label? _hpOverlayLabel;
    private Label? _statusBadgesLabel;
    private ProgressBar? _postureBar;
    private Label? _postureLabel;

    public int EnemyIndex => _enemyIndex;

    public string DisplayedName { get; private set; } = string.Empty;

    public override void _Ready()
    {
        EnsureStructure();
    }

    public override void _Process(double delta)
    {
        if (DisplayServer.GetName() == "headless" || !_isAlive || _portraitRect is null) return;
        _idleTime += (float)delta;
        float phase = _idleTime * 2.2f + _enemyIndex * 1.35f;
        _portraitRect.PivotOffset = new Vector2(_portraitRect.Size.X * 0.5f, _portraitRect.Size.Y);
        float breath = Mathf.Sin(phase);
        _portraitRect.Scale = new Vector2(1f - breath * 0.012f, 1f + breath * 0.024f);
    }

    public override void _Draw()
    {
        if (_portraitRect is null) return;

        // Soft elliptical ground shadow under enemy feet
        Vector2 footCenter = new Vector2(Size.X * 0.5f, _portraitRect.Position.Y + _portraitRect.Size.Y - 6f);
        for (int ring = 3; ring >= 1; ring--)
        {
            float scale = ring / 3f;
            float alpha = ring == 1 ? 0.42f : (ring == 2 ? 0.24f : 0.12f);
            DrawEllipse(footCenter, 70f * scale, 15f * scale, new Color(0f, 0f, 0f, alpha));
        }

        // Slay the Spire 2 sleek golden corner reticle brackets + subtle floor ring when targeted (NO ugly rectangle box!)
        if (_isSelected && _isAlive)
        {
            Color accent = _isStunned ? GreyboxThemeFactory.CrimsonFlameAccent : GreyboxThemeFactory.GoldFlameAccent;
            DrawEllipseOutline(footCenter, 72f, 16f, new Color(accent, 0.72f), 2.0f);

            Rect2 r = new Rect2(_portraitRect.Position.X + 8f, _portraitRect.Position.Y + 4f, _portraitRect.Size.X - 16f, _portraitRect.Size.Y - 8f);
            float arm = 16f;
            float w = 2.6f;
            // Top-left
            DrawLine(new Vector2(r.Position.X, r.Position.Y), new Vector2(r.Position.X + arm, r.Position.Y), accent, w, true);
            DrawLine(new Vector2(r.Position.X, r.Position.Y), new Vector2(r.Position.X, r.Position.Y + arm), accent, w, true);
            // Top-right
            DrawLine(new Vector2(r.End.X, r.Position.Y), new Vector2(r.End.X - arm, r.Position.Y), accent, w, true);
            DrawLine(new Vector2(r.End.X, r.Position.Y), new Vector2(r.End.X, r.Position.Y + arm), accent, w, true);
            // Bottom-left
            DrawLine(new Vector2(r.Position.X, r.End.Y), new Vector2(r.Position.X + arm, r.End.Y), accent, w, true);
            DrawLine(new Vector2(r.Position.X, r.End.Y), new Vector2(r.Position.X, r.End.Y - arm), accent, w, true);
            // Bottom-right
            DrawLine(new Vector2(r.End.X, r.End.Y), new Vector2(r.End.X - arm, r.End.Y), accent, w, true);
            DrawLine(new Vector2(r.End.X, r.End.Y), new Vector2(r.End.X, r.End.Y - arm), accent, w, true);
        }
    }

    public void PlayAttackLunge(bool fastMode)
    {
        if (DisplayServer.GetName() == "headless" || _portraitRect is null || !IsInsideTree()) return;
        float tIn = fastMode ? 0.05f : 0.09f;
        float tOut = fastMode ? 0.08f : 0.14f;
        _actionTween?.Kill();
        _actionTween = CreateTween();
        _actionTween.TweenProperty(_portraitRect, "position:x", -34f, tIn).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        _actionTween.TweenProperty(_portraitRect, "position:x", 0f, tOut).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
    }

    public void PlayHitReaction(bool blocked, bool staggered, bool fastMode)
    {
        if (DisplayServer.GetName() == "headless" || _portraitRect is null || !IsInsideTree()) return;
        float step = fastMode ? 0.03f : 0.05f;
        Color flash = staggered ? new Color("ffd166") : (blocked ? new Color("5ce1d6") : new Color("ff5c5c"));
        float shakeAmp = staggered ? 18f : (blocked ? 6f : 13f);
        _actionTween?.Kill();
        _actionTween = CreateTween();
        _actionTween.TweenProperty(_portraitRect, "modulate", flash, step);
        _actionTween.Parallel().TweenProperty(_portraitRect, "position:x", shakeAmp, step);
        _actionTween.TweenProperty(_portraitRect, "position:x", -shakeAmp * 0.7f, step);
        _actionTween.TweenProperty(_portraitRect, "position:x", shakeAmp * 0.35f, step);
        _actionTween.TweenProperty(_portraitRect, "position:x", 0f, step);
        _actionTween.TweenProperty(_portraitRect, "modulate", Colors.White, step * 1.5f);
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (!_isAlive) return;
        if (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
        {
            EmitSignal(SignalName.EnemySelected, _enemyIndex);
            AcceptEvent();
        }
    }

    public void Bind(
        int enemyIndex,
        string effectiveName,
        int hp,
        int maxHp,
        int block,
        int boneArmor,
        int posture,
        int maxPosture,
        int internalInjury,
        bool isStunned,
        int vulnerableTurns,
        string intentText,
        bool isSelected,
        bool isCorruptedTier,
        int debt = 0,
        int phaseIndex = 0,
        int strength = 0,
        int thorns = 0,
        string? activeAuraId = null,
        int auraSuspendedTurns = 0,
        string enemyDefinitionId = "enemy_01_sword_boy",
        string enemyRole = "NORMAL",
        float mutationAmount = 0f)
    {
        EnsureStructure();
        _enemyIndex = enemyIndex;
        _isAlive = hp > 0;
        _isSelected = isSelected;
        _isStunned = isStunned;
        DisplayedName = effectiveName;

        AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateTransparentStyle());
        Modulate = _isAlive ? Colors.White : new Color(0.45f, 0.45f, 0.45f, 0.48f);

        // Top floating Intent Pill
        bool isAttackIntent = !isStunned && intentText.Contains('⚔');
        _intentPill!.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateIntentPillStyle(isAttackIntent, isStunned));
        _intentLabel!.Text = isStunned ? "✦ 门户大开 · 眩晕" : intentText;
        _intentLabel.AddThemeColorOverride("font_color", isStunned ? GreyboxThemeFactory.GoldFlameAccent : (isAttackIntent ? new Color("ffcf7a") : new Color("9debe0")));

        // Center Transparent Cutout Portrait with 5-Stage Progressive Dual-State Shader
        if (_portraitRect is not null)
        {
            _portraitRect.Texture = ArtAssetRegistry.GetEnemyTexture(enemyDefinitionId, enemyRole);
            Texture2D? eldTex = ArtAssetRegistry.GetEnemyEldritchTexture(enemyDefinitionId, enemyRole);
            float mut = Mathf.Clamp(mutationAmount, 0f, 1f);
            if (_portraitRect.Material is null)
            {
                _portraitRect.Material = ArtAssetRegistry.CreateDualStateMaterial(mut, purifyMode: false, eldritchTex: eldTex);
            }
            else
            {
                ArtAssetRegistry.UpdateDualStateMaterial(_portraitRect.Material, mut, purifyMode: false, eldritchTex: eldTex);
            }
        }

        string phaseTag = phaseIndex > 0 ? $" [P{phaseIndex + 1}]" : string.Empty;
        string deadTag = !_isAlive ? " [已击倒]" : string.Empty;
        _nameLabel!.Text = $"{effectiveName}{phaseTag}{deadTag}";
        _nameLabel.AddThemeColorOverride("font_color", isCorruptedTier ? GreyboxThemeFactory.CrimsonFlameAccent : new Color("f7efe2"));

        _hpBar!.MaxValue = Mathf.Max(1, maxHp);
        _hpBar.Value = Mathf.Max(0, hp);

        string blockTxt = block > 0 ? $"  🛡{block}" : string.Empty;
        _hpOverlayLabel!.Text = $"{hp} / {maxHp}{blockTxt}";
        _hpOverlayLabel.AddThemeColorOverride("font_color", Colors.White);

        string boneTxt = boneArmor > 0 ? $"骨{boneArmor} " : string.Empty;
        string debtTxt = debt > 0 ? $"欠账{debt} " : string.Empty;
        string strTxt = strength > 0 ? $"力+{strength} " : string.Empty;
        string thornTxt = thorns > 0 ? $"反震{thorns} " : string.Empty;
        string injTxt = internalInjury > 0 ? $"内伤{internalInjury} " : string.Empty;
        string vulnTag = vulnerableTurns > 0 ? $"易伤({vulnerableTurns}T) " : string.Empty;
        string auraTag = string.Empty;
        if (!string.IsNullOrEmpty(activeAuraId))
        {
            string auraLabel = activeAuraId == "aura_balance_books" ? "平账" : activeAuraId == "aura_star_gaze" ? "星瞳" : activeAuraId;
            auraTag = auraSuspendedTurns > 0 ? $"[{auraLabel}停{auraSuspendedTurns}T]" : $"[{auraLabel}]";
        }

        string extraStatus = (boneTxt + debtTxt + strTxt + thornTxt + injTxt + vulnTag + auraTag).Trim();
        _statusBadgesLabel!.Visible = !string.IsNullOrEmpty(extraStatus);
        _statusBadgesLabel.Text = extraStatus;
        _statusBadgesLabel.AddThemeColorOverride("font_color", debt > 0 ? GreyboxThemeFactory.GoldFlameAccent : new Color("f0cfa0"));

        _postureBar!.MaxValue = Mathf.Max(1, maxPosture);
        _postureBar.Value = Mathf.Max(0, posture);

        _postureLabel!.Text = $"定力 {posture}/{maxPosture}";
        _postureLabel.AddThemeColorOverride("font_color", isStunned ? GreyboxThemeFactory.GoldFlameAccent : new Color("d4c7b0"));

        TooltipText = $"{effectiveName}\n下回合意图：{intentText}\n提示：点击立绘或直接拖拽手牌至立绘即可锁定攻击。\n【快】攻可用刚劲招架反震，【刚】攻可用柔劲招架卸力破定力。";
        QueueRedraw();
    }

    private void DrawEllipse(Vector2 center, float rx, float ry, Color color)
    {
        const int segs = 28;
        var pts = new Vector2[segs];
        for (int i = 0; i < segs; i++)
        {
            float a = i * Mathf.Tau / segs;
            pts[i] = new Vector2(center.X + Mathf.Cos(a) * rx, center.Y + Mathf.Sin(a) * ry);
        }
        DrawColoredPolygon(pts, color);
    }

    private void DrawEllipseOutline(Vector2 center, float rx, float ry, Color color, float width)
    {
        const int segs = 32;
        var pts = new Vector2[segs + 1];
        for (int i = 0; i <= segs; i++)
        {
            float a = i * Mathf.Tau / segs;
            pts[i] = new Vector2(center.X + Mathf.Cos(a) * rx, center.Y + Mathf.Sin(a) * ry);
        }
        DrawPolyline(pts, color, width, antialiased: true);
    }

    private void EnsureStructure()
    {
        if (_portraitRect is not null) return;

        AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateTransparentStyle());
        CustomMinimumSize = new Vector2(226, 286);
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        SizeFlagsVertical = SizeFlags.ShrinkEnd;
        MouseDefaultCursorShape = CursorShape.PointingHand;

        var vbox = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.End, MouseFilter = MouseFilterEnum.Ignore };
        vbox.AddThemeConstantOverride("separation", 3);
        AddChild(vbox);

        _intentPill = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            CustomMinimumSize = new Vector2(0, 22),
            MouseFilter = MouseFilterEnum.Ignore
        };
        vbox.AddChild(_intentPill);

        _intentLabel = CreateShadowedLabel(12);
        _intentLabel.ClipText = false;
        _intentPill.AddChild(_intentLabel);

        _portraitRect = new TextureRect
        {
            Name = "EnemyPortrait",
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(198, 186),
            MouseFilter = MouseFilterEnum.Ignore
        };
        vbox.AddChild(_portraitRect);

        _nameLabel = CreateShadowedLabel(13);
        _nameLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        vbox.AddChild(_nameLabel);

        // Compact 168px crimson HP bar with overlaid white readout
        var hpWrap = new Control
        {
            CustomMinimumSize = new Vector2(168, 17),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore
        };
        vbox.AddChild(hpWrap);

        _hpBar = new ProgressBar { ShowPercentage = false, MouseFilter = MouseFilterEnum.Ignore };
        _hpBar.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _hpBar.AddThemeStyleboxOverride("background", GreyboxThemeFactory.CreateProgressBarTrackStyle());
        _hpBar.AddThemeStyleboxOverride("fill", GreyboxThemeFactory.CreateProgressBarFillStyle(new Color("c92a35")));
        hpWrap.AddChild(_hpBar);

        _hpOverlayLabel = CreateShadowedLabel(11);
        _hpOverlayLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _hpOverlayLabel.VerticalAlignment = VerticalAlignment.Center;
        hpWrap.AddChild(_hpOverlayLabel);

        // Compact 168px golden Posture bar directly beneath HP bar
        var postureWrap = new Control
        {
            CustomMinimumSize = new Vector2(168, 8),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore
        };
        vbox.AddChild(postureWrap);

        _postureBar = new ProgressBar { ShowPercentage = false, MouseFilter = MouseFilterEnum.Ignore };
        _postureBar.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _postureBar.AddThemeStyleboxOverride("background", GreyboxThemeFactory.CreateProgressBarTrackStyle());
        _postureBar.AddThemeStyleboxOverride("fill", GreyboxThemeFactory.CreateProgressBarFillStyle(new Color("d9a036")));
        postureWrap.AddChild(_postureBar);

        _postureLabel = CreateShadowedLabel(10);
        vbox.AddChild(_postureLabel);

        _statusBadgesLabel = CreateShadowedLabel(10);
        _statusBadgesLabel.Visible = false;
        vbox.AddChild(_statusBadgesLabel);
    }

    private static Label CreateShadowedLabel(int fontSize)
    {
        var lbl = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            ClipText = true,
            MouseFilter = MouseFilterEnum.Ignore
        };
        lbl.AddThemeFontSizeOverride("font_size", fontSize);
        lbl.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.85f));
        lbl.AddThemeConstantOverride("shadow_offset_x", 1);
        lbl.AddThemeConstantOverride("shadow_offset_y", 1);
        return lbl;
    }
}
