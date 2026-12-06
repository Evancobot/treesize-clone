namespace TreeSizeClone.App.Settings;

/// <summary>大小显示单位模式：自动按 1024 进位，或固定 KB / MB。</summary>
public enum SizeUnitMode
{
    Auto = 0,
    Kb = 1,
    Mb = 2,
}

/// <summary>
/// 应用设置纯数据对象，可被 System.Text.Json 直接序列化。
/// 仅保存与 UI/扫描行为相关的偏好；Scanner 仍只接收纯数据 ScanOptions。
/// </summary>
public sealed class AppSettings
{
    /// <summary>大小列显示单位。</summary>
    public SizeUnitMode UnitMode { get; set; } = SizeUnitMode.Auto;

    /// <summary>是否跟随重解析点（符号链接/junction）递归；false 时只标注不进入。</summary>
    public bool FollowReparsePoints { get; set; }

    /// <summary>是否包含隐藏文件/目录（FILE_ATTRIBUTE_HIDDEN）。</summary>
    public bool IncludeHidden { get; set; } = true;

    /// <summary>是否包含系统文件/目录（FILE_ATTRIBUTE_SYSTEM）。</summary>
    public bool IncludeSystem { get; set; } = true;

    /// <summary>
    /// 24 列可见性，下标即 <see cref="TreeSizeClone.Model.Columns.ColumnId"/> 的数值。
    /// null 或长度不符时视为全部可见。
    /// </summary>
    public bool[]? ColumnVisible { get; set; }

    /// <summary>默认设置：跟随重解析点关闭、隐藏/系统均纳入、自动单位、全列可见。</summary>
    public static AppSettings Default() => new()
    {
        UnitMode = SizeUnitMode.Auto,
        FollowReparsePoints = false,
        IncludeHidden = true,
        IncludeSystem = true,
        ColumnVisible = null,
    };

    /// <summary>取某列是否可见；数组缺失/越界一律视为可见。</summary>
    public bool IsColumnVisible(int columnId)
    {
        if (ColumnVisible is null || columnId < 0 || columnId >= ColumnVisible.Length)
            return true;
        return ColumnVisible[columnId];
    }
}
