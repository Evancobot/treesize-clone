using System.Diagnostics;
using TreeSizeClone.Scanner;
using TreeSizeClone.Scanner.Model;

// 用法: Bench <路径> [--threads N] [--follow-reparse]
// 输出三行核心数字（计划第 7 节）：耗时 / 峰值内存 / 节点数，
// 外加与 TreeSize 对账所需的总大小、已分配、文件数、错误数。
if (args.Length == 0)
{
    Console.Error.WriteLine("用法: Bench <扫描路径> [--threads N] [--follow-reparse]");
    return 1;
}

string target = args[0];
int threads = 0;
bool followReparse = false;
for (int i = 1; i < args.Length; i++)
{
    if (args[i] == "--threads" && i + 1 < args.Length) int.TryParse(args[++i], out threads);
    else if (args[i] == "--follow-reparse") followReparse = true;
}

long beforeBytes = GC.GetTotalAllocatedBytes();
var stopwatch = Stopwatch.StartNew();

var scanner = new FileSystemScanner();
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

ScanResult result;
try
{
    result = scanner.Scan(target, new ScanOptions
    {
        Threads = threads,
        FollowReparsePoints = followReparse,
    }, cts.Token);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"扫描失败: {ex.Message}");
    return 2;
}
stopwatch.Stop();

long managedPeak = Process.GetCurrentProcess().PeakWorkingSet64;
NodeArena arena = result.Arena;
ref readonly NodeData root = ref arena[result.RootIndex];

Console.WriteLine();
Console.WriteLine($"扫描路径     : {target}");
Console.WriteLine($"取消         : {(result.Cancelled ? "是（已收集数据保留）" : "否")}");
Console.WriteLine($"耗时(ms)     : {stopwatch.ElapsedMilliseconds}");
Console.WriteLine($"峰值内存(MB) : {managedPeak / 1024.0 / 1024.0:F2}");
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
