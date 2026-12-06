using TreeSizeClone.Scanner.Model;

namespace TreeSizeClone.Model;

/// <summary>
/// 虚拟化树的可见行扁平索引（计划 3.5）。
/// 展开/折叠是"可见行索引的重算"，不是节点重建：节点始终留在 arena 不动，
/// 这里只维护一个按显示顺序排列的节点下标数组 int[]。
/// 不持有任何 UI 对象，可单测。
/// </summary>
public sealed class VisibleRowMap
{
    private readonly NodeArena _arena;
    private readonly int _rootIndex;
    private readonly HashSet<int> _expanded = new();
    private int[] _rows = Array.Empty<int>();
    private bool _dirty = true;

    public VisibleRowMap(NodeArena arena, int rootIndex)
    {
        _arena = arena;
        _rootIndex = rootIndex;
    }

    public int Count
    {
        get { EnsureBuilt(); return _rows.Length; }
    }

    /// <summary>可见行号 -> arena 节点下标。</summary>
    public int NodeAt(int row)
    {
        EnsureBuilt();
        return _rows[row];
    }

    public int DepthAt(int row) => _arena[NodeAt(row)].Depth;

    public bool IsExpanded(int nodeIndex) => _expanded.Contains(nodeIndex);

    public bool HasChildren(int nodeIndex) => _arena[nodeIndex].FirstChildIndex >= 0;

    /// <summary>切换展开态并返回新状态。折叠/展开只改集合 + 置脏，O(1)，重算惰性发生。</summary>
    public bool ToggleExpanded(int nodeIndex)
    {
        if (!HasChildren(nodeIndex)) return false;
        bool nowExpanded;
        if (_expanded.Remove(nodeIndex))
        {
            nowExpanded = false;
        }
        else
        {
            _expanded.Add(nodeIndex);
            nowExpanded = true;
        }
        _dirty = true;
        return nowExpanded;
    }

    public void SetExpanded(int nodeIndex, bool expanded)
    {
        if (!HasChildren(nodeIndex)) return;
        bool changed = expanded ? _expanded.Add(nodeIndex) : _expanded.Remove(nodeIndex);
        if (changed) _dirty = true;
    }

    /// <summary>全部折叠：清空展开集，仅保留根行。</summary>
    public void CollapseAll()
    {
        if (_expanded.Count == 0 && !_dirty) return;
        _expanded.Clear();
        _dirty = true;
    }

    /// <summary>展开指定节点及其全部后代（菜单“展开选中”）。调用方应避免对超大子树使用。</summary>
    public void ExpandNode(int nodeIndex)
    {
        if (!HasChildren(nodeIndex)) return;
        ExpandDescendants(nodeIndex);
        _dirty = true;
    }

    /// <summary>
    /// 从根展开到指定深度：深度 &lt; depth 且有子项的节点全部展开。
    /// depth=1 表示只显示根的直接子项（根展开）。先折叠再按层展开，结果确定。
    /// </summary>
    public void ExpandToDepth(int depth)
    {
        _expanded.Clear();
        if (depth <= 0)
        {
            _dirty = true;
            return;
        }

        // 迭代 DFS，避免对宽树递归；深度达到 depth 的分支不再入栈。
        var stack = new Stack<int>();
        stack.Push(_rootIndex);
        while (stack.Count > 0)
        {
            int node = stack.Pop();
            ref readonly NodeData data = ref _arena[node];
            if (data.Depth >= depth || data.FirstChildIndex < 0) continue;

            _expanded.Add(node);
            int child = data.FirstChildIndex;
            while (child >= 0)
            {
                stack.Push(child);
                child = _arena[child].NextSiblingIndex;
            }
        }
        _dirty = true;
    }

    private void ExpandDescendants(int node)
    {
        // 迭代 DFS 收集所有“有子项”的后代节点加入展开集。
        var stack = new Stack<int>();
        stack.Push(node);
        while (stack.Count > 0)
        {
            int current = stack.Pop();
            int child = _arena[current].FirstChildIndex;
            if (child < 0) continue;
            _expanded.Add(current);
            while (child >= 0)
            {
                stack.Push(child);
                child = _arena[child].NextSiblingIndex;
            }
        }
    }

    /// <summary>取可视窗口 [start, start+count) 的节点下标，供 UI 只渲染这一段。</summary>
    public ReadOnlySpan<int> GetVisibleRange(int start, int count)
    {
        EnsureBuilt();
        if (start < 0) start = 0;
        if (start >= _rows.Length) return ReadOnlySpan<int>.Empty;
        int len = Math.Min(count, _rows.Length - start);
        return _rows.AsSpan(start, len);
    }

    private void EnsureBuilt()
    {
        if (!_dirty) return;
        Rebuild();
        _dirty = false;
    }

    private void Rebuild()
    {
        // 递归先序 DFS：父先入结果，仅当展开时下降。每个节点恰好访问一次。
        // 树深通常几十层，远低于栈上限；兄弟链表保证顺序，无重复入栈风险。
        var list = new List<int>(Math.Max(16, _rows.Length == 0 ? 64 : _rows.Length));
        Visit(_rootIndex, list);
        _rows = list.ToArray();
    }

    private void Visit(int node, List<int> list)
    {
        list.Add(node);
        if (!_expanded.Contains(node)) return;
        int child = _arena[node].FirstChildIndex;
        while (child >= 0)
        {
            Visit(child, list);
            child = _arena[child].NextSiblingIndex;
        }
    }
}
