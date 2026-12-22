using System.Linq;
using Godot;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;

/// <summary>
/// Borderless Slay the Spire 2 left-side Hero figure standing directly on the battleground floor
/// with a soft elliptical ground shadow, transparent ink-wash cutout + dual-state Shader,
/// compact crimson HP bar with centered numeric overlay, and subtle KungFu/status tags.
/// </summary>
public partial class PlayerStageControl : PanelContainer
{
    private TextureRect? _portraitRect;
    private ProgressBar? _hpBar;
    private Label? _hpOverlayLabel;
    private Label? _nameLabel;
    private Label? _statusLabel;
    private Label? _kungFuLabel;
    private float _idleTime;
    private Tween? _actionTween;

    public string DisplayedKungFuText => _kungFuLabel?.Text ?? string.Empty;

    public override void _Ready()
    {
        EnsureStructure();
    }

    public override void _Process(double delta)
    {
        if (DisplayServer.GetName() == "headless" || _portraitRect is null) return;
        _idleTime += (float)delta;
        _portraitRect.PivotOffset = new Vector2(_portraitRect.Size.X * 0.5f, _portraitRect.Size.Y);
        float breath = Mathf.Sin(_idleTime * 2.1f);
        _portraitRect.Scale = new Vector2(1f - breath * 0.01f, 1f + breath * 0.022f);
    }

    public override void _Draw()
    {
        if (_portraitRect is null) return;
        Vector2 center = new Vector2(Size.X * 0.5f, _portraitRect.Position.Y + _portraitRect.Size.Y - 6f);
        DrawGroundShadow(center, 74f, 16f);
    }

    public void PlayAttackLunge(bool fastMode)
    {
        if (DisplayServer.GetName() == "headless" || _portraitRect is null || !IsInsideTree()) return;
        float tIn = fastMode ? 0.05f : 0.09f;
        float tOut = fastMode ? 0.08f : 0.14f;
        _actionTween?.Kill();
        _actionTween = CreateTween();
        _actionTween.TweenProperty(_portraitRect, "position:x", 36f, tIn).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        _actionTween.TweenProperty(_portraitRect, "position:x", 0f, tOut).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
    }

    public void PlayHitReaction(bool blocked, bool fastMode)
    {
        if (DisplayServer.GetName() == "headless" || _portraitRect is null || !IsInsideTree()) return;
        float step = fastMode ? 0.03f : 0.05f;
        Color flash = blocked ? new Color("5ce1d6") : new Color("ff5c5c");
        _actionTween?.Kill();
        _actionTween = CreateTween();
        _actionTween.TweenProperty(_portraitRect, "modulate", flash, step);
        if (!blocked)
        {
            _actionTween.Parallel().TweenProperty(_portraitRect, "position:x", -14f, step);
            _actionTween.TweenProperty(_portraitRect, "position:x", 10f, step);
            _actionTween.TweenProperty(_portraitRect, "position:x", -5f, step);
            _actionTween.TweenProperty(_portraitRect, "position:x", 0f, step);
        }
        _actionTween.TweenProperty(_portraitRect, "modulate", Colors.White, step * 1.5f);
    }

    public void Bind(CombatSnapshot snap)
    {
        EnsureStructure();
        float mutation = Mathf.Clamp(snap.Player.Insight / (float)Mathf.Max(1, snap.Player.InsightThreshold), 0f, 1f);

        AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateTransparentStyle());

        if (_portraitRect is not null)
        {
            if (_portraitRect.Texture is null)
            {
                _portraitRect.Texture = ArtAssetRegistry.GetHeroTexture();
            }
            if (_portraitRect.Material is null)
            {
                _portraitRect.Material = ArtAssetRegistry.CreateDualStateMaterial(mutation, purifyMode: false);
            }
            else
            {
                ArtAssetRegistry.UpdateDualStateMaterial(_portraitRect.Material, mutation, purifyMode: false);
            }
        }

        _hpBar!.MaxValue = Mathf.Max(1, snap.Player.MaxHp);
        _hpBar.Value = snap.Player.Hp;
        string blockPart = snap.Player.Block > 0 ? $"  🛡 {snap.Player.Block}" : string.Empty;
        _hpOverlayLabel!.Text = $"{snap.Player.Hp} / {snap.Player.MaxHp}{blockPart}";
        _hpOverlayLabel.AddThemeColorOverride("font_color", Colors.White);

        _nameLabel!.Text = "讨薪侠客";
        _nameLabel.AddThemeColorOverride("font_color", new Color("f7efe2"));

        string parries = snap.Player.ActiveParries.Count == 0
            ? string.Empty
            : " · " + string.Join(" ", snap.Player.ActiveParries.Select(p => p.Style == ParryStyle.Soft ? "柔破刚" : "刚破快"));
        string intentPart = snap.Player.SwordIntent > 0 ? $"剑意×{snap.Player.SwordIntent}" : "剑意 0";
        string injuryPart = snap.Player.InternalInjury > 0 ? $" · 内伤 {snap.Player.InternalInjury}" : string.Empty;
        _statusLabel!.Text = $"{intentPart}{injuryPart}{parries}";
        _statusLabel.AddThemeColorOverride("font_color", GreyboxThemeFactory.CyanInkAccent);

        string mainKf = snap.MainKungFu is { } mk
            ? $"主修:{mk.EffectiveName}({mk.Level}重)" + (mk.BreakthroughTarget > 0 ? $" {mk.BreakthroughProgress}/{mk.BreakthroughTarget}" : "")
            : "主修:无";
        string subKf = snap.SubKungFu is { } sk ? $" | 辅:{sk.EffectiveName}" : string.Empty;
        _kungFuLabel!.Text = mainKf + subKf;
        _kungFuLabel.AddThemeColorOverride("font_color", GreyboxThemeFactory.KungFuAwakenedAccent);
        QueueRedraw();
    }

    private void DrawGroundShadow(Vector2 center, float rx, float ry)
    {
        for (int ring = 3; ring >= 1; ring--)
        {
            float scale = ring / 3f;
            float alpha = ring == 1 ? 0.42f : (ring == 2 ? 0.24f : 0.12f);
            DrawEllipse(center, rx * scale, ry * scale, new Color(0f, 0f, 0f, alpha));
        }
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

    private void EnsureStructure()
    {
        if (_portraitRect is not null) return;

        AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateTransparentStyle());
        CustomMinimumSize = new Vector2(246, 278);
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        SizeFlagsVertical = SizeFlags.ShrinkEnd;

        var vbox = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.End };
        vbox.AddThemeConstantOverride("separation", 3);
        AddChild(vbox);

        _portraitRect = new TextureRect
        {
            Name = "HeroPortrait",
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(220, 200),
            Texture = ArtAssetRegistry.GetHeroTexture()
        };
        vbox.AddChild(_portraitRect);

        _nameLabel = CreateShadowedLabel(13);
        vbox.AddChild(_nameLabel);

        // Compact 176px centered crimson HP bar with overlaid numeric readout
        var hpWrap = new Control
        {
            CustomMinimumSize = new Vector2(176, 17),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter
        };
        vbox.AddChild(hpWrap);

        _hpBar = new ProgressBar
        {
            ShowPercentage = false,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _hpBar.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _hpBar.AddThemeStyleboxOverride("background", GreyboxThemeFactory.CreateProgressBarTrackStyle());
        _hpBar.AddThemeStyleboxOverride("fill", GreyboxThemeFactory.CreateProgressBarFillStyle(new Color("c92a35")));
        hpWrap.AddChild(_hpBar);

        _hpOverlayLabel = CreateShadowedLabel(11);
        _hpOverlayLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _hpOverlayLabel.VerticalAlignment = VerticalAlignment.Center;
        hpWrap.AddChild(_hpOverlayLabel);

        _statusLabel = CreateShadowedLabel(11);
        vbox.AddChild(_statusLabel);

        _kungFuLabel = CreateShadowedLabel(11);
        _kungFuLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        vbox.AddChild(_kungFuLabel);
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
