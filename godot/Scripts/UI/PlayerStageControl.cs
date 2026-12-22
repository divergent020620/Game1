using System.Linq;
using Godot;
using WenJianLu.Core.Domain;
using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;

/// <summary>
/// Left-side StS2 battle stage character figure: renders the Hero ink-wash portrait with dual-state Shader,
/// HP bar, Block shield, Sword Intent / Internal Injury / Parry tags, and Main/Sub KungFu medallions.
/// </summary>
public partial class PlayerStageControl : PanelContainer
{
    private TextureRect? _portraitRect;
    private ProgressBar? _hpBar;
    private Label? _hpLabel;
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

    public void PlayAttackLunge(bool fastMode)
    {
        if (DisplayServer.GetName() == "headless" || _portraitRect is null || !IsInsideTree()) return;
        float tIn = fastMode ? 0.05f : 0.09f;
        float tOut = fastMode ? 0.08f : 0.14f;
        _actionTween?.Kill();
        _actionTween = CreateTween();
        _actionTween.TweenProperty(_portraitRect, "position:x", 34f, tIn).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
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
        bool corrupted = snap.Player.IsCorruptedTier;
        float mutation = Mathf.Clamp(snap.Player.Insight / (float)Mathf.Max(1, snap.Player.InsightThreshold), 0f, 1f);

        AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateStageUnitStyle(corrupted, highlighted: false));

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
        string blockPart = snap.Player.Block > 0 ? $"  🛡 架势 {snap.Player.Block}" : string.Empty;
        _hpLabel!.Text = $"讨薪侠客  ❤ {snap.Player.Hp}/{snap.Player.MaxHp}{blockPart}";
        _hpLabel.AddThemeColorOverride("font_color", new Color("f7efe2"));

        string parries = snap.Player.ActiveParries.Count == 0
            ? string.Empty
            : " | " + string.Join(" ", snap.Player.ActiveParries.Select(p => p.Style == ParryStyle.Soft ? "柔破刚" : "刚破快"));
        string intentPart = snap.Player.SwordIntent > 0 ? $"剑意×{snap.Player.SwordIntent}" : "剑意 0";
        string injuryPart = snap.Player.InternalInjury > 0 ? $" | 内伤 {snap.Player.InternalInjury}" : string.Empty;
        _statusLabel!.Text = $"{intentPart}{injuryPart}{parries}";
        _statusLabel.AddThemeColorOverride("font_color", GreyboxThemeFactory.CyanInkAccent);

        string mainKf = snap.MainKungFu is { } mk
            ? $"主修:{mk.EffectiveName}({mk.Level}重)" + (mk.BreakthroughTarget > 0 ? $" {mk.BreakthroughProgress}/{mk.BreakthroughTarget}" : "")
            : "主修:无";
        string subKf = snap.SubKungFu is { } sk ? $" | 辅:{sk.EffectiveName}" : string.Empty;
        _kungFuLabel!.Text = mainKf + subKf;
        _kungFuLabel.AddThemeColorOverride("font_color", GreyboxThemeFactory.KungFuAwakenedAccent);
    }

    private void EnsureStructure()
    {
        if (_portraitRect is not null) return;

        CustomMinimumSize = new Vector2(238, 250);
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        SizeFlagsVertical = SizeFlags.ExpandFill;

        var vbox = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        vbox.AddThemeConstantOverride("separation", 4);
        AddChild(vbox);

        _portraitRect = new TextureRect
        {
            Name = "HeroPortrait",
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(210, 155),
            Texture = ArtAssetRegistry.GetHeroTexture()
        };
        vbox.AddChild(_portraitRect);

        _hpLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center, ClipText = true };
        _hpLabel.AddThemeFontSizeOverride("font_size", 13);
        vbox.AddChild(_hpLabel);

        _hpBar = new ProgressBar
        {
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(0, 10)
        };
        vbox.AddChild(_hpBar);

        _statusLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center, ClipText = true };
        _statusLabel.AddThemeFontSizeOverride("font_size", 11);
        vbox.AddChild(_statusLabel);

        _kungFuLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        _kungFuLabel.AddThemeFontSizeOverride("font_size", 11);
        vbox.AddChild(_kungFuLabel);
    }
}
