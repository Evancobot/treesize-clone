namespace TreeSizeClone.Scanner.Model;

/// <summary>
/// 固定布局的节点记录。48 字节/节点，按计划 4.3 的字段预算落地。
/// 禁止改成 class：百万节点下对象头会白扔数百 MB。
/// </summary>
public struct NodeData
{
    public int ParentIndex;          // arena 下标，根为 -1
    public int FirstChildIndex;      // -1 = 叶子
    public int NextSiblingIndex;     // -1 = 最后一个兄弟
    public int NameOffset;           // 指向名字池（字节偏移）
    public ushort NameLength;        // 名字 UTF8 字节数
    public ushort Packed;            // 低 8 位 = 深度，高 8 位 = NodeFlags
    public long SizeLogical;         // 逻辑大小（EndOfFile），目录为聚合值
    public long SizeAllocated;       // 实际占用，目录为聚合值
    public long LastWriteUtcTicks;   // 分支内最新写入时间
    public int ChildFolderCount;     // 直接/分支内子目录数（分支聚合）
    public int FileCount;            // 分支内文件数（分支聚合）

    public int Depth
    {
        get => Packed & 0xFF;
        set => Packed = (ushort)((Packed & 0xFF00) | (value & 0xFF));
    }

    public NodeFlags Flags
    {
        get => (NodeFlags)(Packed >> 8);
        set => Packed = (ushort)((Packed & 0x00FF) | ((int)value << 8));
    }
}

[Flags]
public enum NodeFlags : byte
{
    None = 0,
    IsFile = 1,
    ReparsePoint = 2,
    HasError = 4,
    HardLinkDuplicate = 8,
}
