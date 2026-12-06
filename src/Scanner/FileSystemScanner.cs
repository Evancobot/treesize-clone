using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using TreeSizeClone.Scanner.Model;
using TreeSizeClone.Scanner.Native;
using static TreeSizeClone.Scanner.Native.NativeMethods;

namespace TreeSizeClone.Scanner;

/// <summary>
/// 目录扫描引擎。只做枚举与聚合，不引用任何 UI 类型（计划 4.2 铁律）。
/// M0：单线程 DFS，长路径 \\?\ 前缀，重解析点不跟随，拒绝访问不中断。
/// </summary>
public sealed class FileSystemScanner
{
    private readonly NodeArena _arena = new();
    private readonly List<ScanError> _errors = new();
    private readonly HardLinkIndex _hardLinks = new();
    private readonly Dictionary<string, uint> _clusterSizeCache = new(StringComparer.OrdinalIgnoreCase);
    private ScanOptions _options = ScanOptions.Default;
    private CancellationToken _cancellationToken;
    private bool _cancelled;
    private long _startTimestamp;

    public event EventHandler<ScanProgress>? ProgressChanged;
    private int _progressSinceLastRaise;

    public Task<ScanResult> ScanAsync(string rootPath, ScanOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        _options = options ?? ScanOptions.Default;
        _cancellationToken = cancellationToken;
        _startTimestamp = Environment.TickCount64;
        return Task.Run(() => ScanCore(rootPath), cancellationToken);
    }

    public ScanResult Scan(string rootPath, ScanOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        _options = options ?? ScanOptions.Default;
        _cancellationToken = cancellationToken;
        _startTimestamp = Environment.TickCount64;
        return ScanCore(rootPath);
    }

    private ScanResult ScanCore(string rootPath)
    {
        string normalized = PathHelper.EnsureExtendedPath(Path.GetFullPath(rootPath));
        string displayName = PathHelper.RootDisplayName(rootPath);

        var rootNode = new NodeData
        {
            ParentIndex = -1,
            FirstChildIndex = -1,
            NextSiblingIndex = -1,
            Depth = 0,
            LastWriteUtcTicks = 0,
        };
        int rootIndex = _arena.AddNode(rootNode, displayName);

        ScanDirectory(normalized, rootIndex);

        return new ScanResult
        {
            RootIndex = rootIndex,
            Arena = _arena,
            Errors = _errors,
            Cancelled = _cancelled,
            Elapsed = TimeSpan.FromMilliseconds(Environment.TickCount64 - _startTimestamp),
        };
    }

    private void ScanDirectory(string extendedDirPath, int dirIndex)
    {
        if (_cancellationToken.IsCancellationRequested)
        {
            _cancelled = true;
            return;
        }

        string searchPattern = extendedDirPath + "\\*";
        using SafeFindHandle handle = FindFirstFileExW(
            searchPattern, FINDEX_INFO_LEVELS, out var findData,
            FINDEX_SEARCH_OPS, IntPtr.Zero, FIND_FIRST_EX_LARGE_FETCH);

        if (handle.IsInvalid)
        {
            int err = Marshal.GetLastWin32Error();
            // 空目录返回 ERROR_FILE_NOT_FOUND 是正常的，不算错误
            if (err != ERROR_FILE_NOT_FOUND)
            {
                RecordError(extendedDirPath, err);
                ref var n = ref _arena[dirIndex];
                n.Flags |= NodeFlags.HasError;
            }
            return;
        }

        int lastChild = -1;
        do
        {
            string name = findData.cFileName;
            if (name is "." or "..") continue;

            uint attrs = findData.dwFileAttributes;
            bool isReparse = (attrs & FILE_ATTRIBUTE_REPARSE_POINT) != 0;
            bool isDir = (attrs & FILE_ATTRIBUTE_DIRECTORY) != 0;

            // 设置过滤：隐藏/系统项在进入 reparse/目录/文件任一处理前直接跳过，
            // 不建节点，AggregateUp 自然不计入其大小与计数。
            if ((!_options.IncludeHidden && (attrs & FILE_ATTRIBUTE_HIDDEN) != 0) ||
                (!_options.IncludeSystem && (attrs & FILE_ATTRIBUTE_SYSTEM) != 0))
            {
                continue;
            }

            if (isReparse && !_options.FollowReparsePoints)
            {
                // 不跟随重解析点，单独建节点并标注，防止环导致死循环（计划 3.1）
                int rpIndex = AddChild(dirIndex, ref lastChild, name,
                    isDir ? NodeFlags.ReparsePoint : NodeFlags.ReparsePoint | NodeFlags.IsFile,
                    findData, extendedDirPath);
                continue;
            }

            if (isDir)
            {
                int childIndex = AddChild(dirIndex, ref lastChild, name, NodeFlags.None, findData, extendedDirPath);
                string childPath = extendedDirPath + "\\" + name;
                ScanDirectory(childPath, childIndex);
                if (_cancelled) return;
            }
            else
            {
                AddChild(dirIndex, ref lastChild, name, NodeFlags.IsFile, findData, extendedDirPath);
            }

            if (++_progressSinceLastRaise >= 4096)
            {
                _progressSinceLastRaise = 0;
                RaiseProgress(extendedDirPath);
                if (_cancellationToken.IsCancellationRequested)
                {
                    _cancelled = true;
                    return;
                }
            }
        } while (FindNextFileW(handle, out findData));

        int nextErr = Marshal.GetLastWin32Error();
        if (nextErr != ERROR_NO_MORE_FILES && nextErr != 0)
        {
            RecordError(extendedDirPath, nextErr);
            ref var n = ref _arena[dirIndex];
            n.Flags |= NodeFlags.HasError;
        }
    }

    private int AddChild(int parentIndex, ref int lastChild, string name, NodeFlags flags,
        in WIN32_FIND_DATAW findData, string parentExtendedPath)
    {
        ref var parent = ref _arena[parentIndex];
        int depth = parent.Depth + 1;

        long logical = unchecked((long)(((ulong)findData.dwFileSizeHigh << 32) | findData.dwFileSizeLow));
        long writeTicks = FindDataToTicks(findData.ftLastWriteTime);

        bool isFile = (flags & NodeFlags.IsFile) != 0;
        bool skipSize = false;
        long allocated = 0;
        if (isFile)
        {
            allocated = ComputeAllocatedSize(parentExtendedPath, name, logical, ref flags, ref skipSize);
        }

        var node = new NodeData
        {
            ParentIndex = parentIndex,
            FirstChildIndex = -1,
            NextSiblingIndex = -1,
            Depth = (byte)depth,
            LastWriteUtcTicks = writeTicks,
            SizeLogical = skipSize ? 0 : logical,
            SizeAllocated = skipSize ? 0 : allocated,
            Flags = flags,
            FileCount = isFile ? 1 : 0,
        };

        int index = _arena.AddNode(node, name);

        if (parent.FirstChildIndex < 0)
            parent.FirstChildIndex = index;
        if (lastChild >= 0)
        {
            ref var sibling = ref _arena[lastChild];
            sibling.NextSiblingIndex = index;
        }
        lastChild = index;
        _arena[parentIndex] = parent; // struct 是值拷贝，写回

        // 自底向上沿父链聚合；硬链接副本只占计数，不再贡献大小
        AggregateUp(parentIndex, node.SizeLogical, node.SizeAllocated, isFile ? 1 : 0, isFile ? 0 : 1, writeTicks);
        return index;
    }

    private void AggregateUp(int ancestorIndex, long addLogical, long addAllocated,
        int addFiles, int addFolders, long writeTicks)
    {
        int idx = ancestorIndex;
        while (idx >= 0)
        {
            ref var n = ref _arena[idx];
            n.SizeLogical += addLogical;
            n.SizeAllocated += addAllocated;
            n.FileCount += addFiles;
            n.ChildFolderCount += addFolders;
            if (writeTicks > n.LastWriteUtcTicks) n.LastWriteUtcTicks = writeTicks;
            idx = n.ParentIndex;
        }
    }

    private long ComputeAllocatedSize(string parentExtendedPath, string name, long logical,
        ref NodeFlags flags, ref bool skipSize)
    {
        string fullPath = parentExtendedPath + "\\" + name;

        // 打开句柄拿 BY_HANDLE_FILE_INFORMATION：文件索引用于硬链接去重（计划 3.2）
        using SafeFileHandle handle = CreateFileW(
            fullPath, 0,
            FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
            IntPtr.Zero, OPEN_EXISTING,
            FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);

        if (!handle.IsInvalid && GetFileInformationByHandle(handle, out var info))
        {
            bool firstSeen = _hardLinks.TryRegister(
                info.dwVolumeSerialNumber, info.nFileIndexHigh, info.nFileIndexLow);
            if (!firstSeen)
            {
                flags |= NodeFlags.HardLinkDuplicate;
                skipSize = true;
                return 0;
            }
        }
        // 句柄打不开（拒绝访问等）时不致命：退回 FindFirstFile 的逻辑大小口径继续

        uint high;
        uint compressedLow = GetCompressedFileSizeW(fullPath, out high);
        int err = Marshal.GetLastWin32Error();
        long actualOnDisk;
        if (compressedLow == 0xFFFFFFFF && err != 0)
        {
            // 取不到压缩尺寸时退回按簇对齐估算
            actualOnDisk = RoundToCluster(fullPath, logical);
        }
        else
        {
            actualOnDisk = unchecked((long)(((ulong)high << 32) | compressedLow));
            uint cluster = GetClusterSize(fullPath);
            if (cluster > 0 && actualOnDisk > 0)
                actualOnDisk = ((actualOnDisk + cluster - 1) / cluster) * cluster;
        }
        return actualOnDisk;
    }

    private long RoundToCluster(string fullPath, long logical)
    {
        uint cluster = GetClusterSize(fullPath);
        if (cluster == 0) return logical;
        return ((logical + cluster - 1) / cluster) * cluster;
    }

    private uint GetClusterSize(string extendedPath)
    {
        // 磁盘信息 API 不接受 \\?\ 前缀，先剥掉
        string root = PathHelper.StripExtendedPrefix(PathHelper.GetVolumeRoot(extendedPath));
        if (_clusterSizeCache.TryGetValue(root, out uint cached)) return cached;
        uint cluster = 0;
        if (GetDiskFreeSpaceW(root, out uint sectorsPerCluster, out uint bytesPerSector, out _, out _)
            && sectorsPerCluster > 0 && bytesPerSector > 0)
        {
            cluster = sectorsPerCluster * bytesPerSector;
        }
        _clusterSizeCache[root] = cluster;
        return cluster;
    }

    private static long FindDataToTicks(System.Runtime.InteropServices.ComTypes.FILETIME ft)
    {
        ulong raw = ((ulong)(uint)ft.dwHighDateTime << 32) | (uint)ft.dwLowDateTime;
        return unchecked((long)raw);
    }

    private void RecordError(string path, int win32Error)
    {
        string message = new System.ComponentModel.Win32Exception(win32Error).Message;
        _errors.Add(new ScanError(PathHelper.StripExtendedPrefix(path), win32Error, message));
    }

    private void RaiseProgress(string currentPath)
    {
        var handler = ProgressChanged;
        if (handler is null) return;
        handler.Invoke(this, new ScanProgress
        {
            NodeCount = _arena.Count,
            BytesLogical = _arena[_arena.Count - 1].SizeLogical,
            ErrorCount = _errors.Count,
            CurrentPath = PathHelper.StripExtendedPrefix(currentPath),
        });
    }
}
