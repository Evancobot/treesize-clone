using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using TreeSizeClone.App.Settings;
using TreeSizeClone.App.ViewModels;
using TreeSizeClone.App.Views;
using TreeSizeClone.Model.Columns;

namespace TreeSizeClone.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;

        BuildColumns();

        _viewModel.DataReady += OnDataReady;
        _viewModel.TreeStructureChanged += () => TreePresenter.Refresh();
        _viewModel.OptionsRequested += OpenOptions;
        _viewModel.AboutRequested += OpenAbout;

        TreePresenter.SelectionChanged += OnTreeSelection;
        TreePresenter.ExpandedToggled += OnTreeExpanded;

        // 设置保存后：列可见性变化需重建 GridView；单位变化由 VM 重建行 + 自绘树 Refresh。
        AppSettingsService.Instance.Changed += OnSettingsChanged;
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

    private void OnSettingsChanged()
    {
        // 单位变化也要让左树重绘；列变化重建右侧 GridView。
        TreePresenter.Refresh();
        BuildColumns();
    }

    /// <summary>
    /// 按当前设置的列可见性动态构建 GridView。即时列绑定 DetailRowViewModel 属性，
    /// 懒列用 CellTemplate 绑索引器 [(int)ColumnId]。Header 一律用 ColumnSchema.Title，
    /// 保证 DetailHeader_Click 的中文列头->ColumnId 映射不被破坏。
    /// </summary>
    private void BuildColumns()
    {
        AppSettings settings = AppSettingsService.Instance.Current;
        var grid = new GridView();

        foreach (ColumnSchema col in ColumnCatalog.All)
        {
            if (!settings.IsColumnVisible((int)col.Id))
                continue;

            var column = new GridViewColumn
            {
                Header = col.Title,
                Width = col.DefaultWidth,
            };

            if (col.Availability == ColumnAvailability.Lazy)
            {
                // 懒列统一走索引器占位（M2 接 ILazyCellProvider）。
                int id = (int)col.Id;
                var template = new DataTemplate();
                var factory = new FrameworkElementFactory(typeof(TextBlock));
                factory.SetBinding(TextBlock.TextProperty, new Binding($"[{id}]"));
                template.VisualTree = factory;
                column.CellTemplate = template;
            }
            else
            {
                string property = InstantPropertyPath(col.Id);
                var binding = new Binding(property);
                if (col.Id == ColumnId.LastWriteTime)
                    binding.StringFormat = "yyyy-MM-dd HH:mm";
                column.DisplayMemberBinding = binding;
            }

            grid.Columns.Add(column);
        }

        DetailList.View = grid;
    }

    // 即时列 ColumnId -> DetailRowViewModel 属性名
    private static string InstantPropertyPath(ColumnId id) => id switch
    {
        ColumnId.Name => nameof(DetailRowViewModel.Name),
        ColumnId.SizeLogical => nameof(DetailRowViewModel.SizeDisplay),
        ColumnId.SizeAllocated => nameof(DetailRowViewModel.AllocatedDisplay),
        ColumnId.PercentOfParent => nameof(DetailRowViewModel.PercentOfParent),
        ColumnId.FileCount => nameof(DetailRowViewModel.FileCount),
        ColumnId.FolderCount => nameof(DetailRowViewModel.FolderCount),
        ColumnId.LastWriteTime => nameof(DetailRowViewModel.LastWrite),
        ColumnId.FullPath => nameof(DetailRowViewModel.FullPath),
        ColumnId.Extension => nameof(DetailRowViewModel.Extension),
        ColumnId.Depth => nameof(DetailRowViewModel.Depth),
        ColumnId.IsReparsePoint => nameof(DetailRowViewModel.IsReparsePoint),
        ColumnId.IsHardLinkDuplicate => nameof(DetailRowViewModel.IsHardLinkDuplicate),
        ColumnId.HasError => nameof(DetailRowViewModel.HasError),
        _ => nameof(DetailRowViewModel.Name),
    };

    private void OpenOptions()
    {
        var window = new OptionsWindow(AppSettingsService.Instance.Current) { Owner = this };
        if (window.ShowDialog() == true && window.Result is not null)
            AppSettingsService.Instance.Save(window.Result);
    }

    private void OpenAbout()
    {
        new AboutWindow { Owner = this }.ShowDialog();
    }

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
