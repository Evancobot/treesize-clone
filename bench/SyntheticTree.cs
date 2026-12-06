using TreeSizeClone.Scanner.Model;

namespace TreeSizeClone.Bench;

/// <summary>
/// 在内存里直接造一棵平衡树（不碰文件系统），用于可重复的 M1 性能验收。
/// 结构：branching 叉树，深度按目标节点数自动推算。
/// </summary>
public static class SyntheticTree
{
    public static (NodeArena arena, int rootIndex) Build(int targetNodeCount, int branching)
    {
        var arena = new NodeArena(targetNodeCount);
        int root = arena.AddNode(new NodeData
        {
            ParentIndex = -1,
            FirstChildIndex = -1,
            NextSiblingIndex = -1,
            Depth = 0,
            SizeLogical = 0,
            LastWriteUtcTicks = 1,
        }, "root");

        var rng = new Random(20261206);
        int created = 1;
        // BFS 队列：按层级造目录，保证每个父节点的子项连续、兄弟链无跨父复用
        var dirQueue = new Queue<int>();
        dirQueue.Enqueue(root);

        while (dirQueue.Count > 0 && created < targetNodeCount)
        {
            int parent = dirQueue.Dequeue();
            int depth = arena[parent].Depth;
            int childCount = Math.Min(branching, targetNodeCount - created);
            int lastSibling = -1;

            for (int i = 0; i < childCount; i++)
            {
                bool isFile = rng.NextDouble() < 0.6;
                long size = rng.NextInt64(1, 1 << 28);
                var node = new NodeData
                {
                    ParentIndex = parent,
                    FirstChildIndex = -1,
                    NextSiblingIndex = -1,
                    Depth = (byte)(depth + 1),
                    SizeLogical = isFile ? size : 0,
                    SizeAllocated = isFile ? (size + 4095) & ~4095L : 0,
                    LastWriteUtcTicks = rng.NextInt64(1, long.MaxValue),
                    FileCount = isFile ? 1 : 0,
                    ChildFolderCount = isFile ? 0 : 1,
                    Flags = isFile ? NodeFlags.IsFile : NodeFlags.None,
                };
                int idx = arena.AddNode(node, isFile ? $"f{created}.dat" : $"d{created}");
                created++;

                // 每次经索引器回写父节点，不在 AddNode（可能触发块增长）之外长期持有 ref，
                // 避免依赖“块数组不被 List 扩容搬移”这一实现细节。
                if (arena[parent].FirstChildIndex < 0)
                    arena[parent].FirstChildIndex = idx;
                if (lastSibling >= 0)
                    arena[lastSibling].NextSiblingIndex = idx;
                lastSibling = idx;

                // 新目录入队，稍后给它造子项；文件不入队
                if (!isFile && created < targetNodeCount) dirQueue.Enqueue(idx);
            }
        }

        // 自底向上聚合，模拟真实扫描结果
        AggregateAll(arena, root);
        return (arena, root);
    }

    /// <summary>
    /// 造“大扇出”树：root 下挂 wideCount 个直接子项（其中部分是带子项的目录），
    /// 专门压测大目录展开/折叠的可见行重算，以及长可见行列表上的滚动窗口查询。
    /// 返回 (arena, root, wideDir)：wideDir 是拥有最多直接子项的目录节点。
    /// </summary>
    public static (NodeArena arena, int rootIndex, int wideDir) BuildWide(int targetNodeCount, int wideCount)
    {
        var arena = new NodeArena(targetNodeCount);
        var rng = new Random(20261206);
        int root = arena.AddNode(new NodeData
        {
            ParentIndex = -1,
            FirstChildIndex = -1,
            NextSiblingIndex = -1,
            Depth = 0,
            LastWriteUtcTicks = 1,
        }, "root");

        int created = 1;
        int wideDir = -1;
        int lastSibling = -1;
        int actualWide = Math.Min(wideCount, targetNodeCount - 1);

        for (int i = 0; i < actualWide && created < targetNodeCount; i++)
        {
            // 约一半造目录、一半造文件；第一个目录作为“大目录”再挂一层子项，制造深层可见行
            bool makeDir = i % 2 == 0;
            int idx = arena.AddNode(new NodeData
            {
                ParentIndex = root,
                FirstChildIndex = -1,
                NextSiblingIndex = -1,
                Depth = 1,
                SizeLogical = makeDir ? 0 : rng.NextInt64(1, 1 << 28),
                SizeAllocated = makeDir ? 0 : rng.NextInt64(1, 1 << 28),
                LastWriteUtcTicks = rng.NextInt64(1, long.MaxValue),
                FileCount = makeDir ? 0 : 1,
                ChildFolderCount = makeDir ? 1 : 0,
                Flags = makeDir ? NodeFlags.None : NodeFlags.IsFile,
            }, makeDir ? $"wd{i}" : $"wf{i}.dat");
            created++;

            if (arena[root].FirstChildIndex < 0) arena[root].FirstChildIndex = idx;
            if (lastSibling >= 0) arena[lastSibling].NextSiblingIndex = idx;
            lastSibling = idx;

            if (makeDir && wideDir < 0)
            {
                wideDir = idx;
                // 给这个大目录挂一层孙项，展开它时可见行会进一步增长
                int grandLast = -1;
                int grandCount = Math.Min(2000, targetNodeCount - created);
                for (int g = 0; g < grandCount; g++)
                {
                    int gIdx = arena.AddNode(new NodeData
                    {
                        ParentIndex = idx,
                        FirstChildIndex = -1,
                        NextSiblingIndex = -1,
                        Depth = 2,
                        SizeLogical = rng.NextInt64(1, 1 << 28),
                        SizeAllocated = rng.NextInt64(1, 1 << 28),
                        LastWriteUtcTicks = rng.NextInt64(1, long.MaxValue),
                        FileCount = 1,
                        Flags = NodeFlags.IsFile,
                    }, $"g{g}.dat");
                    created++;
                    if (arena[idx].FirstChildIndex < 0) arena[idx].FirstChildIndex = gIdx;
                    if (grandLast >= 0) arena[grandLast].NextSiblingIndex = gIdx;
                    grandLast = gIdx;
                }
            }
        }

        AggregateAll(arena, root);
        return (arena, root, wideDir);
    }

    private static void AggregateAll(NodeArena arena, int root)
    {
        // 后序遍历：先处理子，再把值并到父
        var order = new List<int>(arena.Count);
        var stack = new Stack<int>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            int n = stack.Pop();
            order.Add(n);
            int c = arena[n].FirstChildIndex;
            while (c >= 0) { stack.Push(c); c = arena[c].NextSiblingIndex; }
        }
        for (int i = order.Count - 1; i >= 0; i--)
        {
            int n = order[i];
            int parent = arena[n].ParentIndex;
            if (parent < 0) continue;
            ref var p = ref arena[parent];
            p.SizeLogical += arena[n].SizeLogical;
            p.SizeAllocated += arena[n].SizeAllocated;
            p.FileCount += arena[n].FileCount;
            p.ChildFolderCount += arena[n].ChildFolderCount;
            if (arena[n].LastWriteUtcTicks > p.LastWriteUtcTicks)
                p.LastWriteUtcTicks = arena[n].LastWriteUtcTicks;
        }
    }
}
