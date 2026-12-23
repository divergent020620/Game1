using Godot;

/// <summary>
/// Clean 3-step onboarding tutorial modal explaining Qi (真气), 3-Stage Combos &amp; Parry Stagger,
/// and Insight 60 Dual-State / Wage Ledger. Automatically stays hidden in headless automated tests.
/// </summary>
public partial class TutorialOverlayControl : Control
{
    private static bool _shownOnceThisSession;

    private int _stepIndex;
    private Label? _stepTitle;
    private Label? _stepBody;
    private Button? _prevBtn;
    private Button? _nextBtn;
    private Button? _closeBtn;

    private static readonly (string Title, string Body)[] Steps =
    [
        (
            "第 1 / 3 步：真气与打牌操作",
            "• 左下角发光圆球为【真气】（每回合回满），每张卡牌左上角数字即为消耗的真气点数。\n" +
            "• 出牌方式：直接【左键拖拽】卡牌到敌人身上（单体牌会拉出红色瞄准箭头），非指向牌向上拖出即可释放；也可直接【单击卡牌】或按键盘 1~9 快出。\n" +
            "• 右键或 Esc 取消瞄准，按 E / 空格 结束回合，点击左下/右下牌堆随时查看抽牌堆与弃牌堆。"
        ),
        (
            "第 2 / 3 步：三段连招与定力破招",
            "• 三段连招：【一·起手】→ 点亮青色墨环【二·承接】→ 点亮炽金墨焰【三·收势】，触发单卡专属承接/收势收益与剑意、欠账结算。\n" +
            "• 有时主动断连更划算：比如为了先破敌方定力、柔/刚防反，或规避高窥真承接自伤。\n" +
            "• 敌人头顶预告完整意图：【快】用刚劲招架（刚破快），【刚】用柔劲招架（柔破刚）；打空定力触发「门户大开」，打断行动且本回合受伤害 +50%！"
        ),
        (
            "第 3 / 3 步：窥真 60 双态与讨薪账本",
            "• 顶栏【窥真值】达到 60 会撕开武侠画皮：怪物露出克苏鲁真容，青城牌异变为高风险高爆发，市井牌则觉醒「凡心定锚」。\n" +
            "• 破招或击敌会积攒右下角【工钱账本】怨念：拍出「核对账目」可一键焚毁手中【呓语】污染牌，并让下次攻击穿甲 +6 真伤！\n" +
            "• 爬塔途中客栈可休整或淬炼升级卡牌（+），鬼市可买牌、买丹药、删牌；局末回破庙打通奇经八脉与 12 点悟性配装。"
        ),
    ];

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        ZIndex = 120;
        Visible = false;

        var dim = new ColorRect { Color = new Color(0f, 0f, 0f, 0.68f) };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(620, 310) };
        card.AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreatePanelStyle(isCorruptedTier: false, highlighted: true));
        center.AddChild(card);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 12);
        card.AddChild(vbox);

        _stepTitle = new Label { Text = Steps[0].Title };
        _stepTitle.AddThemeFontSizeOverride("font_size", 18);
        _stepTitle.AddThemeColorOverride("font_color", GreyboxThemeFactory.GoldFlameAccent);
        vbox.AddChild(_stepTitle);

        _stepBody = new Label
        {
            Text = Steps[0].Body,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _stepBody.AddThemeFontSizeOverride("font_size", 14);
        _stepBody.AddThemeColorOverride("font_color", new Color("f4ece0"));
        vbox.AddChild(_stepBody);

        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 10);
        vbox.AddChild(footer);

        _prevBtn = new Button { Text = "上一步", CustomMinimumSize = new Vector2(96, 34) };
        _prevBtn.Pressed += () => { _stepIndex = Mathf.Max(0, _stepIndex - 1); RefreshStep(); };
        footer.AddChild(_prevBtn);

        _nextBtn = new Button { Text = "下一步", CustomMinimumSize = new Vector2(96, 34) };
        _nextBtn.Pressed += () => { _stepIndex = Mathf.Min(Steps.Length - 1, _stepIndex + 1); RefreshStep(); };
        footer.AddChild(_nextBtn);

        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        footer.AddChild(spacer);

        _closeBtn = new Button { Text = "明白了，开始讨薪", CustomMinimumSize = new Vector2(150, 34) };
        _closeBtn.Pressed += () => Visible = false;
        footer.AddChild(_closeBtn);

        RefreshStep();
    }

    public void ShowIfFirstTimeInteractive()
    {
        if (DisplayServer.GetName() == "headless" || _shownOnceThisSession) return;
        _shownOnceThisSession = true;
        OpenAtStep(0);
    }

    public void OpenAtStep(int step = 0)
    {
        _stepIndex = Mathf.Clamp(step, 0, Steps.Length - 1);
        RefreshStep();
        Visible = true;
    }

    private void RefreshStep()
    {
        if (_stepTitle is null || _stepBody is null || _prevBtn is null || _nextBtn is null) return;
        _stepTitle.Text = Steps[_stepIndex].Title;
        _stepBody.Text = Steps[_stepIndex].Body;
        _prevBtn.Disabled = _stepIndex == 0;
        _nextBtn.Disabled = _stepIndex >= Steps.Length - 1;
    }
}
