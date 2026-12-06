namespace TreeSizeClone.Scanner;

public sealed record ScanError(string Path, int Win32ErrorCode, string Message);

public sealed class ScanOptions
{
    /// <summary>0 = 自动（min(8, 逻辑核/2)）；1 = 单线程（机械盘/网络盘）。</summary>
    public int Threads { get; init; }

    /// <summary>重解析点（junction/symlink/mount point）默认不跟随，见计划 3.1。</summary>
    public bool FollowReparsePoints { get; init; }

    /// <summary>是否包含隐藏文件/目录（FILE_ATTRIBUTE_HIDDEN），默认纳入。</summary>
    public bool IncludeHidden { get; init; } = true;

    /// <summary>是否包含系统文件/目录（FILE_ATTRIBUTE_SYSTEM），默认纳入。</summary>
    public bool IncludeSystem { get; init; } = true;

    public static ScanOptions Default => new()
    {
        Threads = 0,
        FollowReparsePoints = false,
        IncludeHidden = true,
        IncludeSystem = true,
    };
}

public sealed class ScanProgress
{
    public int NodeCount { get; init; }
    public long BytesLogical { get; init; }
    public int ErrorCount { get; init; }
    public string CurrentPath { get; init; } = "";
}

public sealed class ScanResult
{
    public required int RootIndex { get; init; }
    public required Model.NodeArena Arena { get; init; }
    public required IReadOnlyList<ScanError> Errors { get; init; }
    public bool Cancelled { get; init; }
    public TimeSpan Elapsed { get; init; }
}
