using System.Windows;
using Solaris.App.Services;

namespace Solaris.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        string? migrationMessage = AppPaths.CopyLegacyData();
        if (migrationMessage != null) MessageBox.Show(migrationMessage, "SOLARIS", MessageBoxButton.OK, MessageBoxImage.Warning);
        AppSettings.Load();
        ThemeService.Apply(AppSettings.ReadAccent(), AppSettings.ReadLightMode());
        base.OnStartup(e);
    }
}
