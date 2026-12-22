using WenJianLu.Core.Map;
using WenJianLu.Core.Rng;
using Xunit;

namespace WenJianLu.Core.Tests.Map;

public sealed class InkScrollMapGeneratorTests
{
    [Fact]
    public void TwoHundredSeeds_SatisfyAllPlanarDagAndLaoWangInvariants()
    {
        for (ulong seed = 1; seed <= 200; seed++)
        {
            var rng = new RngContext(seed);
            var map = InkScrollMapGenerator.GenerateAct1(rng.MapRng, seed);

            Assert.Equal(1, map.Act);
            Assert.Equal(InkScrollMapGenerator.Act1RowCount, map.RowCount);
            Assert.Contains(map.BossId, new[] { "boss_08_qingfeng", "boss_09_xuanjizi" });

            // Row 0 all Combat, Row 11 all Inn, Row 12 single Boss
            var row0 = map.GetRow(0);
            Assert.NotEmpty(row0);
            Assert.All(row0, n => Assert.Equal(MapNodeType.Combat, n.NodeType));

            var row11 = map.GetRow(11);
            Assert.NotEmpty(row11);
            Assert.All(row11, n => Assert.Equal(MapNodeType.Inn, n.NodeType));

            var row12 = map.GetRow(12);
            Assert.Single(row12);
            Assert.Equal(MapNodeType.Boss, row12[0].NodeType);
            Assert.Equal(map.BossId, row12[0].BossId);

            // At least one LAOWANG_HAMMER Encounter in middle rows
            Assert.Contains(map.Nodes, n => n.NodeType == MapNodeType.Encounter && n.SpecialTag == InkScrollMapGenerator.LaoWangHammerTag);

            // Check connectivity, reachability, non-crossing edges, and no consecutive Elite/Inn
            for (int r = 0; r < map.RowCount - 1; r++)
            {
                var currentRow = map.GetRow(r);
                var nextRow = map.GetRow(r + 1);
                var incomingCounts = nextRow.ToDictionary(n => n.NodeId, _ => 0, StringComparer.Ordinal);
                var rowEdgePairs = new List<(int FromCol, int ToCol)>();

                foreach (var node in currentRow)
                {
                    Assert.NotEmpty(node.NextNodeIds); // no dead ends
                    foreach (var nextId in node.NextNodeIds)
                    {
                        var next = map.GetNode(nextId);
                        Assert.Equal(r + 1, next.Row);
                        incomingCounts[nextId]++;
                        rowEdgePairs.Add((node.Column, next.Column));

                        if (node.NodeType is MapNodeType.Elite or MapNodeType.Inn)
                        {
                            Assert.NotEqual(node.NodeType, next.NodeType);
                        }
                    }
                }

                // No unreachable nodes
                Assert.All(incomingCounts.Values, count => Assert.True(count >= 1));

                // Strictly planar (no crossing edges)
                for (int a = 0; a < rowEdgePairs.Count; a++)
                {
                    for (int b = a + 1; b < rowEdgePairs.Count; b++)
                    {
                        var (u1, v1) = rowEdgePairs[a];
                        var (u2, v2) = rowEdgePairs[b];
                        Assert.False(u1 < u2 && v1 > v2, $"Crossing edges on seed {seed} row {r}: ({u1}->{v1}) crosses ({u2}->{v2})");
                        Assert.False(u2 < u1 && v2 > v1, $"Crossing edges on seed {seed} row {r}: ({u2}->{v2}) crosses ({u1}->{v1})");
                    }
                }
            }
        }
    }

    [Fact]
    public void SameSeed_ProducesIdenticalMapHashAndDoesNotTouchDeckOrAiRng()
    {
        var rng1 = new RngContext(202604UL);
        var rng2 = new RngContext(202604UL);

        var deckBefore = rng1.DeckRng.GetState();
        var aiBefore = rng1.AiRng.GetState();

        var map1 = InkScrollMapGenerator.GenerateAct1(rng1.MapRng, 202604UL);
        var map2 = InkScrollMapGenerator.GenerateAct1(rng2.MapRng, 202604UL);

        Assert.Equal(map1.ComputeMapHash(), map2.ComputeMapHash());
        Assert.Equal(deckBefore, rng1.DeckRng.GetState());
        Assert.Equal(aiBefore, rng1.AiRng.GetState());
    }
}
