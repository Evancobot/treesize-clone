using System.Collections.ObjectModel;
using TreeSizeClone.Scanner.Model;

namespace TreeSizeClone.App.ViewModels;

/// <summary>
/// 树节点包装。M0 用普通 ObservableCollection 先打通；
/// M1 会换成自绘 DrawingVisual 的虚拟化列表（计划 3.5）。
/// 子节点惰性加载，展开时才从 arena 取，避免百万节点一次性建 UI 对象。
/// </summary>
public sealed class TreeNodeViewModel : ObservableObject
{
    private readonly NodeArena _arena;
    private bool _childrenLoaded;
    private bool _isExpanded;
    private bool _isSelected;

    public TreeNodeViewModel(NodeArena arena, int index)
    {
        _arena = arena;
        Index = index;
        Children = new ObservableCollection<TreeNodeViewModel>();
        ref readonly NodeData data = ref arena[index];
        Name = arena.GetName(index);
        SizeLogical = data.SizeLogical;
        SizeAllocated = data.SizeAllocated;
        FileCount = data.FileCount;
        FolderCount = data.ChildFolderCount;
        IsFile = (data.Flags & NodeFlags.IsFile) != 0;
        IsReparsePoint = (data.Flags & NodeFlags.ReparsePoint) != 0;
        HasError = (data.Flags & NodeFlags.HasError) != 0;
        LastWrite = DateTime.FromFileTimeUtc(data.LastWriteUtcTicks).ToLocalTime();
    }

    public int Index { get; }
    public string Name { get; }
    public long SizeLogical { get; }
    public long SizeAllocated { get; }
    public int FileCount { get; }
    public int FolderCount { get; }
    public bool IsFile { get; }
    public bool IsReparsePoint { get; }
    public bool HasError { get; }
    public DateTime LastWrite { get; }

    public string SizeDisplay => FormatSize(SizeLogical);

    public ObservableCollection<TreeNodeViewModel> Children { get; }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (SetProperty(ref _isExpanded, value) && value) EnsureChildrenLoaded();
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public void EnsureChildrenLoaded()
    {
        if (_childrenLoaded) return;
        _childrenLoaded = true;
        ref readonly NodeData self = ref _arena[Index];
        int child = self.FirstChildIndex;
        while (child >= 0)
        {
            Children.Add(new TreeNodeViewModel(_arena, child));
            child = _arena[child].NextSiblingIndex;
        }
    }

    public static string FormatSize(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB", "PB" };
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0 ? $"{bytes} B" : $"{value:F2} {units[unit]}";
    }
}
