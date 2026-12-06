using System.IO;
using System.Text;
using TreeSizeClone.App.ViewModels;
using TreeSizeClone.Model.Columns;

namespace TreeSizeClone.App.Services;

/// <summary>
/// 详情表 CSV 导出：按可见列顺序输出当前 DetailRows。
/// 即时列取真实值，懒加载列尚未实现，导出占位 "—"。
/// 写 UTF-8 BOM，保证 Excel 直接打开中文不乱码；字段按 RFC 4180 转义。
/// </summary>
public static class CsvExporter
{
    public static void Export(IEnumerable<DetailRowViewModel> rows, IReadOnlyList<ColumnSchema> visibleColumns, string path)
    {
        var sb = new StringBuilder();

        // 表头
        for (int i = 0; i < visibleColumns.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(Escape(visibleColumns[i].Title));
        }
        sb.AppendLine();

        foreach (var row in rows)
        {
            for (int i = 0; i < visibleColumns.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(Escape(GetCellText(row, visibleColumns[i].Id)));
            }
            sb.AppendLine();
        }

        // new UTF8Encoding(true) 写入 BOM
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }

    private static string GetCellText(DetailRowViewModel row, ColumnId id)
    {
        // 懒列 M2 才实现，统一占位；即时列与详情表展示口径保持一致。
        if (ColumnCatalog.Get(id).Availability == ColumnAvailability.Lazy)
            return row[(int)id];

        return id switch
        {
            ColumnId.Name => row.Name,
            ColumnId.SizeLogical => row.SizeDisplay,
            ColumnId.SizeAllocated => row.AllocatedDisplay,
            ColumnId.PercentOfParent => row.PercentOfParent.ToString("F2"),
            ColumnId.FileCount => row.FileCount.ToString(),
            ColumnId.FolderCount => row.FolderCount.ToString(),
            ColumnId.LastWriteTime => row.LastWrite.ToString("yyyy-MM-dd HH:mm"),
            ColumnId.FullPath => row.FullPath,
            ColumnId.Extension => row.Extension,
            ColumnId.Depth => row.Depth.ToString(),
            ColumnId.IsReparsePoint => row.IsReparsePoint ? "是" : "",
            ColumnId.IsHardLinkDuplicate => row.IsHardLinkDuplicate ? "是" : "",
            ColumnId.HasError => row.HasError ? "是" : "",
            _ => row[(int)id],
        };
    }

    private static string Escape(string? value)
    {
        value ??= "";
        bool needQuote = value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r');
        if (!needQuote) return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
