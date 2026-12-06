using System.Windows;
using System.Windows.Controls;
using TreeSizeClone.App.ViewModels;

namespace TreeSizeClone.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
    }

    // 详情表跟随树中选中节点：选中哪个目录，就列出它的直接子项
    private void TreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is TreeNodeViewModel node)
        {
            node.EnsureChildrenLoaded();
            DetailList.ItemsSource = node.Children;
            _viewModel.SelectedPath = node.Name;
        }
    }
}
