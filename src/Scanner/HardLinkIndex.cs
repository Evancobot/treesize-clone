namespace TreeSizeClone.Scanner;

/// <summary>
/// 硬链接去重：以 (卷序列号, 文件索引高/低位) 为键，同一物理文件只计一次大小。
/// 否则 C:\Windows\WinSxS 会被放大到离谱（计划 3.2）。
/// </summary>
internal sealed class HardLinkIndex
{
    private readonly HashSet<FileKey> _seen = new();

    /// <summary>true = 首次出现，应计入；false = 硬链接副本，跳过其大小。</summary>
    public bool TryRegister(uint volumeSerial, uint indexHigh, uint indexLow)
    {
        // 三段各 32 位无法无损塞进 64 位，用 96 位值类型做键
        var key = new FileKey(volumeSerial, indexHigh, indexLow);
        return _seen.Add(key);
    }

    private readonly record struct FileKey(uint VolumeSerial, uint IndexHigh, uint IndexLow);
}
