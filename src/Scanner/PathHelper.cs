using System.Text;

namespace TreeSizeClone.Scanner;

/// <summary>
/// 长路径统一走 \\?\ 前缀（计划 3.1），否则超过 260 字符的目录会被静默跳过。
/// </summary>
public static class PathHelper
{
    private const string ExtendedPrefix = @"\\?\";
    private const string ExtendedUncPrefix = @"\\?\UNC\";

    public static string EnsureExtendedPath(string path)
    {
        if (path.StartsWith(ExtendedPrefix, StringComparison.Ordinal)) return path;

        if (path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            // UNC: \\server\share -> \\?\UNC\server\share
            return ExtendedUncPrefix + path[2..];
        }
        return ExtendedPrefix + path;
    }

    public static string StripExtendedPrefix(string path)
    {
        if (path.StartsWith(ExtendedUncPrefix, StringComparison.Ordinal))
            return @"\\" + path[ExtendedUncPrefix.Length..];
        if (path.StartsWith(ExtendedPrefix, StringComparison.Ordinal))
            return path[ExtendedPrefix.Length..];
        return path;
    }

    /// <summary>从扩展路径取卷根，如 \\?\D:\dir -&gt; \\?\D:\ ，供磁盘 API 使用。</summary>
    public static string GetVolumeRoot(string extendedPath)
    {
        // 形如 \\?\D:\...：索引 0..3 是前缀 \\?\，4=盘符、5=冒号、6=反斜杠，根取前 7 字符
        if (extendedPath.Length >= 7 && extendedPath[0] == '\\' && extendedPath[5] == ':')
            return extendedPath[..7];
        // UNC 卷根按 \\?\UNC\server\share 估算
        if (extendedPath.StartsWith(ExtendedUncPrefix, StringComparison.Ordinal))
        {
            var rest = extendedPath[ExtendedUncPrefix.Length..];
            int first = rest.IndexOf('\\');
            if (first < 0) return extendedPath + '\\';
            int second = rest.IndexOf('\\', first + 1);
            return second < 0 ? extendedPath + '\\' : extendedPath[..(ExtendedUncPrefix.Length + second + 1)];
        }
        return extendedPath + '\\';
    }

    public static string RootDisplayName(string originalPath)
    {
        string full = Path.GetFullPath(originalPath).TrimEnd('\\');
        int lastSep = full.LastIndexOf('\\');
        return lastSep >= 0 ? full[(lastSep + 1)..] : full;
    }
}
