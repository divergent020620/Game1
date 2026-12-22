using WenJianLu.Core.Rng;

namespace WenJianLu.Core.Map;

/// <summary>
/// Deterministic planar non-crossing DAG generator for Act 1 (13 rows: 0..11 + Row 12 Boss).
/// Strictly consumes only <see cref="DeterministicRng"/> (<c>MapRng</c>).
/// </summary>
public static class InkScrollMapGenerator
{
    public const int Act1RowCount = 13;
    public const string LaoWangHammerTag = "LAOWANG_HAMMER";

    private static readonly string[] Act1BossIds = ["boss_08_qingfeng", "boss_09_xuanjizi"];

    public static ActMap GenerateAct1(DeterministicRng mapRng, ulong seedForMetadata)
    {
        ArgumentNullException.ThrowIfNull(mapRng);

        string bossId = Act1BossIds[mapRng.NextInt(Act1BossIds.Length)];
        int[] rowWidths = new int[Act1RowCount];
        rowWidths[0] = 3;
        for (int r = 1; r <= 10; r++)
        {
            rowWidths[r] = mapRng.NextInt(2) == 0 ? 3 : 4;
        }
        rowWidths[11] = 3;
        rowWidths[12] = 1;

        var types = new MapNodeType[Act1RowCount][];
        var edges = new List<int>[Act1RowCount][];
        var tags = new string?[Act1RowCount][];

        for (int r = 0; r < Act1RowCount; r++)
        {
            int w = rowWidths[r];
            types[r] = new MapNodeType[w];
            edges[r] = new List<int>[w];
            tags[r] = new string?[w];
            for (int c = 0; c < w; c++)
            {
                edges[r][c] = new List<int>();
                types[r][c] = r switch
                {
                    0 => MapNodeType.Combat,
                    11 => MapNodeType.Inn,
                    12 => MapNodeType.Boss,
                    _ => RollMiddleRowNodeType(r, mapRng)
                };
            }
        }

        // Build strictly planar, monotone, fully connected edges between row r and r + 1.
        for (int r = 0; r < Act1RowCount - 1; r++)
        {
            int m = rowWidths[r];
            int n = rowWidths[r + 1];
            BuildPlanarEdges(m, n, edges[r], mapRng);
        }

        // Enforce no consecutive Elite->Elite or Inn->Inn along any edge.
        for (int r = 0; r < Act1RowCount - 2; r++)
        {
            for (int c = 0; c < rowWidths[r]; c++)
            {
                var parentType = types[r][c];
                if (parentType is not (MapNodeType.Elite or MapNodeType.Inn)) continue;
                foreach (int nextCol in edges[r][c])
                {
                    if (r + 1 == 11) continue; // Row 11 is always pre-boss Inn
                    if (types[r + 1][nextCol] == parentType)
                    {
                        types[r + 1][nextCol] = parentType == MapNodeType.Elite ? MapNodeType.Combat : MapNodeType.Encounter;
                    }
                }
            }
        }

        // Prevent Row 10 Inn adjacent to Row 11 pre-boss Inn.
        for (int c = 0; c < rowWidths[10]; c++)
        {
            if (types[10][c] == MapNodeType.Inn)
            {
                types[10][c] = MapNodeType.Combat;
            }
        }

        // Guarantee at least 1 Elite (rows 3..9) without violating consecutive Elite rule.
        if (!HasNodeTypeInRows(types, 3, 9, MapNodeType.Elite))
        {
            int targetRow = 5;
            types[targetRow][0] = MapNodeType.Elite;
            // Ensure no parent on row 4 or child on row 6 is Elite
            for (int c = 0; c < rowWidths[targetRow - 1]; c++)
                if (types[targetRow - 1][c] == MapNodeType.Elite) types[targetRow - 1][c] = MapNodeType.Combat;
            for (int c = 0; c < rowWidths[targetRow + 1]; c++)
                if (types[targetRow + 1][c] == MapNodeType.Elite) types[targetRow + 1][c] = MapNodeType.Combat;
        }

        // Guarantee at least 1 Market (rows 2..9).
        if (!HasNodeTypeInRows(types, 2, 9, MapNodeType.Market))
        {
            types[6][rowWidths[6] - 1] = MapNodeType.Market;
        }

        // Guarantee at least 1 Encounter in middle rows (3..8) and tag one with LAOWANG_HAMMER.
        var midEncounters = new List<(int Row, int Col)>();
        for (int r = 3; r <= 8; r++)
        {
            for (int c = 0; c < rowWidths[r]; c++)
            {
                if (types[r][c] == MapNodeType.Encounter)
                {
                    midEncounters.Add((r, c));
                }
            }
        }
        if (midEncounters.Count == 0)
        {
            int fallbackRow = 4;
            int fallbackCol = rowWidths[fallbackRow] / 2;
            types[fallbackRow][fallbackCol] = MapNodeType.Encounter;
            midEncounters.Add((fallbackRow, fallbackCol));
        }

        var chosenLaoWang = midEncounters[mapRng.NextInt(midEncounters.Count)];
        tags[chosenLaoWang.Row][chosenLaoWang.Col] = LaoWangHammerTag;

        // Assemble immutable MapNode list.
        var allNodes = new List<MapNode>();
        for (int r = 0; r < Act1RowCount; r++)
        {
            for (int c = 0; c < rowWidths[r]; c++)
            {
                string id = MakeNodeId(r, c);
                string[] nextIds = edges[r][c].OrderBy(x => x).Distinct().Select(nc => MakeNodeId(r + 1, nc)).ToArray();
                string? nodeBossId = r == Act1RowCount - 1 ? bossId : null;
                allNodes.Add(new MapNode(id, r, c, types[r][c], Array.AsReadOnly(nextIds), tags[r][c], nodeBossId));
            }
        }

        return new ActMap(1, seedForMetadata, Act1RowCount, bossId, allNodes);
    }

    private static string MakeNodeId(int row, int col) => $"r{row}_c{col}";

    private static bool HasNodeTypeInRows(MapNodeType[][] types, int minRow, int maxRow, MapNodeType target)
    {
        for (int r = minRow; r <= maxRow; r++)
        {
            foreach (var t in types[r])
            {
                if (t == target) return true;
            }
        }
        return false;
    }

    private static MapNodeType RollMiddleRowNodeType(int row, DeterministicRng rng)
    {
        int roll = rng.NextInt(100);
        if (roll < 45) return MapNodeType.Combat;
        if (roll < 70) return MapNodeType.Encounter;
        if (roll < 85 && row is >= 3 and <= 9) return MapNodeType.Elite;
        if (roll < 95 && row is >= 2 and <= 9) return MapNodeType.Market;
        if (row is >= 4 and <= 8) return MapNodeType.Inn;
        return MapNodeType.Combat;
    }

    /// <summary>
    /// Connects m nodes on row r to n nodes on row r+1 with strictly non-crossing monotone edges:
    /// every parent i gets a non-empty contiguous interval [start_i, end_i] where start_0 = 0,
    /// end_{m-1} = n-1, and end_{i-1} &lt;= start_i &lt;= end_{i-1} + 1.
    /// </summary>
    private static void BuildPlanarEdges(int m, int n, List<int>[] rowEdges, DeterministicRng rng)
    {
        if (n == 1)
        {
            for (int i = 0; i < m; i++) rowEdges[i].Add(0);
            return;
        }

        int prevEnd = 0;
        for (int i = 0; i < m; i++)
        {
            int remainingParentsAfter = m - 1 - i;
            int start;
            if (i == 0)
            {
                start = 0;
            }
            else
            {
                // Can either merge on prevEnd or advance to prevEnd + 1 (if within bounds).
                bool canAdvance = prevEnd + 1 < n;
                bool mustAdvance = (n - 1 - prevEnd) > remainingParentsAfter;
                if (mustAdvance && canAdvance)
                {
                    start = prevEnd + 1;
                }
                else if (canAdvance && rng.NextInt(100) < 70)
                {
                    start = prevEnd + 1;
                }
                else
                {
                    start = prevEnd;
                }
            }

            int end;
            if (i == m - 1)
            {
                end = n - 1;
            }
            else
            {
                // Max end must leave room so we don't exceed n-1; optional split to start + 1
                int maxEnd = Math.Min(n - 1, start + 1);
                end = (maxEnd > start && rng.NextInt(100) < 40) ? maxEnd : start;
            }

            for (int col = start; col <= end; col++)
            {
                rowEdges[i].Add(col);
            }
            prevEnd = end;
        }
    }
}
