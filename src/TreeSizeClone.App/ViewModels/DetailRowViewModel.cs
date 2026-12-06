using TreeSizeClone.App.Services;
using TreeSizeClone.App.Settings;
using TreeSizeClone.Model.Columns;
using TreeSizeClone.Scanner.Model;

namespace TreeSizeClone.App.ViewModels;

/// <summary>
/// 详情表的一行。即时列直接读 arena；高难度列返回占位（M2 由 ILazyCellProvider 填）。
/// 只对"当前选中目录的直接子项"实例化，量级受可见范围约束，不随整树膨胀。
/// </summary>
public sealed class DetailRowViewModel
{
    private readonly NodeArena _arena;
    private readonly int _nodeIndex;
    private string?[]? _lazyCache;

    public DetailRowViewModel(NodeArena arena, int nodeIndex)
    {
        _arena = arena;
        _nodeIndex = nodeIndex;
        ref readonly NodeData n = ref arena[nodeIndex];
        NodeIndex = nodeIndex;
        Name = arena.GetName(nodeIndex);
        IsFile = (n.Flags & NodeFlags.IsFile) != 0;
    }

    public int NodeIndex { get; }
    public string Name { get; }
    public bool IsFile { get; }

    public long SizeLogical => _arena[_nodeIndex].SizeLogical;
    public long SizeAllocated => _arena[_nodeIndex].SizeAllocated;
    public int FileCount => _arena[_nodeIndex].FileCount;
    public int FolderCount => _arena[_nodeIndex].ChildFolderCount;

    public string SizeDisplay => SizeFormatter.Format(SizeLogical, AppSettingsService.Instance.Current.UnitMode);
    public string AllocatedDisplay => SizeFormatter.Format(SizeAllocated, AppSettingsService.Instance.Current.UnitMode);

    public DateTime LastWrite =>
        DateTime.FromFileTimeUtc(_arena[_nodeIndex].LastWriteUtcTicks).ToLocalTime();

    public bool IsReparsePoint => (_arena[_nodeIndex].Flags & NodeFlags.ReparsePoint) != 0;
    public bool IsHardLinkDuplicate => (_arena[_nodeIndex].Flags & NodeFlags.HardLinkDuplicate) != 0;
    public bool HasError => (_arena[_nodeIndex].Flags & NodeFlags.HasError) != 0;
    public int Depth => _arena[_nodeIndex].Depth;

    public string Extension
    {
        get
        {
            int dot = Name.LastIndexOf('.');
            return IsFile && dot >= 0 && dot < Name.Length - 1
                ? Name[(dot + 1)..].ToLowerInvariant() : "";
        }
    }

    public string FullPath => _arena.BuildFullPath(_nodeIndex);

    public double PercentOfParent
    {
        get
        {
            ref readonly NodeData n = ref _arena[_nodeIndex];
            if (n.ParentIndex < 0) return 100.0;
            long parent = _arena[n.ParentIndex].SizeLogical;
            return parent <= 0 ? 0 : Math.Round(n.SizeLogical * 100.0 / parent, 2);
        }
    }

    /// <summary>高难度列统一占位，M2 接懒加载后替换。按列缓存，避免重复计算。索引即 ColumnId 数值。</summary>
    public string this[int columnId]
    {
        get
        {
            _lazyCache ??= new string?[ColumnCatalog.All.Count];
            return _lazyCache[columnId] ??= "—";
        }
    }
}
