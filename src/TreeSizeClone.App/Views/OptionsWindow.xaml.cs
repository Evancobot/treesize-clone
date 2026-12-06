using System.Windows;
using System.Windows.Controls;
using TreeSizeClone.App.Settings;
using TreeSizeClone.Model.Columns;

namespace TreeSizeClone.App.Views;

public partial class OptionsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly CheckBox[] _columnChecks;

    /// <summary>构造时传入当前设置的副本；确定后通过 <see cref="Result"/> 回传，取消则不修改。</summary>
    public OptionsWindow(AppSettings current)
    {
        InitializeComponent();

        // 编辑副本，取消时直接丢弃，不影响全局当前设置。
        _settings = new AppSettings
        {
            UnitMode = current.UnitMode,
            FollowReparsePoints = current.FollowReparsePoints,
            IncludeHidden = current.IncludeHidden,
            IncludeSystem = current.IncludeSystem,
            ColumnVisible = current.ColumnVisible is null
                ? null
                : (bool[])current.ColumnVisible.Clone(),
        };

        UnitAuto.IsChecked = _settings.UnitMode == SizeUnitMode.Auto;
        UnitKb.IsChecked = _settings.UnitMode == SizeUnitMode.Kb;
        UnitMb.IsChecked = _settings.UnitMode == SizeUnitMode.Mb;

        ChkFollowReparse.IsChecked = _settings.FollowReparsePoints;
        ChkIncludeHidden.IsChecked = _settings.IncludeHidden;
        ChkIncludeSystem.IsChecked = _settings.IncludeSystem;

        // 24 列勾选框，顺序与 ColumnCatalog 一致；懒列标注（M2）。
        _columnChecks = new CheckBox[ColumnCatalog.All.Count];
        for (int i = 0; i < ColumnCatalog.All.Count; i++)
        {
            ColumnSchema col = ColumnCatalog.All[i];
            string suffix = col.Availability == ColumnAvailability.Lazy ? "（M2 懒加载）" : "";
            var cb = new CheckBox
            {
                Content = $"{col.Title}{suffix}",
                IsChecked = _settings.IsColumnVisible((int)col.Id),
                Margin = new Thickness(0, 2, 0, 2),
            };
            _columnChecks[i] = cb;
            ColumnsPanel.Children.Add(cb);
        }
    }

    /// <summary>用户确定后的编辑结果；取消时为 null。</summary>
    public AppSettings? Result { get; private set; }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        _settings.UnitMode = UnitKb.IsChecked == true ? SizeUnitMode.Kb
            : UnitMb.IsChecked == true ? SizeUnitMode.Mb
            : SizeUnitMode.Auto;

        _settings.FollowReparsePoints = ChkFollowReparse.IsChecked == true;
        _settings.IncludeHidden = ChkIncludeHidden.IsChecked == true;
        _settings.IncludeSystem = ChkIncludeSystem.IsChecked == true;

        var visible = new bool[_columnChecks.Length];
        for (int i = 0; i < _columnChecks.Length; i++)
            visible[i] = _columnChecks[i].IsChecked == true;
        _settings.ColumnVisible = visible;

        Result = _settings;
        DialogResult = true;
    }
}
