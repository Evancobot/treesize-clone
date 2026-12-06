namespace TreeSizeClone.Model.Columns;

/// <summary>计划 3.6 的 24 列。Availability 决定该列 M1 能否即时取值。</summary>
public enum ColumnId
{
    Name = 0,
    SizeLogical = 1,
    SizeAllocated = 2,
    PercentOfParent = 3,
    FileCount = 4,
    FolderCount = 5,
    LastWriteTime = 6,
    CreationTime = 7,        // 高难度：NodeData 暂未存，M2 扩字段
    LastAccessTime = 8,      // 高难度：同上
    Attributes = 9,          // 高难度：需 GetFileAttributes 回查
    Owner = 10,              // 高难度：GetSecurityInfo，计划标注最贵
    NtfsPermissions = 11,    // 高难度：SDDL 解析
    FullPath = 12,
    Extension = 13,
    Depth = 14,
    IsReparsePoint = 15,
    IsHardLinkDuplicate = 16,
    HasError = 17,
    VolumeSerial = 18,       // 高难度：需卷信息回查
    ClusterSize = 19,       // 高难度：按卷缓存后廉价，M2 接
    CompressedSize = 20,     // 高难度：已在扫描期用于已分配，单文件值未存
    FileIndex = 21,          // 高难度：BY_HANDLE 信息，扫描期用于去重未存
    NumberOfLinks = 22,      // 高难度：同上
    ErrorMessage = 23,
}

public enum ColumnAvailability
{
    /// <summary>低难度列：值已在 arena，即时取，可参与排序与筛选。</summary>
    Instant,
    /// <summary>高难度列：按需触发 Win32 回查，不扫描期全量预取（计划 3.6）。</summary>
    Lazy,
}

public sealed record ColumnSchema(
    ColumnId Id,
    string Title,
    ColumnAvailability Availability,
    bool IsNumeric,
    double DefaultWidth);
