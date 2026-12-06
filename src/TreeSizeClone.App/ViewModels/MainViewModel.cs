using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using TreeSizeClone.Scanner;
using TreeSizeClone.Scanner.Model;

namespace TreeSizeClone.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private FileSystemScanner? _scanner;
    private CancellationTokenSource? _cts;
    private NodeArena? _arena;
    private string _statusText = "选择一个目录开始扫描";
    private bool _isScanning;
    private string _selectedPath = "";

    public MainViewModel()
    {
        Nodes = new ObservableCollection<TreeNodeViewModel>();
        ChooseFolderCommand = new RelayCommand(ChooseFolder);
        StopCommand = new RelayCommand(StopScan, () => IsScanning);
    }

    public ObservableCollection<TreeNodeViewModel> Nodes { get; }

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

    private void ChooseFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "选择要扫描的目录",
        };
        if (dialog.ShowDialog() != true) return;
        _ = StartScanAsync(dialog.FolderName);
    }

    public async Task StartScanAsync(string path)
    {
        if (IsScanning) return;
        SelectedPath = path;
        Nodes.Clear();
        IsScanning = true;
        StatusText = $"正在扫描 {path} …";

        _cts = new CancellationTokenSource();
        _scanner = new FileSystemScanner();
        _scanner.ProgressChanged += OnProgress;

        try
        {
            // 后台线程执行枚举，UI 线程不碰文件系统（计划第 7 节铁律）
            ScanResult result = await _scanner.ScanAsync(path, ScanOptions.Default, _cts.Token);
            _arena = result.Arena;
            BuildTree(result.RootIndex);
            StatusText = result.Cancelled
                ? $"已停止（保留已收集数据）：{result.Arena.Count:N0} 项，错误 {result.Errors.Count} 个，耗时 {result.Elapsed.TotalSeconds:F1}s"
                : $"完成：{result.Arena.Count:N0} 项，错误 {result.Errors.Count} 个，耗时 {result.Elapsed.TotalSeconds:F1}s";
            if (result.Errors.Count > 0)
                StatusText += $" — 双击状态栏查看错误清单";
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

    private void BuildTree(int rootIndex)
    {
        if (_arena is null) return;
        Nodes.Clear();
        Nodes.Add(new TreeNodeViewModel(_arena, rootIndex));
    }
}
