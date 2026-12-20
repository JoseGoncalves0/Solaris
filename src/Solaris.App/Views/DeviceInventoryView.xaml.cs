using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Solaris.Optimizations;

namespace Solaris.App.Views;

public partial class DeviceInventoryView : UserControl
{
    List<DriverDeviceInfo> _devices = new();
    bool _updatingCategories;
    public event Action<IReadOnlyList<DriverDeviceInfo>>? InventoryLoaded;
    public event Action<string>? ScanFailed;

    public DeviceInventoryView() => InitializeComponent();

    async void OnScan(object sender, RoutedEventArgs e) => await RefreshAsync();

    public async Task RefreshAsync()
    {
        if (!ScanButton.IsEnabled) return;
        ScanButton.IsEnabled = false;
        LoadingBar.Visibility = Visibility.Visible;
        StatusText.Text = "Consultando dispositivos do Windows…";
        try
        {
            _devices = await Task.Run(() => DriverScanService.ScanDevices());
            UpdateCategories();
            ApplyFilter();
            int missing = _devices.Count(d => d.Status == DriverStatus.MissingDriver);
            int problems = _devices.Count(d => d.Status == DriverStatus.Problem);
            StatusText.Text = $"{_devices.Count} dispositivos encontrados · {missing} sem driver · {problems} com problema";
            if (_devices.Count == 0)
                StatusText.Text = "Nenhum dispositivo retornado. A consulta pode estar indisponível.";
            InventoryLoaded?.Invoke(_devices);
        }
        catch (Exception ex)
        {
            _devices = new();
            ApplyFilter();
            StatusText.Text = "Não foi possível consultar os dispositivos. " + ex.Message;
            ScanFailed?.Invoke(StatusText.Text);
        }
        finally
        {
            ScanButton.IsEnabled = true;
            LoadingBar.Visibility = Visibility.Collapsed;
        }
    }

    void UpdateCategories()
    {
        _updatingCategories = true;
        try
        {
            CategoryFilter.Items.Clear();
            CategoryFilter.Items.Add(new ComboBoxItem { Content = "Todas as categorias" });
            foreach (string category in _devices.Select(d => d.Category)
                .Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c, StringComparer.CurrentCultureIgnoreCase))
                CategoryFilter.Items.Add(new ComboBoxItem { Content = category, Tag = category });
            CategoryFilter.SelectedIndex = 0;
        }
        finally { _updatingCategories = false; }
    }

    void OnFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_updatingCategories && DevicesGrid != null && SearchBox != null &&
            CategoryFilter != null && StatusFilter != null && DetailsText != null) ApplyFilter();
    }

    void OnSearch(object sender, TextChangedEventArgs e)
    {
        if (DevicesGrid != null) ApplyFilter();
    }

    void ApplyFilter()
    {
        string query = SearchBox.Text.Trim();
        string? category = (CategoryFilter.SelectedItem as ComboBoxItem)?.Tag as string;
        string? status = (StatusFilter.SelectedItem as ComboBoxItem)?.Tag as string;
        DevicesGrid.ItemsSource = _devices.Where(d =>
            (category == null || string.Equals(d.Category, category, StringComparison.OrdinalIgnoreCase)) &&
            (status != "missing" || d.Status == DriverStatus.MissingDriver) &&
            (status != "problem" || d.Status == DriverStatus.Problem) &&
            (query.Length == 0 || new[] { d.Name, d.Manufacturer, d.DriverVersion, d.InstanceId, d.Category }
                .Concat(d.HardwareIds)
                .Any(v => v?.Contains(query, StringComparison.OrdinalIgnoreCase) == true)))
            .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        DetailsText.Text = "Selecione um dispositivo para consultar os detalhes.";
    }

    void OnSelection(object sender, SelectionChangedEventArgs e)
    {
        if (DevicesGrid.SelectedItem is not DriverDeviceInfo device) return;
        static string Display(string? value) => string.IsNullOrWhiteSpace(value) ? "Não disponível" : value;
        DetailsText.Text = string.Join(Environment.NewLine, new[]
        {
            device.Name,
            $"Categoria: {Display(device.Category)}",
            $"Fabricante: {Display(device.Manufacturer)}",
            $"Versão: {Display(device.DriverVersion)}",
            $"Data: {Display(device.DriverDate)}",
            $"Provedor: {Display(device.Provider)}",
            $"INF: {Display(device.InfName)}",
            $"Estado: {Display(device.DeviceState)} · Código: {device.ProblemCode}",
            $"Instância: {Display(device.InstanceId)}",
            $"Hardware IDs: {Display(string.Join(", ", device.HardwareIds))}"
        });
    }
}
