using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using TreeSizeClone.App.Services;
using TreeSizeClone.App.Settings;
using TreeSizeClone.Model;
using TreeSizeClone.Model.Columns;
using TreeSizeClone.Scanner;
using TreeSizeClone.Scanner.Model;

namespace TreeSizeClone.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private FileSystemScanner? _scanner;
    private CancellationTokenSource? _cts;
    private NodeArena? _arena;
    private VisibleRowMap? _rowMap;
    private SortIndex? _sortIndex;
    private int _rootIndex = -1;
    private string _statusText = "选择一个目录开始扫描";
    private bool _isScanning;
    private string _selectedPath = "";
    private ColumnId _sortColumn = ColumnId.SizeLogical;
    private SortDirection _sortDirection = SortDirection.Descending;

    // 当前树选中节点下标与本次扫描根的真实磁盘绝对路径（用于资源管理器定位/复制）。
    private int _selectedNodeIndex = -1;
    private string _scanRootRealPath = "";

    public MainViewModel()
    {
        DetailRows = new ObservableCollection<DetailRowViewModel>();
        Columns = ColumnCatalog.All;
        ChooseFolderCommand = new RelayCommand(ChooseFolder);
        StopCommand = new RelayCommand(StopScan, () => IsScanning);
        SortCommand = new RelayCommand<ColumnId>(OnSort);

        // 文件菜单
        ExportCsvCommand = new RelayCommand(ExportCsv, () => _arena is not null && DetailRows.Count > 0);
        OpenInExplorerCommand = new RelayCommand(OpenInExplorer, () => _arena is not null && _selectedNodeIndex >= 0);
        CopyPathCommand = new RelayCommand(CopyPath, () => _arena is not null && _selectedNodeIndex >= 0);
        CopyNameCommand = new RelayCommand(CopyName, () => _arena is not null && _selectedNodeIndex >= 0);
        ExitCommand = new RelayCommand(() => Application.Current.Shutdown());

        // 设置菜单
        OpenOptionsCommand = new RelayCommand(OpenOptions);
        CollapseAllCommand = new RelayCommand(CollapseAll, () => _rowMap is not null);
        ExpandSelectedCommand = new RelayCommand(ExpandSelected, () => _rowMap is not null && _selectedNodeIndex >= 0);
        ExpandToLevelCommand = new RelayCommand<int>(ExpandToLevel, _ => _rowMap is not null);

        // 帮助菜单
        AboutCommand = new RelayCommand(ShowAbout);

        // 设置保存后：单位变化刷新树与表，列变化由 MainWindow 重建 GridView。
        AppSettingsService.Instance.Changed += OnSettingsChanged;
    }

    /// <summary>扫描完成后供自绘树取用的数据与可见行索引。</summary>
    public NodeArena? Arena => _arena;
    public VisibleRowMap? RowMap => _rowMap;
    public int RootIndex => _rootIndex;
    public int SelectedNodeIndex => _selectedNodeIndex;

    public ObservableCollection<DetailRowViewModel> DetailRows { get; }
    public IReadOnlyList<ColumnSchema> Columns { get; }

    public ColumnId SortColumn
    {
        get => _sortColumn;
        private set => SetProperty(ref _sortColumn, value);
    }

    public SortDirection SortDirection
    {
        get => _sortDirection;
        private set => SetProperty(ref _sortDirection, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public bool IsScanning
    {
        get => _isScanning;
        private set
        {
            if (SetProperty(ref _isScanning, value))
                CommandManager.InvalidateRequerySuggested();
        }
    }

    public string SelectedPath
    {
        get => _selectedPath;
        set => SetProperty(ref _selectedPath, value);
    }

    public ICommand ChooseFolderCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand SortCommand { get; }
    public ICommand ExportCsvCommand { get; }
    public ICommand OpenInExplorerCommand { get; }
    public ICommand CopyPathCommand { get; }
    public ICommand CopyNameCommand { get; }
    public ICommand ExitCommand { get; }
    public ICommand OpenOptionsCommand { get; }
    public ICommand CollapseAllCommand { get; }
    public ICommand ExpandSelectedCommand { get; }
    public ICommand ExpandToLevelCommand { get; }
    public ICommand AboutCommand { get; }

    /// <summary>数据就绪事件：自绘树收到后绑定 arena/RowMap 并首绘。</summary>
    public event EventHandler? DataReady;

    /// <summary>显示口径（单位等）变化：自绘树需显式 Refresh，详情表已通过重建刷新。</summary>
    public event Action? DisplayFormatChanged;

    /// <summary>展开/折叠操作后通知自绘树重绘（树的可见行已惰性重算）。</summary>
    public event Action? TreeStructureChanged;

    private void ChooseFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "选择要扫描的目录" };
        if (dialog.ShowDialog() != true) return;
        _ = StartScanAsync(dialog.FolderName);
    }

    public async Task StartScanAsync(string path)
    {
        if (IsScanning) return;
        SelectedPath = path;
        DetailRows.Clear();
        IsScanning = true;
        StatusText = $"正在扫描 {path} …";

        // 保存真实磁盘根路径，供资源管理器定位还原绝对路径。
        _scanRootRealPath = Path.GetFullPath(path);
        _selectedNodeIndex = -1;

        // 由当前设置组装纯数据 ScanOptions，Scanner 不接触 UI/设置类型。
        AppSettings s = AppSettingsService.Instance.Current;
        var options = new ScanOptions
        {
            FollowReparsePoints = s.FollowReparsePoints,
            IncludeHidden = s.IncludeHidden,
            IncludeSystem = s.IncludeSystem,
        };

        _cts = new CancellationTokenSource();
        _scanner = new FileSystemScanner();
        _scanner.ProgressChanged += OnProgress;

        try
        {
            // 后台线程枚举，UI 线程不碰文件系统（计划第 7 节铁律）
            ScanResult result = await _scanner.ScanAsync(path, options, _cts.Token);
            _arena = result.Arena;
            _rootIndex = result.RootIndex;
            _rowMap = new VisibleRowMap(_arena, _rootIndex);
            _rowMap.SetExpanded(_rootIndex, true);
            _sortIndex = new SortIndex(_arena);
            _selectedNodeIndex = _rootIndex;

            StatusText = result.Cancelled
                ? $"已停止（保留已收集数据）：{result.Arena.Count:N0} 项，错误 {result.Errors.Count} 个，耗时 {result.Elapsed.TotalSeconds:F1}s"
                : $"完成：{result.Arena.Count:N0} 项，错误 {result.Errors.Count} 个，耗时 {result.Elapsed.TotalSeconds:F1}s";
            if (result.Errors.Count > 0)
                StatusText += " — 错误项已用红色 ! 标注";

            ShowDetailFor(_rootIndex);
            DataReady?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
            StatusText = "扫描已取消";
        }
        catch (Exception ex)
        {
            StatusText = $"扫描失败：{ex.Message}";
        }
        finally
        {
            _scanner!.ProgressChanged -= OnProgress;
            IsScanning = false;
            _cts?.Dispose();
            _cts = null;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private void OnProgress(object? sender, ScanProgress e)
    {
        // 扫描线程回调；Dispatcher 批量更新，不逐文件刷新（计划 3.3）
        Application.Current?.Dispatcher.Invoke(() =>
            StatusText = $"扫描中… {e.NodeCount:N0} 项，错误 {e.ErrorCount} 个");
    }

    private void StopScan()
    {
        _cts?.Cancel();
        StatusText = "正在停止（已收集数据会保留）…";
    }

    /// <summary>树选中某节点：详情表列出它的直接子项（计划 M1 两栏职责）。</summary>
    public void OnTreeSelectionChanged(int nodeIndex)
    {
        if (_arena is null) return;
        _selectedNodeIndex = nodeIndex;
        SelectedPath = _arena.GetName(nodeIndex);
        ShowDetailFor(nodeIndex);
        CommandManager.InvalidateRequerySuggested();
    }

    private void ShowDetailFor(int nodeIndex)
    {
        if (_arena is null || _sortIndex is null) return;
        DetailRows.Clear();

        // 先收集直接子项，再按当前列排序，排序结果决定展示顺序
        var children = new List<int>();
        int child = _arena[nodeIndex].FirstChildIndex;
        while (child >= 0)
        {
            children.Add(child);
            child = _arena[child].NextSiblingIndex;
        }

        int[] ordered = _sortIndex.Sort(children, _sortColumn, _sortDirection);
        foreach (int idx in ordered)
            DetailRows.Add(new DetailRowViewModel(_arena, idx));
    }

    private void OnSort(ColumnId column)
    {
        // 同列再点切换方向，换列默认按该列合理方向（数值降序、文本升序）
        if (column == _sortColumn)
        {
            _sortDirection = _sortDirection == SortDirection.Ascending
                ? SortDirection.Descending : SortDirection.Ascending;
        }
        else
        {
            _sortColumn = column;
            _sortDirection = ColumnCatalog.Get(column).IsNumeric
                ? SortDirection.Descending : SortDirection.Ascending;
            OnPropertyChanged(nameof(SortColumn));
        }
        OnPropertyChanged(nameof(SortDirection));

        // 重排当前详情（选中目录不变）
        if (_arena is not null && DetailRows.Count > 0)
        {
            int parent = _arena[DetailRows[0].NodeIndex].ParentIndex;
            ShowDetailFor(parent);
        }
    }

    private void OnSettingsChanged()
    {
        // 单位等显示口径变化：重建当前详情行并通知自绘树重绘。
        if (_arena is not null && _selectedNodeIndex >= 0)
            ShowDetailFor(_selectedNodeIndex);
        DisplayFormatChanged?.Invoke();
    }

    // ===== 文件菜单操作 =====

    private void ExportCsv()
    {
        if (_arena is null || DetailRows.Count == 0) return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "导出当前详情为 CSV",
            Filter = "CSV 文件 (*.csv)|*.csv",
            FileName = "TreeSizeClone-export.csv",
        };
        if (dialog.ShowDialog() != true) return;

        var visible = VisibleColumns();
        CsvExporter.Export(DetailRows, visible, dialog.FileName);
        StatusText = $"已导出 {DetailRows.Count:N0} 行到 {dialog.FileName}";
    }

    private IReadOnlyList<ColumnSchema> VisibleColumns()
    {
        AppSettings s = AppSettingsService.Instance.Current;
        var list = new List<ColumnSchema>();
        foreach (ColumnSchema col in ColumnCatalog.All)
            if (s.IsColumnVisible((int)col.Id))
                list.Add(col);
        return list;
    }

    private string? ResolveSelectedPath()
    {
        if (_arena is null || _selectedNodeIndex < 0) return null;
        return MenuActions.ResolveFullPath(_arena, _selectedNodeIndex, _rootIndex, _scanRootRealPath);
    }

    private void OpenInExplorer()
    {
        string? path = ResolveSelectedPath();
        if (path is not null) MenuActions.RevealInExplorer(path);
    }

    private void CopyPath()
    {
        string? path = ResolveSelectedPath();
        if (path is not null) MenuActions.CopyToClipboard(path);
    }

    private void CopyName()
    {
        if (_arena is null || _selectedNodeIndex < 0) return;
        MenuActions.CopyToClipboard(_arena.GetName(_selectedNodeIndex));
    }

    // ===== 设置菜单：展开/折叠 =====

    private void CollapseAll()
    {
        if (_rowMap is null) return;
        _rowMap.CollapseAll();
        TreeStructureChanged?.Invoke();
    }

    private void ExpandSelected()
    {
        if (_rowMap is null || _selectedNodeIndex < 0) return;
        _rowMap.ExpandNode(_selectedNodeIndex);
        TreeStructureChanged?.Invoke();
    }

    private void ExpandToLevel(int depth)
    {
        if (_rowMap is null) return;
        _rowMap.ExpandToDepth(depth);
        TreeStructureChanged?.Invoke();
    }

    // ===== 设置/帮助对话框：由 View 层订阅打开，VM 不直接 new 窗口以保持可测 =====

    private void OpenOptions() => OptionsRequested?.Invoke();

    private void ShowAbout() => AboutRequested?.Invoke();

    /// <summary>请求打开选项对话框（View 订阅后弹出 OptionsWindow）。</summary>
    public event Action? OptionsRequested;

    /// <summary>请求打开关于对话框（View 订阅后弹出 AboutWindow）。</summary>
    public event Action? AboutRequested;
}
