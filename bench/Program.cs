using System.Diagnostics;
using TreeSizeClone.Bench;
using TreeSizeClone.Model;
using TreeSizeClone.Model.Columns;
using TreeSizeClone.Scanner;
using TreeSizeClone.Scanner.Model;

// 两种模式：
//   Bench <路径>                 真实扫描并对账（M0）
//   Bench --perf <节点数>        合成树做 M1 虚拟化/排序性能验收
if (args.Length >= 2 && args[0] == "--perf")
{
    return RunPerf(int.Parse(args[1]));
}
if (args.Length == 0)
{
    Console.Error.WriteLine("用法: Bench <扫描路径> | Bench --perf <节点数>");
    return 1;
}
return RunScan(args[0]);

static int RunPerf(int targetNodes)
{
    const int branching = 8;
    Console.WriteLine($"合成树：目标 {targetNodes:N0} 节点，{branching} 叉…");
    var buildSw = Stopwatch.StartNew();
    var (arena, root) = SyntheticTree.Build(targetNodes, branching);
    buildSw.Stop();
    Console.WriteLine($"实际节点 {arena.Count:N0}，建树 {buildSw.ElapsedMilliseconds} ms，每节点 {arena.BytesPerItem():F1} B");

    // 1) 全量排序：把根下所有直接子项排一遍（验证 Array.Sort 口径，验收 6.4 的 <1s）
    var sortIndex = new SortIndex(arena);
    var all = new List<int>(arena.Count);
    for (int i = 0; i < arena.Count; i++) all.Add(i);

    var sortSw = Stopwatch.StartNew();
    int[] bySize = sortIndex.Sort(all, ColumnId.SizeLogical, SortDirection.Descending);
    sortSw.Stop();
    bool monotonic = true;
    for (int i = 1; i < Math.Min(100000, bySize.Length); i++)
        if (arena[bySize[i - 1]].SizeLogical < arena[bySize[i]].SizeLogical) { monotonic = false; break; }
    Console.WriteLine($"[排序] {all.Count:N0} 项按大小降序：{sortSw.ElapsedMilliseconds} ms，单调性={(monotonic ? "通过" : "失败")}");

    var nameSw = Stopwatch.StartNew();
    _ = sortIndex.Sort(all, ColumnId.Name, SortDirection.Ascending);
    nameSw.Stop();
    Console.WriteLine($"[排序] {all.Count:N0} 项按名称升序：{nameSw.ElapsedMilliseconds} ms");

    // 2) 可见行索引：根展开后的首屏，O(可见行) 取窗口
    var rowMap = new VisibleRowMap(arena, root);
    rowMap.SetExpanded(root, true);
    var firstPaint = Stopwatch.StartNew();
    _ = rowMap.Count; // 触发惰性重建
    ReadOnlySpan<int> window = rowMap.GetVisibleRange(0, 60);
    firstPaint.Stop();
    Console.WriteLine($"[可见行] 根展开后总可见行 {rowMap.Count:N0}，首屏取 {window.Length} 行：{firstPaint.ElapsedMilliseconds} ms");

    // 3) 展开/折叠一个大目录：用大扇出树压测可见行重算（验收 6.4 的 <50ms 针对常见目录规模）
    var (wideArena, wideRoot, wideDir) = SyntheticTree.BuildWide(Math.Min(targetNodes, 200000), Math.Min(50000, targetNodes / 2));
    var wideMap = new VisibleRowMap(wideArena, wideRoot);
    wideMap.SetExpanded(wideRoot, true);
    _ = wideMap.Count;
    int wideChildren = CountChildren(wideArena, wideDir);
    var toggleSw = Stopwatch.StartNew();
    wideMap.SetExpanded(wideDir, true);
    int expandedRows = wideMap.Count;
    long expandMs = toggleSw.ElapsedMilliseconds;
    toggleSw.Restart();
    wideMap.SetExpanded(wideDir, false);
    _ = wideMap.Count;
    long collapseMs = toggleSw.ElapsedMilliseconds;
    Console.WriteLine($"[展开折叠] 大目录直接子项 {wideChildren:N0}，展开后总可见行 {expandedRows:N0}：展开 {expandMs} ms / 折叠 {collapseMs} ms");

    // 4) 滚动模拟：在长可见行列表上连续取 1000 个不同可视窗口，验证每次只碰可见行数
    wideMap.SetExpanded(wideDir, true);
    _ = wideMap.Count;
    int totalVisible = wideMap.Count;
    var scrollSw = Stopwatch.StartNew();
    long checksum = 0;
    int maxStart = Math.Max(0, totalVisible - 60);
    for (int v = 0; v < 1000; v++)
    {
        int start = maxStart == 0 ? 0 : (v * 20) % maxStart;
        ReadOnlySpan<int> w = wideMap.GetVisibleRange(start, 60);
        for (int i = 0; i < w.Length; i++) checksum += w[i];
    }
    scrollSw.Stop();
    Console.WriteLine($"[滚动] 总可见行 {totalVisible:N0}，1000 次窗口查询（每次 60 行）：{scrollSw.ElapsedMilliseconds} ms，校验和 {checksum}");

    bool pass = sortSw.ElapsedMilliseconds < 1000 && expandMs < 50 && collapseMs < 50;
    Console.WriteLine();
    Console.WriteLine(pass ? "M1 性能验收：通过（排序<1s，展开/折叠<50ms）"
                          : "M1 性能验收：未达标，见上方数字");
    return pass ? 0 : 3;
}

static int CountChildren(NodeArena arena, int node)
{
    int count = 0;
    int c = arena[node].FirstChildIndex;
    while (c >= 0) { count++; c = arena[c].NextSiblingIndex; }
    return count;
}

static int RunScan(string target)
{
    long beforeBytes = GC.GetTotalAllocatedBytes();
    var stopwatch = Stopwatch.StartNew();

    var scanner = new FileSystemScanner();
    using var cts = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

    ScanResult result;
    try
    {
        result = scanner.Scan(target, ScanOptions.Default, cts.Token);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"扫描失败: {ex.Message}");
        return 2;
    }
    stopwatch.Stop();

    long peak = Process.GetCurrentProcess().PeakWorkingSet64;
    NodeArena arena = result.Arena;
    ref readonly NodeData root = ref arena[result.RootIndex];

    Console.WriteLine();
    Console.WriteLine($"扫描路径     : {target}");
    Console.WriteLine($"取消         : {(result.Cancelled ? "是（已收集数据保留）" : "否")}");
    Console.WriteLine($"耗时(ms)     : {stopwatch.ElapsedMilliseconds}");
    Console.WriteLine($"峰值内存(MB) : {peak / 1024.0 / 1024.0:F2}");
    Console.WriteLine($"节点数       : {arena.Count}");
    Console.WriteLine($"每节点(B)    : {arena.BytesPerItem():F1}");
    Console.WriteLine($"总大小(B)    : {root.SizeLogical}");
    Console.WriteLine($"已分配(B)    : {root.SizeAllocated}");
    Console.WriteLine($"文件数       : {root.FileCount}");
    Console.WriteLine($"文件夹数     : {root.ChildFolderCount}");
    Console.WriteLine($"错误数       : {result.Errors.Count}");
    Console.WriteLine($"托管分配(MB) : {(GC.GetTotalAllocatedBytes() - beforeBytes) / 1024.0 / 1024.0:F2}");

    if (result.Errors.Count > 0)
    {
        Console.WriteLine();
        Console.WriteLine("错误清单（前 20 条）:");
        foreach (ScanError err in result.Errors.Take(20))
            Console.WriteLine($"  [{err.Win32ErrorCode}] {err.Path} — {err.Message}");
    }
    return 0;
}
