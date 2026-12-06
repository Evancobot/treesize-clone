using TreeSizeClone.Scanner.Model;

namespace TreeSizeClone.Model.Columns;

/// <summary>
/// 即时列取值：全部来自 arena，零 Win32 调用（计划 3.6）。
/// 返回统一的 CellValue，便于排序比较与显示格式化复用同一份数据。
/// </summary>
public readonly struct CellValue : IComparable<CellValue>
{
    public long Numeric { get; }
    public string? Text { get; }
    public bool IsText => Text is not null;

    private CellValue(long numeric, string? text)
    {
        Numeric = numeric;
        Text = text;
    }

    public static CellValue FromNumber(long value) => new(value, null);
    public static CellValue FromText(string value) => new(0, value);

    public int CompareTo(CellValue other)
    {
        if (IsText || other.IsText)
            return string.CompareOrdinal(Text, other.Text);
        return Numeric.CompareTo(other.Numeric);
    }
}

public static class CellReader
{
    public static CellValue Read(NodeArena arena, int nodeIndex, ColumnId column)
    {
        ref readonly NodeData n = ref arena[nodeIndex];
        switch (column)
        {
            case ColumnId.Name:
                return CellValue.FromText(arena.GetName(nodeIndex));
            case ColumnId.SizeLogical:
                return CellValue.FromNumber(n.SizeLogical);
            case ColumnId.SizeAllocated:
                return CellValue.FromNumber(n.SizeAllocated);
            case ColumnId.PercentOfParent:
                if (n.ParentIndex < 0) return CellValue.FromNumber(10000); // 根 = 100.00%
                long parentSize = arena[n.ParentIndex].SizeLogical;
                long basis = parentSize <= 0 ? 1 : parentSize;
                return CellValue.FromNumber(parentSize <= 0 ? 0 : n.SizeLogical * 10000 / basis);
            case ColumnId.FileCount:
                return CellValue.FromNumber(n.FileCount);
            case ColumnId.FolderCount:
                return CellValue.FromNumber(n.ChildFolderCount);
            case ColumnId.LastWriteTime:
                return CellValue.FromNumber(n.LastWriteUtcTicks);
            case ColumnId.FullPath:
                return CellValue.FromText(arena.BuildFullPath(nodeIndex));
            case ColumnId.Extension:
                return CellValue.FromText(GetExtension(arena.GetName(nodeIndex), n.Flags));
            case ColumnId.Depth:
                return CellValue.FromNumber(n.Depth);
            case ColumnId.IsReparsePoint:
                return CellValue.FromNumber((n.Flags & NodeFlags.ReparsePoint) != 0 ? 1 : 0);
            case ColumnId.IsHardLinkDuplicate:
                return CellValue.FromNumber((n.Flags & NodeFlags.HardLinkDuplicate) != 0 ? 1 : 0);
            case ColumnId.HasError:
                return CellValue.FromNumber((n.Flags & NodeFlags.HasError) != 0 ? 1 : 0);
            default:
                // 高难度列在 M1 无数据，返回空文本占位，由 LazyCellProvider 在 M2 填充
                return CellValue.FromText("");
        }
    }

    private static string GetExtension(string name, NodeFlags flags)
    {
        if ((flags & NodeFlags.IsFile) == 0) return "";
        int dot = name.LastIndexOf('.');
        return dot >= 0 && dot < name.Length - 1 ? name[(dot + 1)..].ToLowerInvariant() : "";
    }
}

/// <summary>
/// 高难度列懒加载入口（计划 3.6）。M1 只定义契约，M2 用 Win32 实现，
/// 且必须带缓存、只在用户展开该列/该可见行时触发，绝不在扫描期全量预取。
/// </summary>
public interface ILazyCellProvider
{
    bool Supports(ColumnId column);
    CellValue Load(NodeArena arena, int nodeIndex, ColumnId column);
}
