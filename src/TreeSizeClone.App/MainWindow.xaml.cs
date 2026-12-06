using System.Windows;
using System.Windows.Controls;
using TreeSizeClone.App.ViewModels;
using TreeSizeClone.Model.Columns;

namespace TreeSizeClone.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
        _viewModel.DataReady += OnDataReady;
        TreePresenter.SelectionChanged += OnTreeSelection;
        TreePresenter.ExpandedToggled += OnTreeExpanded;
    }

    private void OnDataReady(object? sender, EventArgs e)
    {
        if (_viewModel.Arena is null || _viewModel.RowMap is null) return;
        TreePresenter.SetData(_viewModel.Arena, _viewModel.RowMap);
    }

    private void OnTreeSelection(object? sender, int nodeIndex)
        => _viewModel.OnTreeSelectionChanged(nodeIndex);

    private void OnTreeExpanded(object? sender, int nodeIndex)
        => TreePresenter.Refresh();

    // 列头文字 -> ColumnId，未列入的（高难度列 M1 无数据）不参与排序
    private static readonly Dictionary<string, ColumnId> SortableHeaderMap = new()
    {
        ["名称"] = ColumnId.Name,
        ["大小"] = ColumnId.SizeLogical,
        ["已分配"] = ColumnId.SizeAllocated,
        ["占父级%"] = ColumnId.PercentOfParent,
        ["文件数"] = ColumnId.FileCount,
        ["文件夹数"] = ColumnId.FolderCount,
        ["最后修改"] = ColumnId.LastWriteTime,
        ["完整路径"] = ColumnId.FullPath,
        ["扩展名"] = ColumnId.Extension,
        ["深度"] = ColumnId.Depth,
        ["重解析点"] = ColumnId.IsReparsePoint,
        ["硬链接副本"] = ColumnId.IsHardLinkDuplicate,
        ["有错误"] = ColumnId.HasError,
    };

    // 列头点击排序：仅即时列可排，高难度列 M1 无数据不响应
    private void DetailHeader_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is GridViewColumnHeader header
            && header.Column is not null
            && header.Content is string title
            && SortableHeaderMap.TryGetValue(title, out ColumnId id))
        {
            _viewModel.SortCommand.Execute(id);
        }
    }
}
