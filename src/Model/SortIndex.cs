using TreeSizeClone.Model.Columns;
using TreeSizeClone.Scanner.Model;

namespace TreeSizeClone.Model;

public enum SortDirection { Ascending, Descending }

/// <summary>
/// 列排序（计划 3.6）。排序键只预取一次到数组，再用内省排序排下标，
/// 避免比较器里反复回查 arena / 拼字符串。100 万节点目标 &lt;1s（验收 6.4）。
/// </summary>
public sealed class SortIndex
{
    private readonly NodeArena _arena;

    public SortIndex(NodeArena arena) => _arena = arena;

    /// <summary>对给定的一组节点下标按列排序，返回新数组（不修改入参）。</summary>
    public int[] Sort(IReadOnlyList<int> nodeIndices, ColumnId column, SortDirection direction)
    {
        int count = nodeIndices.Count;
        var sorted = new int[count];
        for (int i = 0; i < count; i++) sorted[i] = nodeIndices[i];

        bool numeric = ColumnCatalog.Get(column).IsNumeric;
        if (numeric)
        {
            long[] keys = new long[count];
            for (int i = 0; i < count; i++)
                keys[i] = CellReader.Read(_arena, nodeIndices[i], column).Numeric;
            Array.Sort(keys, sorted, new NumericComparer(direction));
        }
        else
        {
            // 文本键预取：字符串只在该列确为文本列时产生，排完即弃，不进节点常驻内存
            string[] keys = new string[count];
            for (int i = 0; i < count; i++)
            {
                CellValue v = CellReader.Read(_arena, nodeIndices[i], column);
                keys[i] = v.IsText ? v.Text ?? "" : v.Numeric.ToString();
            }
            Array.Sort(keys, sorted, new TextComparer(direction));
        }
        return sorted;
    }

    private readonly struct NumericComparer : IComparer<long>
    {
        private readonly int _sign;
        public NumericComparer(SortDirection d) => _sign = d == SortDirection.Ascending ? 1 : -1;
        public int Compare(long a, long b) => _sign * a.CompareTo(b);
    }

    private readonly struct TextComparer : IComparer<string>
    {
        private readonly int _sign;
        public TextComparer(SortDirection d) => _sign = d == SortDirection.Ascending ? 1 : -1;
        public int Compare(string? a, string? b) => _sign * string.CompareOrdinal(a, b);
    }
}
