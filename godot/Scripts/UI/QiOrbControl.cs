using Godot;

/// <summary>
/// Slay the Spire 2 style glowing circular Qi (真气) Energy Orb anchored at bottom-left of combat.
/// Visually links with every card's top-left Qi cost badge so players immediately understand "费用 = 真气".
/// </summary>
public partial class QiOrbControl : Control
{
    private int _currentQi = 3;
    private int _maxQi = 3;
    private bool _isCorrupted;
    private float _pulsePhase;
    private Tween? _popTween;

    private Label? _valueLabel;
    private Label? _captionLabel;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(92, 92);
        MouseFilter = MouseFilterEnum.Stop;
        TooltipText = "【真气】打出招式牌所需消耗的资源，每回合开始自动回满。\n每张卡牌左上角圆珠数字即为消耗的真气点数。";

        var vbox = new VBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        vbox.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        vbox.AddThemeConstantOverride("separation", 0);
        AddChild(vbox);

        _valueLabel = new Label
        {
            Text = "3/3",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _valueLabel.AddThemeFontSizeOverride("font_size", 22);
        vbox.AddChild(_valueLabel);

        _captionLabel = new Label
        {
            Text = "真气",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _captionLabel.AddThemeFontSizeOverride("font_size", 12);
        vbox.AddChild(_captionLabel);
    }

    public override void _Process(double delta)
    {
        if (DisplayServer.GetName() == "headless" || _currentQi <= 0) return;
        _pulsePhase += (float)delta * 2.6f;
        QueueRedraw();
    }

    public void Bind(int currentQi, int maxQi, bool isCorrupted)
    {
        bool changed = currentQi != _currentQi;
        _currentQi = currentQi;
        _maxQi = maxQi;
        _isCorrupted = isCorrupted;

        if (_valueLabel is not null)
        {
            _valueLabel.Text = $"{currentQi}/{maxQi}";
            _valueLabel.AddThemeColorOverride("font_color", currentQi > 0 ? new Color("fff7e0") : new Color("9e9890"));
        }

        if (_captionLabel is not null)
        {
            _captionLabel.AddThemeColorOverride("font_color", currentQi > 0 ? new Color("9cf5ea") : new Color("8c847c"));
        }

        if (changed && DisplayServer.GetName() != "headless" && IsInsideTree())
        {
            PivotOffset = Size * 0.5f;
            _popTween?.Kill();
            _popTween = CreateTween();
            _popTween.TweenProperty(this, "scale", new Vector2(1.16f, 1.16f), 0.08f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            _popTween.TweenProperty(this, "scale", Vector2.One, 0.12f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 center = Size * 0.5f;
        float radius = Mathf.Min(Size.X, Size.Y) * 0.44f;
        float pulse = _currentQi > 0 ? 0.5f + 0.5f * Mathf.Sin(_pulsePhase) : 0f;

        Color outerGlow = _currentQi > 0
            ? (_isCorrupted ? new Color("b8293d", 0.25f + 0.22f * pulse) : new Color("17c3b2", 0.24f + 0.22f * pulse))
            : new Color("3a3836", 0.22f);
        Color coreBg = _currentQi > 0
            ? (_isCorrupted ? new Color("3d1220") : new Color("13383b"))
            : new Color("211f1e");
        Color rim = _currentQi > 0
            ? (_isCorrupted ? new Color("e63946") : new Color("5ce1d6"))
            : new Color("66605a");

        DrawCircle(center, radius + 3f + pulse * 3.5f, outerGlow);
        DrawCircle(center, radius, coreBg);
        DrawArc(center, radius, 0f, Mathf.Tau, 48, rim, 3.5f, antialiased: true);
        DrawArc(center, radius - 6f, 0f, Mathf.Tau, 48, new Color("ffb703", _currentQi > 0 ? 0.45f + 0.25f * pulse : 0.15f), 1.5f, antialiased: true);
    }
}
