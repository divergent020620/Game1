using Godot;

/// <summary>
/// StS2-style enemy stage figure:
/// Top prominent intent banner (with parry-counter tooltip), center clickable enemy ink-wash portrait
/// driven by dual_state_ink_mutation.gdshader (no ugly "锁定为目标" button), and bottom HP / Posture / Status bars.
/// </summary>
public partial class EnemyViewControl : PanelContainer
{
    [Signal]
    public delegate void EnemySelectedEventHandler(int enemyIndex);

    private int _enemyIndex;
    private bool _isAlive = true;
    private float _idleTime;
    private Tween? _actionTween;

    private Label? _intentLabel;
    private TextureRect? _portraitRect;
    private Label? _nameLabel;
    private ProgressBar? _hpBar;
    private Label? _statsLabel;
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
        DisplayedName = effectiveName;

        AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateStageUnitStyle(isCorruptedTier, isSelected && _isAlive, isStunned));
        Modulate = _isAlive ? Colors.White : new Color(0.5f, 0.5f, 0.5f, 0.55f);

        // Top Intent Banner
        _intentLabel!.Text = isStunned ? "✦ 门户大开 · 眩晕" : $"⚠ {intentText}";
        _intentLabel.AddThemeColorOverride("font_color", isStunned ? GreyboxThemeFactory.GoldFlameAccent : new Color("ffcf70"));

        // Center Portrait with Dual-State Shader
        if (_portraitRect is not null)
        {
            _portraitRect.Texture = ArtAssetRegistry.GetEnemyTexture(enemyDefinitionId, enemyRole);
            float mut = isCorruptedTier ? Mathf.Max(0.72f, mutationAmount) : mutationAmount * 0.4f;
            if (_portraitRect.Material is null)
            {
                _portraitRect.Material = ArtAssetRegistry.CreateDualStateMaterial(mut, purifyMode: false);
            }
            else
            {
                ArtAssetRegistry.UpdateDualStateMaterial(_portraitRect.Material, mut, purifyMode: false);
            }
        }

        string phaseTag = phaseIndex > 0 ? $" [P{phaseIndex + 1}]" : string.Empty;
        string targetTag = !_isAlive ? " [已击倒]" : (isSelected ? " ◎" : string.Empty);
        _nameLabel!.Text = $"{effectiveName}{phaseTag}{targetTag}";
        _nameLabel.AddThemeColorOverride("font_color", isCorruptedTier ? GreyboxThemeFactory.CrimsonFlameAccent : new Color("f7efe2"));

        _hpBar!.MaxValue = Mathf.Max(1, maxHp);
        _hpBar.Value = Mathf.Max(0, hp);

        string blockTxt = block > 0 ? $" 🛡{block}" : string.Empty;
        string boneTxt = boneArmor > 0 ? $" 骨{boneArmor}" : string.Empty;
        string debtTxt = debt > 0 ? $" 欠账{debt}" : string.Empty;
        string strTxt = strength > 0 ? $" 力+{strength}" : string.Empty;
        string thornTxt = thorns > 0 ? $" 反震{thorns}" : string.Empty;
        string injTxt = internalInjury > 0 ? $" 内伤{internalInjury}" : string.Empty;
        _statsLabel!.Text = $"❤ {hp}/{maxHp}{blockTxt}{boneTxt}{debtTxt}{strTxt}{thornTxt}{injTxt}";
        _statsLabel.AddThemeColorOverride("font_color", debt > 0 ? GreyboxThemeFactory.GoldFlameAccent : new Color("ebe3d5"));

        _postureBar!.MaxValue = Mathf.Max(1, maxPosture);
        _postureBar.Value = Mathf.Max(0, posture);

        string auraTag = string.Empty;
        if (!string.IsNullOrEmpty(activeAuraId))
        {
            string auraLabel = activeAuraId == "aura_balance_books" ? "平账" : activeAuraId == "aura_star_gaze" ? "星瞳" : activeAuraId;
            auraTag = auraSuspendedTurns > 0 ? $" [{auraLabel}停{auraSuspendedTurns}T]" : $" [{auraLabel}]";
        }
        string vulnTag = vulnerableTurns > 0 ? $" 易伤({vulnerableTurns}T)" : string.Empty;
        _postureLabel!.Text = $"定力 {posture}/{maxPosture}{vulnTag}{auraTag}";
        _postureLabel.AddThemeColorOverride("font_color", isStunned ? GreyboxThemeFactory.GoldFlameAccent : new Color("b8c4c2"));

        TooltipText = $"{effectiveName}\n下回合意图：{intentText}\n提示：点击立绘或直接拖拽手牌至立绘即可锁定攻击。\n【快】攻可用刚劲招架反震，【刚】攻可用柔劲招架卸力破定力。";
    }

    private void EnsureStructure()
    {
        if (_portraitRect is not null) return;

        CustomMinimumSize = new Vector2(210, 245);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        MouseDefaultCursorShape = CursorShape.PointingHand;

        var vbox = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        vbox.AddThemeConstantOverride("separation", 3);
        AddChild(vbox);

        _intentLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _intentLabel.AddThemeFontSizeOverride("font_size", 12);
        vbox.AddChild(_intentLabel);

        _portraitRect = new TextureRect
        {
            Name = "EnemyPortrait",
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(150, 128),
            MouseFilter = MouseFilterEnum.Ignore
        };
        vbox.AddChild(_portraitRect);

        _nameLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _nameLabel.AddThemeFontSizeOverride("font_size", 13);
        vbox.AddChild(_nameLabel);

        _hpBar = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(0, 9), MouseFilter = MouseFilterEnum.Ignore };
        vbox.AddChild(_hpBar);

        _statsLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _statsLabel.AddThemeFontSizeOverride("font_size", 11);
        vbox.AddChild(_statsLabel);

        _postureBar = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(0, 6), MouseFilter = MouseFilterEnum.Ignore };
        vbox.AddChild(_postureBar);

        _postureLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _postureLabel.AddThemeFontSizeOverride("font_size", 10);
        vbox.AddChild(_postureLabel);
    }
}
