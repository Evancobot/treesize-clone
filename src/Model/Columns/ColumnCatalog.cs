namespace TreeSizeClone.Model.Columns;

/// <summary>24 列清单（计划 3.6）。高难度列先登记、不预取，由 LazyCellLoader 在 M2 接数据。</summary>
public static class ColumnCatalog
{
    public static readonly IReadOnlyList<ColumnSchema> All = new[]
    {
        new ColumnSchema(ColumnId.Name,                "名称",         ColumnAvailability.Instant, false, 220),
        new ColumnSchema(ColumnId.SizeLogical,         "大小",         ColumnAvailability.Instant, true,  100),
        new ColumnSchema(ColumnId.SizeAllocated,       "已分配",       ColumnAvailability.Instant, true,  100),
        new ColumnSchema(ColumnId.PercentOfParent,     "占父级%",      ColumnAvailability.Instant, true,  80),
        new ColumnSchema(ColumnId.FileCount,           "文件数",       ColumnAvailability.Instant, true,  70),
        new ColumnSchema(ColumnId.FolderCount,         "文件夹数",     ColumnAvailability.Instant, true,  80),
        new ColumnSchema(ColumnId.LastWriteTime,       "最后修改",     ColumnAvailability.Instant, false, 140),
        new ColumnSchema(ColumnId.CreationTime,        "创建时间",     ColumnAvailability.Lazy,    false, 140),
        new ColumnSchema(ColumnId.LastAccessTime,      "最后访问",     ColumnAvailability.Lazy,    false, 140),
        new ColumnSchema(ColumnId.Attributes,          "属性",         ColumnAvailability.Lazy,    false, 90),
        new ColumnSchema(ColumnId.Owner,               "所有者",       ColumnAvailability.Lazy,    false, 120),
        new ColumnSchema(ColumnId.NtfsPermissions,     "NTFS 权限",    ColumnAvailability.Lazy,    false, 160),
        new ColumnSchema(ColumnId.FullPath,            "完整路径",     ColumnAvailability.Instant, false, 260),
        new ColumnSchema(ColumnId.Extension,           "扩展名",       ColumnAvailability.Instant, false, 70),
        new ColumnSchema(ColumnId.Depth,               "深度",         ColumnAvailability.Instant, true,  50),
        new ColumnSchema(ColumnId.IsReparsePoint,      "重解析点",     ColumnAvailability.Instant, false, 70),
        new ColumnSchema(ColumnId.IsHardLinkDuplicate, "硬链接副本",   ColumnAvailability.Instant, false, 80),
        new ColumnSchema(ColumnId.HasError,            "有错误",       ColumnAvailability.Instant, false, 60),
        new ColumnSchema(ColumnId.VolumeSerial,        "卷序列号",     ColumnAvailability.Lazy,    false, 90),
        new ColumnSchema(ColumnId.ClusterSize,         "簇大小",       ColumnAvailability.Lazy,    true,  80),
        new ColumnSchema(ColumnId.CompressedSize,      "压缩大小",     ColumnAvailability.Lazy,    true,  100),
        new ColumnSchema(ColumnId.FileIndex,           "文件索引",     ColumnAvailability.Lazy,    false, 110),
        new ColumnSchema(ColumnId.NumberOfLinks,       "链接数",       ColumnAvailability.Lazy,    true,  60),
        new ColumnSchema(ColumnId.ErrorMessage,        "错误信息",     ColumnAvailability.Lazy,    false, 200),
    };

    public static ColumnSchema Get(ColumnId id) => All[(int)id];
}
