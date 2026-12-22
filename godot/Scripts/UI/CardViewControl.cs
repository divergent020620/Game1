using Godot;

/// <summary>
/// Interactive StS2-style greybox card widget:
/// Renders dual-state name (+ upgraded), cost, combo role badge, live dynamic colored mechanical
/// preview (buffed green / weakened red), hover lift, and left-click drag or click-to-play signals.
/// Strictly presentation-only: never mutates core state.
/// </summary>
public partial class CardViewControl : PanelContainer
{
    [Signal]
    public delegate void CardPlayRequestedEventHandler(int cardInstanceId);

    [Signal]
    public delegate void CardDragStartedEventHandler(int cardInstanceId, Vector2 globalPos);

    [Signal]
    public delegate void CardDragReleasedEventHandler(int cardInstanceId, Vector2 globalPos);

    [Signal]
    public delegate void CardHoveredEventHandler(int cardInstanceId, bool isHovered);

    private int _cardInstanceId;
    private bool _canPlay;
    private bool _isPointerDown;
    private bool _dragEmitted;
    private Vector2 _pointerDownPos;

    private Label? _headerLabel;
    private Label? _badgeLabel;
    private Label? _previewLabel;
    private Label? _flavorLabel;
    private Button? _playButton;

    public int CardInstanceId => _cardInstanceId;

    public GreyboxThemeFactory.CardVisualStyle CurrentVisualStyle { get; private set; } = GreyboxThemeFactory.CardVisualStyle.NormalPaper;

    public string DisplayedTitle { get; private set; } = string.Empty;

    public string DisplayedPreview { get; private set; } = string.Empty;

    public override void _Ready()
    {
        EnsureStructure();
        MouseEntered += OnMouseEnteredCard;
        MouseExited += OnMouseExitedCard;
    }

    public override void _ExitTree()
    {
        MouseEntered -= OnMouseEnteredCard;
        MouseExited -= OnMouseExitedCard;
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
        bool isCorruptedTier,
        string previewSummary = "",
        int previewDamage = 0,
        int baseDamage = 0,
        int previewBlock = 0,
        int baseBlock = 0,
        int hotkeyIndex = 0)
    {
        EnsureStructure();
        _cardInstanceId = instanceId;
        _canPlay = canPlay;
        CurrentVisualStyle = style;
        DisplayedTitle = name;
        DisplayedPreview = previewSummary;

        AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateCardStyle(style, isCorruptedTier));

        Color primary = GreyboxThemeFactory.GetCardTextColor(style, isCorruptedTier);
        Color muted = style == GreyboxThemeFactory.CardVisualStyle.PurifyVermilion
            ? new Color("ffe8d6")
            : GreyboxThemeFactory.GetMutedTextColor(isCorruptedTier);

        string keyPrefix = hotkeyIndex is >= 1 and <= 9 ? $"{hotkeyIndex}. " : string.Empty;
        _headerLabel!.Text = $"{keyPrefix}[{cost}费] {name}";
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

        // StS2 dynamic colored mechanical preview (green when buffed, red when weakened)
        _previewLabel!.Text = string.IsNullOrEmpty(previewSummary) ? flavorText : previewSummary;
        bool isBuffed = (previewDamage > baseDamage && baseDamage > 0) || (previewBlock > baseBlock && baseBlock > 0);
        bool isWeakened = (previewDamage < baseDamage && baseDamage > 0) || (previewBlock < baseBlock && baseBlock > 0);
        Color previewColor = isBuffed
            ? new Color("5ce07f")
            : isWeakened
                ? new Color("ff6b6b")
                : primary;
        _previewLabel.AddThemeColorOverride("font_color", previewColor);

        _flavorLabel!.Text = flavorText;
        _flavorLabel.AddThemeColorOverride("font_color", muted);
        TooltipText = $"{name} ({cost}费)\n{previewSummary}\n{flavorText}";

        _playButton!.Disabled = !canPlay;
        _playButton.Text = canPlay ? "拖拽 / 出牌" : "不可出";
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (!_canPlay) return;

        if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
        {
            if (mb.Pressed)
            {
                _isPointerDown = true;
                _dragEmitted = false;
                _pointerDownPos = GetGlobalMousePosition();
                EmitSignal(SignalName.CardDragStarted, _cardInstanceId, _pointerDownPos);
                AcceptEvent();
            }
            else if (_isPointerDown)
            {
                _isPointerDown = false;
                EmitSignal(SignalName.CardDragReleased, _cardInstanceId, GetGlobalMousePosition());
                AcceptEvent();
            }
        }
        else if (@event is InputEventMouseMotion && _isPointerDown && !_dragEmitted)
        {
            if (GetGlobalMousePosition().DistanceTo(_pointerDownPos) > 6f)
            {
                _dragEmitted = true;
            }
        }
    }

    private void OnMouseEnteredCard()
    {
        EmitSignal(SignalName.CardHovered, _cardInstanceId, true);
        if (DisplayServer.GetName() != "headless")
        {
            ZIndex = 20;
            PivotOffset = Size * 0.5f;
            Scale = new Vector2(1.06f, 1.06f);
        }
    }

    private void OnMouseExitedCard()
    {
        EmitSignal(SignalName.CardHovered, _cardInstanceId, false);
        if (DisplayServer.GetName() != "headless")
        {
            ZIndex = 0;
            Scale = Vector2.One;
        }
    }

    private void EnsureStructure()
    {
        if (_headerLabel is not null)
        {
            return;
        }

        CustomMinimumSize = new Vector2(154, 152);
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 3);
        AddChild(vbox);

        _headerLabel = new Label
        {
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        _headerLabel.AddThemeFontSizeOverride("font_size", 13);
        vbox.AddChild(_headerLabel);

        _badgeLabel = new Label
        {
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        _badgeLabel.AddThemeFontSizeOverride("font_size", 11);
        vbox.AddChild(_badgeLabel);

        _previewLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            ClipText = true,
            MaxLinesVisible = 2
        };
        _previewLabel.AddThemeFontSizeOverride("font_size", 12);
        vbox.AddChild(_previewLabel);

        _flavorLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            ClipText = true,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MaxLinesVisible = 2
        };
        _flavorLabel.AddThemeFontSizeOverride("font_size", 10);
        vbox.AddChild(_flavorLabel);

        _playButton = new Button
        {
            Text = "出牌",
            FocusMode = FocusModeEnum.All,
            CustomMinimumSize = new Vector2(0, 24)
        };
        _playButton.AddThemeFontSizeOverride("font_size", 11);
        _playButton.Pressed += OnPlayPressed;
        vbox.AddChild(_playButton);
    }

    private void OnPlayPressed()
    {
        EmitSignal(SignalName.CardPlayRequested, _cardInstanceId);
    }
}
