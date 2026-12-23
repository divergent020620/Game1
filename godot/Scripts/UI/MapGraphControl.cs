using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using WenJianLu.Core.Map;

/// <summary>
/// Ink-scroll connected DAG map canvas: lays out Act 1 rows bottom-to-top with deterministic
/// horizontal jitter, draws ink path edges in _Draw(), highlights reachable branches on hover,
/// exposes focus scroll target Y so selectable nodes are always framed in viewport, and uses
/// unified Chinese ink-seal node badges instead of crude Emoji.
/// </summary>
public partial class MapGraphControl : Control
{
    private const float RowSpacing = 74f;
    private const float TopPadding = 44f;
    private const float BottomPadding = 44f;
    private const float NodeWidth = 166f;
    private const float NodeHeight = 38f;

    private ActMap? _map;
    private HashSet<string> _selectable = new(StringComparer.Ordinal);
    private HashSet<string> _visited = new(StringComparer.Ordinal);
    private string? _currentNodeId;
    private string? _hoveredNodeId;
    private readonly Dictionary<string, Vector2> _nodeCenters = new(StringComparer.Ordinal);
    private readonly HashSet<string> _hoverReachable = new(StringComparer.Ordinal);
    private readonly HashSet<string> _leadsToHammer = new(StringComparer.Ordinal);
    private bool _corrupted;
    private Action<string>? _onHoverHintChanged;

    public float FocusScrollTargetY { get; private set; }

    public void BindMap(
        ActMap map,
        IReadOnlyList<string> selectableNodeIds,
        IReadOnlyList<string> visitedNodeIds,
        string? currentNodeId,
        int insight,
        int insightThreshold,
        Action<string> onNodeSelected,
        Action<string>? onHoverHintChanged = null)
    {
        _map = map;
        _selectable = new HashSet<string>(selectableNodeIds, StringComparer.Ordinal);
        _visited = new HashSet<string>(visitedNodeIds, StringComparer.Ordinal);
        _currentNodeId = currentNodeId;
        _hoveredNodeId = null;
        _hoverReachable.Clear();
        _corrupted = insight >= insightThreshold;
        _onHoverHintChanged = onHoverHintChanged;

        ComputeNodesLeadingToHammer(map);

        foreach (Node child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }

        _nodeCenters.Clear();

        float canvasWidth = Mathf.Max(820f, Size.X > 100f ? Size.X : 960f);
        float canvasHeight = TopPadding + BottomPadding + (map.RowCount - 1) * RowSpacing + NodeHeight;
        CustomMinimumSize = new Vector2(canvasWidth, canvasHeight);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;

        // Compute deterministic node centers from Row 0 (bottom) to Row 12 (top Boss)
        for (int r = 0; r < map.RowCount; r++)
        {
            IReadOnlyList<MapNode> rowNodes = map.GetRow(r);
            float y = TopPadding + (map.RowCount - 1 - r) * RowSpacing + NodeHeight * 0.5f;
            float usableWidth = canvasWidth - 120f;

            for (int i = 0; i < rowNodes.Count; i++)
            {
                MapNode node = rowNodes[i];
                float baseFrac = rowNodes.Count == 1 ? 0.5f : (i + 0.5f) / rowNodes.Count;
                float jitter = ((node.Row * 37 + node.Column * 53) % 5 - 2) * 8f;
                float x = Mathf.Clamp(60f + baseFrac * usableWidth + jitter, NodeWidth * 0.5f + 12f, canvasWidth - NodeWidth * 0.5f - 12f);
                _nodeCenters[node.NodeId] = new Vector2(x, y);

                bool canSelect = _selectable.Contains(node.NodeId);
                bool wasVisited = _visited.Contains(node.NodeId);
                bool isCurrent = string.Equals(node.NodeId, _currentNodeId, StringComparison.Ordinal);
                bool isHammerNode = string.Equals(node.SpecialTag, InkScrollMapGenerator.LaoWangHammerTag, StringComparison.Ordinal);

                string seal = isHammerNode ? "〔工棚〕" : node.NodeType switch
                {
                    MapNodeType.Combat => "〔战〕",
                    MapNodeType.Elite => "〔英〕",
                    MapNodeType.Encounter => "〔遇〕",
                    MapNodeType.Inn => "〔栈〕",
                    MapNodeType.Market => "〔市〕",
                    MapNodeType.Boss => "〔首领〕",
                    _ => "〔途〕"
                };

                string marker = isCurrent ? "● " : wasVisited ? "✓ " : canSelect ? "▸ " : "";
                string title = ActMap.GetNodeDisplayTitle(node, insight, insightThreshold);
                string routeClue = !wasVisited && _leadsToHammer.Contains(node.NodeId) && !isHammerNode
                    ? "\n有挑夫说，沿这条山路往后山走，工棚还在响夯。"
                    : string.Empty;

                var btn = new Button
                {
                    Name = canSelect ? $"SelectableNode_{node.NodeId}" : $"MapNode_{node.NodeId}",
                    Text = $"{marker}{seal} {title}",
                    Disabled = !canSelect,
                    Position = new Vector2(x - NodeWidth * 0.5f, y - NodeHeight * 0.5f),
                    Size = new Vector2(NodeWidth, NodeHeight),
                    ClipText = true,
                    TooltipText = $"第 {r + 1} 层 · {title}{routeClue}"
                };
                btn.AddThemeFontSizeOverride("font_size", 12);
                ApplyNodeButtonStyle(btn, node.NodeType, canSelect, wasVisited, isCurrent, isHammerNode);

                string capturedId = node.NodeId;
                string capturedHint = BuildNodeHoverHint(node, title, r + 1, canSelect, isHammerNode);
                btn.Pressed += () => onNodeSelected(capturedId);
                btn.MouseEntered += () =>
                {
                    OnNodeHoverChanged(capturedId, true);
                    _onHoverHintChanged?.Invoke(capturedHint);
                };
                btn.MouseExited += () =>
                {
                    OnNodeHoverChanged(capturedId, false);
                    _onHoverHintChanged?.Invoke(string.Empty);
                };
                AddChild(btn);
            }
        }

        // Compute ideal scroll anchor so selectable row (plus 2 rows preview above) is framed cleanly
        if (selectableNodeIds.Count > 0 && _nodeCenters.TryGetValue(selectableNodeIds[0], out Vector2 selCenter))
        {
            FocusScrollTargetY = selCenter.Y;
        }
        else if (_currentNodeId is not null && _nodeCenters.TryGetValue(_currentNodeId, out Vector2 curCenter))
        {
            FocusScrollTargetY = curCenter.Y;
        }
        else
        {
            FocusScrollTargetY = canvasHeight;
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_map is null) return;

        Color dimEdge = _corrupted ? new Color("5a444d", 0.55f) : new Color("7d7463", 0.55f);
        Color activeEdge = new Color("d9b45b", 0.95f);
        Color visitedEdge = new Color("63c7b2", 0.95f);
        Color hoverEdge = new Color("f06c5b", 0.95f);

        foreach (MapNode node in _map.Nodes)
        {
            if (!_nodeCenters.TryGetValue(node.NodeId, out Vector2 from)) continue;

            foreach (string nextId in node.NextNodeIds)
            {
                if (!_nodeCenters.TryGetValue(nextId, out Vector2 to)) continue;

                bool bothVisited = _visited.Contains(node.NodeId) && _visited.Contains(nextId);
                bool isNextSelectable = string.Equals(node.NodeId, _currentNodeId, StringComparison.Ordinal)
                    && _selectable.Contains(nextId);
                bool isHoverChain = _hoveredNodeId is not null
                    && _hoverReachable.Contains(node.NodeId)
                    && _hoverReachable.Contains(nextId);

                Color color = isHoverChain ? hoverEdge
                    : isNextSelectable ? activeEdge
                    : bothVisited ? visitedEdge
                    : dimEdge;
                float width = (isNextSelectable || bothVisited || isHoverChain) ? 3.2f : 1.8f;

                DrawDashedOrSolidLine(from, to, color, width, dashed: !bothVisited && !isNextSelectable);
            }
        }
    }

    private void ComputeNodesLeadingToHammer(ActMap map)
    {
        _leadsToHammer.Clear();
        var hammerNodes = map.Nodes.Where(n => string.Equals(n.SpecialTag, InkScrollMapGenerator.LaoWangHammerTag, StringComparison.Ordinal)).ToList();
        if (hammerNodes.Count == 0) return;

        var parents = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (MapNode n in map.Nodes)
        {
            foreach (string next in n.NextNodeIds)
            {
                if (!parents.TryGetValue(next, out List<string>? list))
                {
                    list = new List<string>();
                    parents[next] = list;
                }
                list.Add(n.NodeId);
            }
        }

        var queue = new Queue<string>();
        foreach (MapNode h in hammerNodes)
        {
            _leadsToHammer.Add(h.NodeId);
            queue.Enqueue(h.NodeId);
        }

        while (queue.Count > 0)
        {
            string cur = queue.Dequeue();
            if (!parents.TryGetValue(cur, out List<string>? plist)) continue;
            foreach (string p in plist)
            {
                if (_leadsToHammer.Add(p))
                {
                    queue.Enqueue(p);
                }
            }
        }
    }

    private string BuildNodeHoverHint(MapNode node, string title, int floor, bool canSelect, bool isHammerNode)
    {
        string desc = isHammerNode
            ? "后山塌方工棚：有挑夫说，那里夜里还在响夯。可追查老王下落。"
            : node.NodeType switch
            {
                MapNodeType.Combat => "普通遭遇战：可获盘缠、招式三选一，并有几率掉丹药。",
                MapNodeType.Elite => "精英死斗：敌手凶悍，胜出可获丰厚盘缠与关键补强。",
                MapNodeType.Encounter => "山道奇遇：审慎抉择，所作所为会影响线索与窥真走向。",
                MapNodeType.Inn => "山道客栈：可歇脚回血、淬炼升级招式（+）或散功重修。",
                MapNodeType.Market => "鬼市暗集：可买招式、购丹药，或花盘缠精简牌库。",
                MapNodeType.Boss => "第一幕关底：青城执事坐镇，拿出欠条讨个公道。",
                _ => string.Empty
            };

        string hammerLead = !isHammerNode && _leadsToHammer.Contains(node.NodeId)
            ? "  |  ▸ 此路通往后山工棚（有挑夫说还在响夯）"
            : string.Empty;
        string stateTag = canSelect ? "【可前往】" : "【预览】";
        return $"{stateTag} 第 {floor} 层 · {title} — {desc}{hammerLead}";
    }

    private void ApplyNodeButtonStyle(Button btn, MapNodeType type, bool canSelect, bool wasVisited, bool isCurrent, bool isHammer)
    {
        Color bg = isCurrent
            ? new Color("3d2224")
            : canSelect
                ? (isHammer ? new Color("38291a") : new Color("28221c"))
                : wasVisited
                    ? new Color("1d2926", 0.85f)
                    : new Color("171412", 0.78f);

        Color border = isCurrent
            ? new Color("d94f3d")
            : canSelect
                ? (isHammer ? new Color("f0a848") : new Color("e2c06b"))
                : wasVisited
                    ? new Color("5bb8a5", 0.7f)
                    : type == MapNodeType.Boss
                        ? new Color("b04a3e", 0.8f)
                        : new Color("5a5146", 0.65f);

        var normal = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = canSelect || isCurrent ? 2 : 1,
            BorderWidthTop = canSelect || isCurrent ? 2 : 1,
            BorderWidthRight = canSelect || isCurrent ? 2 : 1,
            BorderWidthBottom = canSelect || isCurrent ? 2 : 1,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
            ContentMarginLeft = 8,
            ContentMarginRight = 8
        };

        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = new Color("3b3124");
        hover.BorderColor = new Color("ffd479");

        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", hover);
        btn.AddThemeStyleboxOverride("disabled", normal);
        btn.AddThemeColorOverride("font_color", canSelect ? new Color("fff3d4") : new Color("b8ae9e"));
        btn.AddThemeColorOverride("font_hover_color", new Color("ffffff"));
        btn.AddThemeColorOverride("font_disabled_color", wasVisited ? new Color("89d1c2") : new Color("8c8376"));
    }

    private void OnNodeHoverChanged(string nodeId, bool entered)
    {
        _hoveredNodeId = entered ? nodeId : null;
        _hoverReachable.Clear();
        if (entered && _map is not null)
        {
            var queue = new Queue<string>();
            queue.Enqueue(nodeId);
            _hoverReachable.Add(nodeId);
            while (queue.Count > 0)
            {
                string id = queue.Dequeue();
                MapNode node = _map.GetNode(id);
                foreach (string next in node.NextNodeIds)
                {
                    if (_hoverReachable.Add(next))
                    {
                        queue.Enqueue(next);
                    }
                }
            }
        }
        QueueRedraw();
    }

    private void DrawDashedOrSolidLine(Vector2 from, Vector2 to, Color color, float width, bool dashed)
    {
        if (!dashed)
        {
            DrawLine(from, to, color, width, antialiased: true);
            return;
        }

        const int dashes = 6;
        for (int i = 0; i < dashes; i++)
        {
            float t0 = i / (float)dashes;
            float t1 = (i + 0.58f) / dashes;
            DrawLine(from.Lerp(to, t0), from.Lerp(to, t1), color, width, antialiased: true);
        }
    }
}
