using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TreeSizeClone.App.Services;
using TreeSizeClone.App.Settings;
using TreeSizeClone.App.ViewModels;
using TreeSizeClone.Model;
using TreeSizeClone.Scanner.Model;

namespace TreeSizeClone.App.Controls;

/// <summary>
/// 自绘虚拟化树（计划 3.5）。整棵树不实例化任何 TreeViewItem：
/// 只为"可视行 + 上下缓冲行"创建绘制指令，滚动时复用同一个 DrawingVisual 重绘。
/// 节点始终留在 arena，可见顺序由 VisibleRowMap 提供，展开/折叠只重算索引。
/// 宿主需放在 ScrollViewer 里，控件自身高度 = 总行数 * 行高，由滚动事件驱动重绘。
/// </summary>
public sealed class VirtualTreePresenter : FrameworkElement
{
    private const double IndentPerDepth = 18;
    private const double GlyphWidth = 16;
    private const int OverscanRows = 8;

    private readonly DrawingVisual _visual = new();
    private ScrollViewer? _scrollViewer;
    private NodeArena? _arena;
    private VisibleRowMap? _rows;
    private double _verticalOffset;
    private double _viewportHeight;

    public static readonly DependencyProperty RowHeightProperty =
        DependencyProperty.Register(nameof(RowHeight), typeof(double), typeof(VirtualTreePresenter),
            new FrameworkPropertyMetadata(20.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double RowHeight
    {
        get => (double)GetValue(RowHeightProperty);
        set => SetValue(RowHeightProperty, value);
    }

    public int SelectedNodeIndex { get; private set; } = -1;

    public event EventHandler<int>? SelectionChanged;
    public event EventHandler<int>? ExpandedToggled;

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _visual;

    public void SetData(NodeArena arena, VisibleRowMap rows)
    {
        _arena = arena;
        _rows = rows;
        SelectedNodeIndex = -1;
        InvalidateMeasureAndRedraw();
    }

    /// <summary>展开/折叠或数据变化后调用：可见行已重算，刷新高度与绘制。</summary>
    public void Refresh() => InvalidateMeasureAndRedraw();

    private void InvalidateMeasureAndRedraw()
    {
        InvalidateMeasure();
        RebuildVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        int count = _rows?.Count ?? 0;
        double width = double.IsInfinity(availableSize.Width) ? 800 : availableSize.Width;
        return new Size(width, count * RowHeight);
    }

    protected override void OnVisualParentChanged(DependencyObject oldParent)
    {
        base.OnVisualParentChanged(oldParent);
        _scrollViewer = this.FindAncestor<ScrollViewer>();
        if (_scrollViewer is not null)
        {
            // ScrollChanged 是路由事件，滚动宿主时这里能拿到偏移与视口高
            _scrollViewer.ScrollChanged += OnScrollChanged;
            _viewportHeight = _scrollViewer.ViewportHeight;
        }
    }

    private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        _verticalOffset = e.VerticalOffset;
        _viewportHeight = e.ViewportHeight;
        RebuildVisual();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        RebuildVisual();
    }

    private void RebuildVisual()
    {
        if (_arena is null || _rows is null || RowHeight <= 0) return;

        int total = _rows.Count;
        int firstVisible = (int)Math.Floor(_verticalOffset / RowHeight);
        int visibleCount = (int)Math.Ceiling((_viewportHeight <= 0 ? ActualHeight : _viewportHeight) / RowHeight);
        int start = Math.Max(0, firstVisible - OverscanRows);
        int take = Math.Min(total - start, visibleCount + OverscanRows * 2);
        if (take <= 0) return;

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        using DrawingContext dc = _visual.RenderOpen();
        double top = start * RowHeight - _verticalOffset;

        var bgBrush = new SolidColorBrush(Colors.Transparent);
        var selectedBrush = new SolidColorBrush(Color.FromRgb(0xCC, 0xE8, 0xFF));
        var textBrush = Brushes.Black;
        var dimBrush = Brushes.Gray;
        var glyphBrush = Brushes.DimGray;
        var reparseBrush = new SolidColorBrush(Color.FromRgb(0xB2, 0x6A, 0x00));
        var typeface = new Typeface("Segoe UI");

        ReadOnlySpan<int> window = _rows.GetVisibleRange(start, take);
        for (int i = 0; i < window.Length; i++)
        {
            int nodeIndex = window[i];
            double y = top + i * RowHeight;
            ref readonly NodeData n = ref _arena[nodeIndex];
            bool isSelected = nodeIndex == SelectedNodeIndex;

            if (isSelected)
                dc.DrawRectangle(selectedBrush, null, new Rect(0, y, Math.Max(ActualWidth, 800), RowHeight));
            else
                dc.DrawRectangle(bgBrush, null, Rect.Empty);

            double x = n.Depth * IndentPerDepth + 2;

            // 展开/折叠小三角
            if (_rows.HasChildren(nodeIndex))
            {
                bool expanded = _rows.IsExpanded(nodeIndex);
                DrawGlyph(dc, glyphBrush, new Point(x + 4, y + RowHeight / 2), expanded);
            }
            x += GlyphWidth;

            // 类型标记：[D] 目录 / [F] 文件，重解析点加色
            string marker = (n.Flags & NodeFlags.IsFile) != 0 ? "[F]" : "[D]";
            DrawText(dc, marker, typeface, dimBrush, x, y, dpi);
            x += 28;

            DrawText(dc, _arena.GetName(nodeIndex), typeface, textBrush, x, y, dpi);

            double sizeX = x + 260;
            string sizeText = SizeFormatter.Format(n.SizeLogical, AppSettingsService.Instance.Current.UnitMode);
            DrawText(dc, sizeText, typeface, dimBrush, sizeX, y, dpi);

            if ((n.Flags & NodeFlags.ReparsePoint) != 0)
                DrawText(dc, "重解析点", typeface, reparseBrush, sizeX + 110, y, dpi);
            if ((n.Flags & NodeFlags.HasError) != 0)
                DrawText(dc, "!", new Typeface("Segoe UI Semibold"), Brushes.Red, sizeX + 180, y, dpi);
        }
    }

    private static void DrawGlyph(DrawingContext dc, Brush brush, Point center, bool expanded)
    {
        var geometry = new StreamGeometry();
        using (StreamGeometryContext ctx = geometry.Open())
        {
            double s = 4;
            if (expanded)
            {
                // 向下三角
                ctx.BeginFigure(new Point(center.X - s, center.Y - s / 2), true, true);
                ctx.LineTo(new Point(center.X + s, center.Y - s / 2), true, false);
                ctx.LineTo(new Point(center.X, center.Y + s), true, false);
            }
            else
            {
                // 向右三角
                ctx.BeginFigure(new Point(center.X - s / 2, center.Y - s), true, true);
                ctx.LineTo(new Point(center.X - s / 2, center.Y + s), true, false);
                ctx.LineTo(new Point(center.X + s, center.Y), true, false);
            }
        }
        dc.DrawGeometry(brush, null, geometry);
    }

    private static void DrawText(DrawingContext dc, string text, Typeface typeface, Brush brush,
        double x, double y, double dpi)
    {
        var formatted = new FormattedText(
            text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            typeface, 12.5, brush, dpi)
        {
            MaxTextHeight = 16,
            Trimming = TextTrimming.CharacterEllipsis,
            MaxTextWidth = 400,
        };
        dc.DrawText(formatted, new Point(x, y + 2));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_rows is null) return;

        Point pos = e.GetPosition(this);
        int row = (int)Math.Floor((pos.Y + _verticalOffset) / RowHeight);
        if (row < 0 || row >= _rows.Count) return;

        int nodeIndex = _rows.NodeAt(row);
        ref readonly NodeData n = ref _arena![nodeIndex];

        // 点在该深度的三角热区内则折叠/展开，否则仅选中
        double glyphStart = n.Depth * IndentPerDepth + 2;
        bool clickedGlyph = pos.X >= glyphStart && pos.X <= glyphStart + GlyphWidth;
        if (clickedGlyph && _rows.HasChildren(nodeIndex))
        {
            _rows.ToggleExpanded(nodeIndex);
            ExpandedToggled?.Invoke(this, nodeIndex);
            InvalidateMeasureAndRedraw();
            return;
        }

        if (SelectedNodeIndex != nodeIndex)
        {
            SelectedNodeIndex = nodeIndex;
            SelectionChanged?.Invoke(this, nodeIndex);
            RebuildVisual();
        }
    }
}

internal static class VisualTreeHelperExtensions
{
    public static T? FindAncestor<T>(this DependencyObject current) where T : DependencyObject
    {
        DependencyObject? node = VisualTreeHelper.GetParent(current);
        while (node is not null && node is not T)
            node = VisualTreeHelper.GetParent(node);
        return node as T;
    }
}
