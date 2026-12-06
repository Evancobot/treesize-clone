using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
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

    public MainViewModel()
    {
        DetailRows = new ObservableCollection<DetailRowViewModel>();
        Columns = ColumnCatalog.All;
        ChooseFolderCommand = new RelayCommand(ChooseFolder);
        StopCommand = new RelayCommand(StopScan, () => IsScanning);
        SortCommand = new RelayCommand<ColumnId>(OnSort);
    }

    /// <summary>扫描完成后供自绘树取用的数据与可见行索引。</summary>
    public NodeArena? Arena => _arena;
    public VisibleRowMap? RowMap => _rowMap;
    public int RootIndex => _rootIndex;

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

    /// <summary>数据就绪事件：自绘树收到后绑定 arena/RowMap 并首绘。</summary>
    public event EventHandler? DataReady;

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

        _cts = new CancellationTokenSource();
        _scanner = new FileSystemScanner();
        _scanner.ProgressChanged += OnProgress;

        try
        {
            // 后台线程枚举，UI 线程不碰文件系统（计划第 7 节铁律）
            ScanResult result = await _scanner.ScanAsync(path, ScanOptions.Default, _cts.Token);
            _arena = result.Arena;
            _rootIndex = result.RootIndex;
            _rowMap = new VisibleRowMap(_arena, _rootIndex);
            _rowMap.SetExpanded(_rootIndex, true);
            _sortIndex = new SortIndex(_arena);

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
        SelectedPath = _arena.GetName(nodeIndex);
        ShowDetailFor(nodeIndex);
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
}
