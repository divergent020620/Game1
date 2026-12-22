using Godot;

/// <summary>
/// Interactive greybox card widget. Renders dual-state text/cost and 3-stage combo visual grammar
/// (cyan ink ring for chainer, gold/crimson flame for finisher, vermilion-white for commoner purify).
/// Strictly presentation-only: emits CardPlayRequested when clicked and never mutates core state.
/// </summary>
public partial class CardViewControl : PanelContainer
{
    [Signal]
    public delegate void CardPlayRequestedEventHandler(int cardInstanceId);

    private int _cardInstanceId;
    private Label? _headerLabel;
    private Label? _badgeLabel;
    private Label? _flavorLabel;
    private Button? _playButton;

    public int CardInstanceId => _cardInstanceId;

    public GreyboxThemeFactory.CardVisualStyle CurrentVisualStyle { get; private set; } = GreyboxThemeFactory.CardVisualStyle.NormalPaper;

    public string DisplayedTitle { get; private set; } = string.Empty;

    public override void _Ready()
    {
        EnsureStructure();
    }

    public override void _ExitTree()
    {
        if (_playButton is not null && GodotObject.IsInstanceValid(_playButton))
        {
            _playButton.Pressed -= OnPlayPressed;
        }
    }

    public void Bind(
        int instanceId,
        string name,
        int cost,
        string roleTag,
        string flavorText,
        string statusHint,
        bool canPlay,
        GreyboxThemeFactory.CardVisualStyle style,
        bool isCorruptedTier)
    {
        EnsureStructure();
        _cardInstanceId = instanceId;
        CurrentVisualStyle = style;
        DisplayedTitle = name;

        AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateCardStyle(style, isCorruptedTier));

        Color primary = GreyboxThemeFactory.GetCardTextColor(style, isCorruptedTier);
        Color muted = style == GreyboxThemeFactory.CardVisualStyle.PurifyVermilion
            ? new Color("ffe8d6")
            : GreyboxThemeFactory.GetMutedTextColor(isCorruptedTier);

        _headerLabel!.Text = $"[{cost}费] {name}";
        _headerLabel.AddThemeColorOverride("font_color", primary);

        _badgeLabel!.Text = string.IsNullOrEmpty(statusHint) ? roleTag : $"{roleTag} · {statusHint}";
        Color badgeColor = style switch
        {
            GreyboxThemeFactory.CardVisualStyle.ComboChainerCyan => GreyboxThemeFactory.CyanInkAccent,
            GreyboxThemeFactory.CardVisualStyle.ComboFinisherFlame => GreyboxThemeFactory.GoldFlameAccent,
            GreyboxThemeFactory.CardVisualStyle.PurifyVermilion => GreyboxThemeFactory.VermilionPurifyBorder,
            GreyboxThemeFactory.CardVisualStyle.CorruptedBlood => GreyboxThemeFactory.CrimsonFlameAccent,
            GreyboxThemeFactory.CardVisualStyle.PollutionTainted => new Color("d68be0"),
            _ => muted
        };
        _badgeLabel.AddThemeColorOverride("font_color", badgeColor);

        _flavorLabel!.Text = flavorText;
        _flavorLabel.AddThemeColorOverride("font_color", muted);

        _playButton!.Disabled = !canPlay;
        _playButton.Text = canPlay ? "出牌" : "不可出";
    }

    private void EnsureStructure()
    {
        if (_headerLabel is not null)
        {
            return;
        }

        CustomMinimumSize = new Vector2(158, 146);
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 4);
        AddChild(vbox);

        _headerLabel = new Label
        {
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        _headerLabel.AddThemeFontSizeOverride("font_size", 14);
        vbox.AddChild(_headerLabel);

        _badgeLabel = new Label
        {
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        _badgeLabel.AddThemeFontSizeOverride("font_size", 11);
        vbox.AddChild(_badgeLabel);

        _flavorLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            ClipText = true,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MaxLinesVisible = 3
        };
        _flavorLabel.AddThemeFontSizeOverride("font_size", 11);
        vbox.AddChild(_flavorLabel);

        _playButton = new Button
        {
            Text = "出牌",
            FocusMode = FocusModeEnum.All,
            CustomMinimumSize = new Vector2(0, 26)
        };
        _playButton.AddThemeFontSizeOverride("font_size", 12);
        _playButton.Pressed += OnPlayPressed;
        vbox.AddChild(_playButton);
    }

    private void OnPlayPressed()
    {
        EmitSignal(SignalName.CardPlayRequested, _cardInstanceId);
    }
}
