using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using WenJianLu.Core.Map;

/// <summary>
/// StS2-style connected DAG map canvas: lays out Act 1 rows bottom-to-top with deterministic
/// horizontal jitter, draws ink path edges in _Draw(), highlights reachable branches on hover,
/// and mounts interactive node buttons. Pure Control + _Draw(), zero art assets.
/// </summary>
public partial class MapGraphControl : Control
{
    private const float RowSpacing = 74f;
    private const float TopPadding = 44f;
    private const float BottomPadding = 44f;
    private const float NodeWidth = 152f;
    private const float NodeHeight = 36f;

    private ActMap? _map;
    private HashSet<string> _selectable = new(StringComparer.Ordinal);
    private HashSet<string> _visited = new(StringComparer.Ordinal);
    private string? _currentNodeId;
    private string? _hoveredNodeId;
    private readonly Dictionary<string, Vector2> _nodeCenters = new(StringComparer.Ordinal);
    private readonly HashSet<string> _hoverReachable = new(StringComparer.Ordinal);
    private bool _corrupted;

    public void BindMap(
        ActMap map,
        IReadOnlyList<string> selectableNodeIds,
        IReadOnlyList<string> visitedNodeIds,
        string? currentNodeId,
        int insight,
        int insightThreshold,
        Action<string> onNodeSelected)
    {
        _map = map;
        _selectable = new HashSet<string>(selectableNodeIds, StringComparer.Ordinal);
        _visited = new HashSet<string>(visitedNodeIds, StringComparer.Ordinal);
        _currentNodeId = currentNodeId;
        _hoveredNodeId = null;
        _hoverReachable.Clear();
        _corrupted = insight >= insightThreshold;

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
                // Deterministic subtle organic offset so map feels like a hand-drawn ink scroll
                float jitter = ((node.Row * 37 + node.Column * 53) % 5 - 2) * 8f;
                float x = Mathf.Clamp(60f + baseFrac * usableWidth + jitter, NodeWidth * 0.5f + 12f, canvasWidth - NodeWidth * 0.5f - 12f);
                _nodeCenters[node.NodeId] = new Vector2(x, y);

                bool canSelect = _selectable.Contains(node.NodeId);
                bool wasVisited = _visited.Contains(node.NodeId);
                bool isCurrent = string.Equals(node.NodeId, _currentNodeId, StringComparison.Ordinal);

                string icon = node.NodeType switch
                {
                    MapNodeType.Combat => "⚔",
                    MapNodeType.Elite => "💀",
                    MapNodeType.Encounter => "❓",
                    MapNodeType.Inn => "🔥",
                    MapNodeType.Market => "💰",
                    MapNodeType.Boss => "👹",
                    _ => "·"
                };

                string marker = isCurrent ? "● " : wasVisited ? "✓ " : canSelect ? "▶ " : "";
                string title = ActMap.GetNodeDisplayTitle(node, insight, insightThreshold);

                var btn = new Button
                {
                    Text = $"{marker}{icon} {title}",
                    Disabled = !canSelect,
                    Position = new Vector2(x - NodeWidth * 0.5f, y - NodeHeight * 0.5f),
                    Size = new Vector2(NodeWidth, NodeHeight),
                    ClipText = true,
                    TooltipText = $"第 {r + 1} 层 · {title}"
                };
                btn.AddThemeFontSizeOverride("font_size", 12);

                string capturedId = node.NodeId;
                btn.Pressed += () => onNodeSelected(capturedId);
                btn.MouseEntered += () => OnNodeHoverChanged(capturedId, true);
                btn.MouseExited += () => OnNodeHoverChanged(capturedId, false);
                AddChild(btn);
            }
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
