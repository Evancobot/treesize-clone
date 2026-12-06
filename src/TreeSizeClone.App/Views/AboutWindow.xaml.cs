using System.Reflection;
using System.Windows;

namespace TreeSizeClone.App.Views;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();

        Version? v = Assembly.GetExecutingAssembly().GetName().Version;
        string version = v is null ? "0.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
        VersionText.Text = $"版本 {version}    运行于 .NET 8 / WPF";
    }
}
