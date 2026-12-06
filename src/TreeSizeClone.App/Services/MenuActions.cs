using System.Diagnostics;
using System.IO;
using System.Windows;
using TreeSizeClone.Scanner.Model;

namespace TreeSizeClone.App.Services;

/// <summary>
/// 选中节点的文件系统操作：真实磁盘路径还原、资源管理器定位、剪贴板复制。
/// 全部位于 App 层（允许引用 System.Windows / Process），Scanner 与 Model 不感知。
/// </summary>
public static class MenuActions
{
    /// <summary>
    /// 把 arena 节点还原成真实磁盘绝对路径。
    /// 根节点直接返回本次扫描根；其余节点 = 扫描根 + BuildFullPath 去掉根显示名段。
    /// </summary>
    public static string ResolveFullPath(NodeArena arena, int nodeIndex, int rootIndex, string scanRootRealPath)
    {
        if (nodeIndex == rootIndex)
            return scanRootRealPath;

        string relative = arena.BuildFullPath(nodeIndex);
        string rootName = arena.GetName(rootIndex);

        // BuildFullPath 形如 "rootName\a\b"，去掉首个根名段与分隔符。
        if (relative.StartsWith(rootName, StringComparison.Ordinal))
        {
            relative = relative[rootName.Length..];
            if (relative.StartsWith('\\'))
                relative = relative[1..];
        }

        string root = scanRootRealPath.TrimEnd('\\');
        return string.IsNullOrEmpty(relative) ? root : root + "\\" + relative;
    }

    /// <summary>在资源管理器中打开并选中该文件/目录（explorer /select,）。</summary>
    public static void RevealInExplorer(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath) || !Path.Exists(fullPath))
            return;

        try
        {
            // /select, 参数对含空格/长路径/UNC 路径统一加引号。
            var startInfo = new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{fullPath}\"",
                UseShellExecute = true,
            };
            Process.Start(startInfo);
        }
        catch (Exception)
        {
            // 资源管理器不可用（极少见）时静默忽略，不影响主程序。
        }
    }

    public static void CopyToClipboard(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        try
        {
            Clipboard.SetText(text);
        }
        catch (Exception)
        {
            // 剪贴板被其他进程锁定时 SetText 偶发抛错，忽略即可。
        }
    }
}
