using System.Security.Cryptography;
using System.Text;

namespace WenJianLu.Core.Map;

public enum MapNodeType
{
    Combat,
    Elite,
    Encounter,
    Inn,
    Market,
    Boss
}

public sealed record MapNode(
    string NodeId,
    int Row,
    int Column,
    MapNodeType NodeType,
    IReadOnlyList<string> NextNodeIds,
    string? SpecialTag = null,
    string? BossId = null);

public sealed class ActMap
{
    private readonly Dictionary<string, MapNode> _nodesById;

    public ActMap(int act, ulong seed, int rowCount, string bossId, IReadOnlyList<MapNode> nodes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bossId);
        ArgumentNullException.ThrowIfNull(nodes);
        Act = act;
        Seed = seed;
        RowCount = rowCount;
        BossId = bossId;
        Nodes = Array.AsReadOnly(nodes.ToArray());
        _nodesById = Nodes.ToDictionary(n => n.NodeId, StringComparer.Ordinal);
    }

    public int Act { get; }
    public ulong Seed { get; }
    public int RowCount { get; }
    public string BossId { get; }
    public IReadOnlyList<MapNode> Nodes { get; }

    public MapNode GetNode(string nodeId) => _nodesById[nodeId];

    public bool TryGetNode(string nodeId, out MapNode? node) => _nodesById.TryGetValue(nodeId, out node);

    public IReadOnlyList<MapNode> GetRow(int row)
        => Nodes.Where(n => n.Row == row).OrderBy(n => n.Column).ToArray();

    public IReadOnlyList<MapNode> GetStartNodes() => GetRow(0);

    public MapNode GetBossNode() => Nodes.First(n => n.NodeType == MapNodeType.Boss);

    public static string GetNodeDisplayTitle(MapNode node, int insight, int threshold = 60)
    {
        bool corrupted = insight >= threshold;
        string baseTitle = node.NodeType switch
        {
            MapNodeType.Combat => corrupted ? "异化巡山战" : "青城门徒战",
            MapNodeType.Elite => corrupted ? "畸变执事战" : "内门精英战",
            MapNodeType.Encounter => corrupted ? "诡异奇遇(?)" : "江湖奇遇(?)",
            MapNodeType.Inn => corrupted ? "残灯破客栈" : "山道客栈",
            MapNodeType.Market => corrupted ? "阴森鬼市" : "山脚鬼市",
            MapNodeType.Boss => node.BossId == "boss_09_xuanjizi"
                ? (corrupted ? "关底：裂穹观星眼" : "关底：玄机子")
                : (corrupted ? "关底：千腕算盘客" : "关底：清风道长"),
            _ => node.NodeType.ToString()
        };

        if (string.Equals(node.SpecialTag, InkScrollMapGenerator.LaoWangHammerTag, StringComparison.Ordinal))
        {
            return $"{baseTitle}【铁锤暗印】";
        }
        return baseTitle;
    }

    public string ComputeMapHash()
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(Act);
            writer.Write(Seed);
            writer.Write(RowCount);
            writer.Write(BossId);
            writer.Write(Nodes.Count);
            foreach (var node in Nodes.OrderBy(n => n.Row).ThenBy(n => n.Column))
            {
                writer.Write(node.NodeId);
                writer.Write(node.Row);
                writer.Write(node.Column);
                writer.Write((int)node.NodeType);
                writer.Write(node.SpecialTag ?? string.Empty);
                writer.Write(node.BossId ?? string.Empty);
                writer.Write(node.NextNodeIds.Count);
                foreach (var next in node.NextNodeIds)
                {
                    writer.Write(next);
                }
            }
        }
        return Convert.ToHexStringLower(SHA256.HashData(stream.ToArray()));
    }
}
