using Godot;

/// <summary>
/// Interactive greybox enemy widget showing dual-state name, HP, Block, BoneArmor, Posture,
/// Stagger/Vulnerable state, and current telegraphed intent.
/// </summary>
public partial class EnemyViewControl : PanelContainer
{
    [Signal]
    public delegate void EnemySelectedEventHandler(int enemyIndex);

    private int _enemyIndex;
    private Label? _nameLabel;
    private Label? _statsLabel;
    private Label? _postureLabel;
    private Label? _intentLabel;
    private Button? _selectButton;

    public int EnemyIndex => _enemyIndex;

    public string DisplayedName { get; private set; } = string.Empty;

    public override void _Ready()
    {
        EnsureStructure();
    }

    public override void _ExitTree()
    {
        if (_selectButton is not null && GodotObject.IsInstanceValid(_selectButton))
        {
            _selectButton.Pressed -= OnSelectPressed;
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
        int debt = 0)
    {
        EnsureStructure();
        _enemyIndex = enemyIndex;
        DisplayedName = effectiveName;

        AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreateEnemyCardStyle(isCorruptedTier, isSelected, isStunned));

        Color primary = GreyboxThemeFactory.GetPrimaryTextColor(isCorruptedTier);
        Color muted = GreyboxThemeFactory.GetMutedTextColor(isCorruptedTier);

        string aliveTag = hp <= 0 ? " [已击倒]" : (isSelected ? " [当前目标]" : string.Empty);
        _nameLabel!.Text = $"{effectiveName}{aliveTag}";
        _nameLabel.AddThemeColorOverride("font_color", isCorruptedTier ? GreyboxThemeFactory.CrimsonFlameAccent : primary);

        string boneText = boneArmor > 0 ? $" | 骨甲 {boneArmor}" : string.Empty;
        string injuryText = internalInjury > 0 ? $" | 内伤 {internalInjury}" : string.Empty;
        string debtText = debt > 0 ? $" | 欠账 {debt}" : string.Empty;
        _statsLabel!.Text = $"气血 {hp}/{maxHp} | 架势 {block}{boneText}{injuryText}{debtText}";
        _statsLabel.AddThemeColorOverride("font_color", debt > 0 ? GreyboxThemeFactory.DebtAccent : primary);

        string staggerTag = isStunned ? $" [门户大开·眩晕 易伤+50%({vulnerableTurns}T)]" : string.Empty;
        _postureLabel!.Text = $"定力 {posture}/{maxPosture}{staggerTag}";
        _postureLabel.AddThemeColorOverride("font_color", isStunned ? GreyboxThemeFactory.GoldFlameAccent : muted);

        _intentLabel!.Text = $"意图：{intentText}";
        _intentLabel.AddThemeColorOverride("font_color", isStunned ? GreyboxThemeFactory.GoldFlameAccent : primary);

        _selectButton!.Disabled = hp <= 0;
        _selectButton.Text = hp <= 0 ? "已阵亡" : (isSelected ? "已锁定目标" : "锁定为目标");
    }

    private void EnsureStructure()
    {
        if (_nameLabel is not null)
        {
            return;
        }

        CustomMinimumSize = new Vector2(260, 128);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 4);
        AddChild(vbox);

        _nameLabel = new Label
        {
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        _nameLabel.AddThemeFontSizeOverride("font_size", 15);
        vbox.AddChild(_nameLabel);

        _statsLabel = new Label
        {
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        _statsLabel.AddThemeFontSizeOverride("font_size", 13);
        vbox.AddChild(_statsLabel);

        _postureLabel = new Label
        {
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        _postureLabel.AddThemeFontSizeOverride("font_size", 12);
        vbox.AddChild(_postureLabel);

        _intentLabel = new Label
        {
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        _intentLabel.AddThemeFontSizeOverride("font_size", 12);
        vbox.AddChild(_intentLabel);

        _selectButton = new Button
        {
            Text = "锁定为目标",
            FocusMode = FocusModeEnum.All,
            CustomMinimumSize = new Vector2(0, 26)
        };
        _selectButton.AddThemeFontSizeOverride("font_size", 12);
        _selectButton.Pressed += OnSelectPressed;
        vbox.AddChild(_selectButton);
    }

    private void OnSelectPressed()
    {
        EmitSignal(SignalName.EnemySelected, _enemyIndex);
    }
}
