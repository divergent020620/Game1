using System.Collections.Generic;
using Godot;

/// <summary>
/// StS2-style dynamic keyword tooltip stack shown when hovering cards or enemy intents.
/// </summary>
public partial class KeywordTooltipPanel : PanelContainer
{
    private static readonly Dictionary<string, (string Title, string Body)> Definitions = new()
    {
        ["QI"] = ("真气（费用）", "打出卡牌所需的内力资源，对应左下角发光真气球；每回合自动回满。"),
        ["OPENER"] = ("【一·起手】三段连招 ①", "连招起点。打出后点亮手牌中的【二·承接】牌（青色墨环）。"),
        ["CHAINER"] = ("【二·承接】三段连招 ②", "在【起手】后打出触发该牌专属承接效果，并点亮【三·收势】牌（炽金墨焰）。"),
        ["FINISHER"] = ("【三·收势】三段连招 ③", "在【承接】后打出触发该牌专属收势收益，并结算剑意或欠账（破招「门户大开」可享 +50% 易伤）。"),
        ["SOFT_PARRY"] = ("【柔劲招架 · 柔破刚】", "抵挡敌人【刚】字重击时自动反震并大幅削减其定力。"),
        ["HARD_PARRY"] = ("【刚劲招架 · 刚破快】", "抵挡敌人【快】字连击时强行震断其攻势并削减定力。"),
        ["SWORD_INTENT"] = ("【剑意】青城资源", "积攒剑意层数，打出【收势】牌时消耗全部剑意造成高额额外伤害。"),
        ["DEBT"] = ("【欠账】市井讨薪", "标记敌人欠下的血债；用【收势】或工钱账本清算可造成无视架势的真伤。"),
        ["INSIGHT"] = ("【窥真值 · 60 阈值】", "窥真达到 60 撕开画皮：青城牌异变为高风险高爆发，市井牌触发「凡心定锚」觉醒。"),
        ["POLLUTION"] = ("【污染牌 · 呓语/活卵】", "回合末滞留手牌会扣血并推高窥真；使用右下「核对账目」可一键焚毁！"),
        ["EXHAUST"] = ("【消耗】", "打出后移出本场战斗进入消耗堆，不再循环洗回抽牌堆。"),
    };

    private VBoxContainer? _vbox;

    public override void _Ready()
    {
        Visible = false;
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = 96;
        CustomMinimumSize = new Vector2(270, 0);

        AddThemeStyleboxOverride("panel", GreyboxThemeFactory.CreatePanelStyle(isCorruptedTier: true, highlighted: true));
        _vbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _vbox.AddThemeConstantOverride("separation", 6);
        AddChild(_vbox);
    }

    public void ShowKeywords(IReadOnlyList<string>? keywordIds, Vector2 anchorGlobalPos, Vector2 viewportSize)
    {
        if (_vbox is null || keywordIds is null || keywordIds.Count == 0 || DisplayServer.GetName() == "headless")
        {
            Visible = false;
            return;
        }

        foreach (Node child in _vbox.GetChildren())
        {
            _vbox.RemoveChild(child);
            child.QueueFree();
        }

        int shown = 0;
        foreach (string id in keywordIds)
        {
            if (shown >= 4) break;
            if (!Definitions.TryGetValue(id, out var def)) continue;

            var titleLbl = new Label { Text = def.Title, MouseFilter = MouseFilterEnum.Ignore };
            titleLbl.AddThemeFontSizeOverride("font_size", 12);
            titleLbl.AddThemeColorOverride("font_color", GreyboxThemeFactory.GoldFlameAccent);
            _vbox.AddChild(titleLbl);

            var bodyLbl = new Label
            {
                Text = def.Body,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = MouseFilterEnum.Ignore
            };
            bodyLbl.AddThemeFontSizeOverride("font_size", 11);
            bodyLbl.AddThemeColorOverride("font_color", new Color("ebe3d5"));
            _vbox.AddChild(bodyLbl);
            shown++;
        }

        if (shown == 0)
        {
            Visible = false;
            return;
        }

        Visible = true;
        float panelW = 280f;
        float x = anchorGlobalPos.X + 165f;
        if (x + panelW > viewportSize.X - 12f) x = Mathf.Max(12f, anchorGlobalPos.X - panelW - 14f);
        float y = Mathf.Clamp(anchorGlobalPos.Y - 120f, 56f, Mathf.Max(56f, viewportSize.Y - 260f));
        GlobalPosition = new Vector2(x, y);
    }

    public void HideKeywords() => Visible = false;
}
