using System.Collections.Generic;
using Godot;

/// <summary>
/// True Slay the Spire 2 style vertical card widget (no clunky "出牌" button):
/// Top circular Qi cost badge ("1气") + bold title -> 16:10 framed ink-wash Card Art with Dual-State Shader ->
/// Combo / Type ribbon -> complete legible Chinese RulesDescription (green buffed / red weakened).
/// Whole card hovers to lift + show keyword tooltips, drags with Bezier targeting arrow, or clicks to quick-play.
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
    private Vector2 _pointerDownPos;
    private Tween? _hoverTween;
    private float _restRotationDegrees;

    private PanelContainer? _qiBadgePanel;
    private Label? _qiCostLabel;
    private Label? _titleLabel;
    private TextureRect? _artRect;
    private Label? _badgeLabel;
    private PanelContainer? _rulesPlaque;
    private Label? _rulesLabel;

    public int CardInstanceId => _cardInstanceId;

    public GreyboxThemeFactory.CardVisualStyle CurrentVisualStyle { get; private set; } = GreyboxThemeFactory.CardVisualStyle.NormalPaper;

    public string DisplayedTitle { get; private set; } = string.Empty;

    public string DisplayedPreview { get; private set; } = string.Empty;

    public IReadOnlyList<string>? KeywordIds { get; private set; }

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
        int hotkeyIndex = 0,
        string rulesDescription = "",
        IReadOnlyList<string>? keywordIds = null,
        string cardId = "",
        string archetype = "NONE",
        string cardType = "ATTACK",
        bool isUltimate = false,
        bool isPollution = false,
        bool isPurifyAwakened = false,
        float mutationAmount = 0f)
    {
        EnsureStructure();
        _cardInstanceId = instanceId;
        _canPlay = canPlay;
        CurrentVisualStyle = style;
        DisplayedTitle = name;
        DisplayedPreview = string.IsNullOrEmpty(rulesDescription) ? previewSummary : rulesDescription;
        KeywordIds = keywordIds;

        AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateCardStyle(style, isCorruptedTier, cardType));
        Modulate = canPlay ? Colors.White : new Color(0.68f, 0.66f, 0.64f, 0.88f);
        MouseDefaultCursorShape = canPlay ? CursorShape.PointingHand : CursorShape.Arrow;

        Color primary = GreyboxThemeFactory.GetCardTextColor(style, isCorruptedTier);
        Color muted = style == GreyboxThemeFactory.CardVisualStyle.PurifyVermilion
            ? new Color("ffe8d6")
            : GreyboxThemeFactory.GetMutedTextColor(isCorruptedTier);

        // Top-left circular Qi cost badge matching QiOrbControl
        _qiBadgePanel!.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateQiBadgeStyle(canPlay, isCorruptedTier));
        _qiCostLabel!.Text = $"{cost}气";
        _qiCostLabel.AddThemeColorOverride("font_color", canPlay ? new Color("fff6db") : new Color("9e9890"));

        string keyPrefix = hotkeyIndex is >= 1 and <= 9 ? $"{hotkeyIndex}." : string.Empty;
        _titleLabel!.Text = $"{keyPrefix}{name}";
        _titleLabel.AddThemeColorOverride("font_color", primary);

        // Framed 16:10 Card Art with Dual-State Shader
        if (_artRect is not null)
        {
            _artRect.Texture = ArtAssetRegistry.GetCardTexture(cardId, archetype, cardType, isUltimate, isPollution);
            float mut = isCorruptedTier ? Mathf.Max(0.75f, mutationAmount) : mutationAmount * 0.35f;
            if (_artRect.Material is null)
            {
                _artRect.Material = ArtAssetRegistry.CreateDualStateMaterial(mut, isPurifyAwakened);
            }
            else
            {
                ArtAssetRegistry.UpdateDualStateMaterial(_artRect.Material, mut, isPurifyAwakened);
            }
        }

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

        string bodyText = !string.IsNullOrWhiteSpace(rulesDescription)
            ? rulesDescription
            : (!string.IsNullOrWhiteSpace(previewSummary) ? previewSummary : flavorText);
        _rulesLabel!.Text = bodyText;

        bool isBuffed = (previewDamage > baseDamage && baseDamage > 0) || (previewBlock > baseBlock && baseBlock > 0);
        bool isWeakened = (previewDamage < baseDamage && baseDamage > 0) || (previewBlock < baseBlock && baseBlock > 0);
        Color bodyColor = isBuffed
            ? new Color("52e587")
            : isWeakened
                ? new Color("ff7575")
                : primary;
        _rulesLabel.AddThemeColorOverride("font_color", bodyColor);

        TooltipText = $"{name}（消耗 {cost} 点真气）\n{bodyText}\n「{flavorText}」";
    }

    public void SetFanPose(float rotationDegrees)
    {
        _restRotationDegrees = rotationDegrees;
        if (DisplayServer.GetName() == "headless")
        {
            RotationDegrees = 0f;
            return;
        }
        PivotOffset = new Vector2(CustomMinimumSize.X * 0.5f, CustomMinimumSize.Y * 0.92f);
        RotationDegrees = rotationDegrees;
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (!_canPlay) return;

        if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
        {
            if (mb.Pressed)
            {
                _isPointerDown = true;
                _pointerDownPos = GetGlobalMousePosition();
                EmitSignal(SignalName.CardDragStarted, _cardInstanceId, _pointerDownPos);
                AcceptEvent();
            }
            else if (_isPointerDown)
            {
                _isPointerDown = false;
                Vector2 releasePos = GetGlobalMousePosition();
                if (releasePos.DistanceTo(_pointerDownPos) < 10f)
                {
                    // Quick click plays directly onto selected target / non-targeted play
                    EmitSignal(SignalName.CardDragReleased, _cardInstanceId, releasePos);
                    EmitSignal(SignalName.CardPlayRequested, _cardInstanceId);
                }
                else
                {
                    EmitSignal(SignalName.CardDragReleased, _cardInstanceId, releasePos);
                }
                AcceptEvent();
            }
        }
    }

    private void OnMouseEnteredCard()
    {
        EmitSignal(SignalName.CardHovered, _cardInstanceId, true);
        if (DisplayServer.GetName() != "headless")
        {
            ZIndex = 30;
            PivotOffset = new Vector2(Size.X * 0.5f, Size.Y * 0.90f);
            _hoverTween?.Kill();
            _hoverTween = CreateTween();
            _hoverTween.TweenProperty(this, "scale", new Vector2(1.12f, 1.12f), 0.10f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            _hoverTween.Parallel().TweenProperty(this, "rotation_degrees", 0f, 0.10f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        }
    }

    private void OnMouseExitedCard()
    {
        EmitSignal(SignalName.CardHovered, _cardInstanceId, false);
        if (DisplayServer.GetName() != "headless")
        {
            ZIndex = 0;
            _hoverTween?.Kill();
            _hoverTween = CreateTween();
            _hoverTween.TweenProperty(this, "scale", Vector2.One, 0.10f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            _hoverTween.Parallel().TweenProperty(this, "rotation_degrees", _restRotationDegrees, 0.10f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        }
    }

    private void EnsureStructure()
    {
        if (_titleLabel is not null) return;

        CustomMinimumSize = new Vector2(158, 212);
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;

        var vbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        vbox.AddThemeConstantOverride("separation", 3);
        AddChild(vbox);

        // Header Row: Qi Cost Orb Badge + Card Name
        var headerRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        headerRow.AddThemeConstantOverride("separation", 5);
        vbox.AddChild(headerRow);

        _qiBadgePanel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(32, 24),
            MouseFilter = MouseFilterEnum.Ignore
        };
        headerRow.AddChild(_qiBadgePanel);

        _qiCostLabel = new Label
        {
            Text = "1气",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _qiCostLabel.AddThemeFontSizeOverride("font_size", 12);
        _qiBadgePanel.AddChild(_qiCostLabel);

        _titleLabel = new Label
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _titleLabel.AddThemeFontSizeOverride("font_size", 13);
        headerRow.AddChild(_titleLabel);

        // 16:10 Card Art Illustration Frame
        _artRect = new TextureRect
        {
            Name = "CardArt",
            CustomMinimumSize = new Vector2(138, 66),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore
        };
        vbox.AddChild(_artRect);

        // Combo / Role Ribbon
        _badgeLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _badgeLabel.AddThemeFontSizeOverride("font_size", 11);
        vbox.AddChild(_badgeLabel);

        // Recessed Dark Ink Rules Plaque
        _rulesPlaque = new PanelContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _rulesPlaque.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateRulesPlaqueStyle());
        vbox.AddChild(_rulesPlaque);

        _rulesLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MaxLinesVisible = 6,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _rulesLabel.AddThemeFontSizeOverride("font_size", 13);
        _rulesPlaque.AddChild(_rulesLabel);
    }
}
