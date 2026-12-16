using System.Reflection;
using System.Windows;

namespace RecoverDesk.App;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        Title = UiText.Pick("À propos de CHRONOAERIS", "About CHRONOAERIS");
        var version = typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        VersionLabel.Text = $"Version {version?.InformationalVersion.Split('+')[0]}   ·   © Ali Jamil";
    }
}