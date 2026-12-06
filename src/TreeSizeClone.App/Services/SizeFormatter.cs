using TreeSizeClone.App.Settings;

namespace TreeSizeClone.App.Services;

/// <summary>
/// 字节数格式化：自动模式沿用原 1024 进制自动进位（B/KB/MB/GB/TB/PB，两位小数）；
/// KB/MB 模式固定单位不进位，配合设置菜单切换全局大小显示口径。
/// </summary>
public static class SizeFormatter
{
    private static readonly string[] AutoUnits = { "B", "KB", "MB", "GB", "TB", "PB" };

    public static string Format(long bytes, SizeUnitMode mode) => mode switch
    {
        SizeUnitMode.Kb => $"{bytes / 1024.0:F2} KB",
        SizeUnitMode.Mb => $"{bytes / (1024.0 * 1024.0):F2} MB",
        _ => FormatAuto(bytes),
    };

    private static string FormatAuto(long bytes)
    {
        // 目录聚合可能短暂出现 0；负数在正常扫描中不会出现，按 0 兜底。
        if (bytes <= 0) return "0 B";

        double value = bytes;
        int unit = 0;
        while (value >= 1024.0 && unit < AutoUnits.Length - 1)
        {
            value /= 1024.0;
            unit++;
        }

        // 字节为整数显示，其余保留两位小数。
        return unit == 0
            ? $"{bytes} B"
            : $"{value:F2} {AutoUnits[unit]}";
    }
}
