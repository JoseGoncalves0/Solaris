using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Solaris.App.Controls;
using Solaris.Optimizations;

namespace Solaris.App.Views;

public partial class DriverCenterView : UserControl
{
    bool _initialized;
    bool _notify;

    public DriverCenterView()
    {
        InitializeComponent();
        InventoryView.InventoryLoaded += OnInventoryLoaded;
        InventoryView.ScanFailed += message =>
        {
            DeviceCount.Text = DriverCount.Text = AttentionCount.Text = "—";
            OverviewStatus.Text = message;
            if (_notify) (Window.GetWindow(this) as MainWindow)?.ShowToast(message, true);
        };
        Loaded += async (_, _) =>
        {
            if (_initialized) return;
            _initialized = true;
            await RefreshAsync(false);
        };
    }

    async Task RefreshAsync(bool notify)
    {
        if (!RefreshOverviewButton.IsEnabled) return;
        RefreshOverviewButton.IsEnabled = false;
        OverviewLoading.Visibility = Visibility.Visible;
        _notify = notify;
        OverviewStatus.Text = "Consultando dispositivos do Windows…";
        try { await InventoryView.RefreshAsync(); }
        finally
        {
            _notify = false;
            OverviewLoading.Visibility = Visibility.Collapsed;
            RefreshOverviewButton.IsEnabled = true;
        }
    }

    void OnInventoryLoaded(IReadOnlyList<DriverDeviceInfo> devices)
    {
        if (devices.Count == 0)
        {
            DeviceCount.Text = DriverCount.Text = AttentionCount.Text = "—";
            OverviewStatus.Text = "A consulta não retornou dispositivos. Verifique a disponibilidade do inventário.";
            return;
        }
        DeviceCount.Text = devices.Count.ToString("N0");
        int infCount = devices.Select(d => d.InfName)
            .Where(s => !string.IsNullOrWhiteSpace(s) && s != "Não disponível")
            .Distinct(StringComparer.OrdinalIgnoreCase).Count();
        DriverCount.Text = infCount > 0 ? infCount.ToString("N0") : "—";
        int attention = devices.Count(d => d.Status is DriverStatus.MissingDriver or DriverStatus.Problem);
        AttentionCount.Text = attention.ToString("N0");
        OverviewStatus.Text = attention == 0
            ? "Nenhum dispositivo foi classificado como sem driver ou com problema nesta consulta."
            : $"{attention} dispositivo(s) precisam de atenção segundo o inventário.";
        if (_notify) (Window.GetWindow(this) as MainWindow)?.ShowToast("Inventário atualizado.");
    }

    async void OnRefresh(object sender, RoutedEventArgs e) => await RefreshAsync(true);
    void OnOpenInventory(object sender, RoutedEventArgs e) => SelectTab(1);

    void OnTab(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && int.TryParse(button.Tag?.ToString(), out int index))
            SelectTab(index);
    }

    void SelectTab(int index)
    {
        FrameworkElement[] panels = { OverviewPanel, InventoryPanel, UpdatesPanel, BackupsPanel, SetupPanel };
        Button[] tabs = { OverviewTab, InventoryTab, UpdatesTab, BackupsTab, SetupTab };
        if (index < 0 || index >= panels.Length) return;
        for (int i = 0; i < panels.Length; i++)
        {
            panels[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
            tabs[i].Style = (Style)FindResource(i == index ? "Action" : "Ghost");
        }
        Fx.PageEnter(panels[index]);
    }

    void OnSetupChanged(object sender, RoutedEventArgs e)
    {
        if (SetupSteps == null || SetupProgress == null || SetupProgressText == null) return;
        int reviewed = SetupSteps.Children.OfType<CheckBox>().Count(c => c.IsChecked == true);
        SetupProgress.Value = reviewed;
        SetupProgressText.Text = $"{reviewed} de {SetupSteps.Children.Count} etapas revisadas";
    }
}
