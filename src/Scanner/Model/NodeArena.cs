using System.Text;

namespace TreeSizeClone.Scanner.Model;

/// <summary>
/// 分块 arena：节点用裸 struct 数组（每块 64K 节点），名字进 UTF8 字节池。
/// 不使用 class Node 与 List&lt;Node&gt;，避免每节点 16~24 字节对象头与 GC 压力。
/// </summary>
public sealed class NodeArena
{
    public const int BlockSize = 64 * 1024;

    private readonly List<NodeData[]> _blocks = new();
    private readonly List<byte[]> _nameBlocks = new();
    private int _usedInCurrentBlock;
    private int _usedInCurrentNameBlock;

    public int Count { get; private set; }

    public NodeArena(int estimatedNodes = 0)
    {
        _blocks.Add(new NodeData[BlockSize]);
        _nameBlocks.Add(new byte[BlockSize]);
        if (estimatedNodes > 0)
        {
            int blocksNeeded = (estimatedNodes + BlockSize - 1) / BlockSize;
            for (int i = 1; i < blocksNeeded; i++)
            {
                _blocks.Add(new NodeData[BlockSize]);
                _nameBlocks.Add(new byte[BlockSize]);
            }
        }
    }

    public ref NodeData this[int index]
    {
        get
        {
            int block = index / BlockSize;
            int offset = index % BlockSize;
            return ref _blocks[block][offset];
        }
    }

    public int AddNode(in NodeData node, ReadOnlySpan<char> name)
    {
        int blockIndex = _blocks.Count - 1;
        if (_usedInCurrentBlock == BlockSize)
        {
            _blocks.Add(new NodeData[BlockSize]);
            _nameBlocks.Add(new byte[BlockSize]);
            blockIndex++;
            _usedInCurrentBlock = 0;
            _usedInCurrentNameBlock = 0;
        }

        // 名字写入池：池块满了就开新池块，记录绝对偏移
        int nameByteCount = Encoding.UTF8.GetByteCount(name);
        if (_usedInCurrentNameBlock + nameByteCount > BlockSize)
        {
            _nameBlocks.Add(new byte[BlockSize]);
            _usedInCurrentNameBlock = 0;
        }
        int nameAbsoluteOffset = (_nameBlocks.Count - 1) * BlockSize + _usedInCurrentNameBlock;
        Encoding.UTF8.GetBytes(name, _nameBlocks[^1].AsSpan(_usedInCurrentNameBlock, nameByteCount));
        _usedInCurrentNameBlock += nameByteCount;

        int index = blockIndex * BlockSize + _usedInCurrentBlock;
        NodeData copy = node;
        copy.NameOffset = nameAbsoluteOffset;
        copy.NameLength = checked((ushort)nameByteCount);
        _blocks[blockIndex][_usedInCurrentBlock] = copy;
        _usedInCurrentBlock++;
        Count++;
        return index;
    }

    public string GetName(int index)
    {
        ref readonly NodeData n = ref this[index];
        int block = n.NameOffset / BlockSize;
        int offset = n.NameOffset % BlockSize;
        return Encoding.UTF8.GetString(_nameBlocks[block], offset, n.NameLength);
    }

    /// <summary>拼完整路径（按需，不常驻）。</summary>
    public string BuildFullPath(int index)
    {
        var sb = new StringBuilder(260);
        AppendPath(sb, index);
        return sb.ToString();
    }

    private void AppendPath(StringBuilder sb, int index)
    {
        ref readonly NodeData n = ref this[index];
        if (n.ParentIndex >= 0)
        {
            AppendPath(sb, n.ParentIndex);
            sb.Append('\\');
        }
        sb.Append(GetName(index));
    }

    /// <summary>估算每节点平均驻留字节（含名字池摊薄），对应验收 6.2 的 120 B/项。</summary>
    public double BytesPerItem()
    {
        long nodeBytes = (long)_blocks.Count * BlockSize * UnsafeSizeOf();
        long nameBytes = (long)_nameBlocks.Count * BlockSize;
        return (nodeBytes + nameBytes) / (double)Count;
    }

    private static int UnsafeSizeOf() => System.Runtime.InteropServices.Marshal.SizeOf<NodeData>();
}
