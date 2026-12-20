using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Solaris.App.Controls;
using Solaris.App.Services;
using Solaris.Hardware;

namespace Solaris.App.Views;

public partial class HardwareView : UserControl
{
    readonly MainWindow _window;
    readonly StringBuilder _report = new();
    string _batteryReport = "== Bateria ==\nConsulta pendente.\n";
    TextBlock? _uptime, _ram, _ramUsage;

    public HardwareView(SystemInfo i, MainWindow window)
    {
        _window = window;
        InitializeComponent();

        // Faixa de resumo rápido
        AddSummaryTile("PROCESSADOR", i.CpuName, $"{i.Cores} núcleos · {i.Threads} threads");
        AddSummaryTile("PLACA DE VÍDEO", FirstGpuName(i.Gpus), "Adaptador principal");
        string board = i.BoardMaker != SystemInfo.NA && i.BoardModel != SystemInfo.NA
            ? $"{i.BoardMaker} {i.BoardModel}"
            : i.BoardMaker != SystemInfo.NA ? i.BoardMaker : i.BoardModel;
        AddSummaryTile("PLACA-MÃE", board, $"BIOS {i.BiosVersion}");
        AddSummaryTile("SISTEMA", i.OsName, i.OsBuild);

        // 1. Processador
        AddCard("\uE950", "Processador", "CPU",
            ("Modelo", i.CpuName),
            ("Fabricante", i.CpuVendor),
            ("Núcleos físicos", i.Cores),
            ("Threads lógicas", i.Threads),
            ("Frequência base", i.CpuBaseClock));

        // 2. Placa de vídeo
        var gpuNames = ParseGpuModels(i.Gpus);
        AddCard("\uE7F4", "Placa de vídeo", "GPU", gpuNames.Length > 0
            ? gpuNames.Select((g, idx) => (gpuNames.Length == 1 ? "Adaptador" : $"Adaptador {idx + 1}", g)).ToArray()
            : new[] { ("Adaptadores", SystemInfo.NA) });

        // 3. Placa-mãe
        AddCard("\uE964", "Placa-mãe", "BOARD",
            ("Fabricante", i.BoardMaker),
            ("Modelo", i.BoardModel));

        // 4. Memória RAM
        var ramPanel = AddCard("\uE9D9", "Memória RAM", "RAM");
        var installed = i.InstalledMemoryGb is double gb ? $"{gb:0.0} GB" : SystemInfo.NA;
        AddStaticRow(ramPanel, "Memória instalada", installed);
        _report.AppendLine($"Memória instalada: {installed}");
        _ram = AddDynamicRow(ramPanel, "Total utilizável", "...");
        _ramUsage = AddDynamicRow(ramPanel, "Uso atual", "...");
        AddStaticRow(ramPanel, "Módulos, tipo e timings", SystemInfo.NA);
        _report.AppendLine($"Módulos, tipo e timings: {SystemInfo.NA}");

        // 5. Armazenamento (com barras visuais)
        var diskPanel = AddCard("\uEDA2", "Armazenamento", "DISCOS");
        AddDriveRows(diskPanel);

        var batteryPanel = AddCard("\uE850", "Bateria", "ENERGIA");
        AddStaticRow(batteryPanel, "Estado", "Consultando Windows…");

        // 6. BIOS
        AddCard("\uE950", "BIOS / Firmware", "BIOS",
            ("Versão da BIOS", i.BiosVersion),
            ("Data da BIOS", i.BiosDate),
            ("Fabricante da placa", i.BoardMaker));

        // 7. Windows
        var winPanel = AddCard("\uE7F8", "Windows", "OS",
            ("Edição", i.OsName),
            ("Versão / Build", i.OsBuild),
            ("Arquitetura", i.OsArch),
            ("Nome do computador", i.ComputerName));
        _uptime = AddDynamicRow(winPanel, "Tempo desde o boot", "...");

        // 8. Drivers
        var driverRows = ParseDrivers(i.Gpus);
        var drvPanel = AddCard("\uE90F", "Drivers", "DRIVERS",
            driverRows.Length > 0
                ? driverRows
                : new[] { ("Drivers de vídeo", SystemInfo.NA) });
        AddStaticRow(drvPanel, "Outros dispositivos", "Consulte no Gerenciador de Dispositivos do Windows");
        _report.AppendLine("Outros dispositivos: consulte no Gerenciador de Dispositivos do Windows");
        var devBtn = new Button
        {
            Content = "Abrir Gerenciador de Dispositivos",
            Style = (Style)FindResource("Ghost"),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 10, 0, 0),
        };
        devBtn.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo("devmgmt.msc") { UseShellExecute = true }); }
            catch (Exception ex) { _window.ShowToast("Não foi possível abrir: " + ex.Message, isError: true); }
        };
        drvPanel.Children.Add(devBtn);

        bool first = true;
        Loaded += async (_, _) =>
        {
            if (!first) return;
            first = false;
            int idx = 0;
            foreach (UIElement child in Cards.Children) Fx.FadeIn(child, 55 * idx++, 300);
            await LoadBatteryAsync(batteryPanel);
        };
    }

    async Task LoadBatteryAsync(StackPanel panel)
    {
        var result = await Task.Run(BatteryReader.Read);
        panel.Children.Clear();
        var report = new StringBuilder("== Bateria ==\n");
        void Row(string key, string value)
        {
            AddStaticRow(panel, key, value);
            report.AppendLine($"{key}: {value}");
        }
        if (!result.Available)
            Row("Estado", "Consulta WMI indisponível");
        else if (result.Batteries.Count == 0)
            Row("Estado", "Nenhuma bateria informada pelo Windows");
        else
        {
            foreach (var battery in result.Batteries)
            {
                Row("Bateria", battery.Name);
                Row("Carga", battery.ChargePercent is int charge ? $"{charge}%" : SystemInfo.NA);
                Row("Estado", battery.Status ?? SystemInfo.NA);
                Row("Capacidade de projeto", battery.DesignCapacityMWh is long design ? $"{design} mWh" : SystemInfo.NA);
                Row("Carga completa", battery.FullChargeCapacityMWh is long full ? $"{full} mWh" : SystemInfo.NA);
                Row("Desgaste estimado", battery.WearPercent is double wear ? $"{wear:0.0}%" : SystemInfo.NA);
                Row("Ciclos", battery.CycleCount?.ToString() ?? SystemInfo.NA);
            }
        }
        _batteryReport = report.ToString();
    }

    static string FirstGpuName(string gpus)
    {
        var list = ParseGpuModels(gpus);
        return list.Length > 0 ? list[0] : SystemInfo.NA;
    }

    static string[] ParseGpuModels(string gpus)
    {
        if (string.IsNullOrWhiteSpace(gpus) || gpus == SystemInfo.NA) return Array.Empty<string>();
        return gpus.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line =>
            {
                int idx = line.IndexOf("  (driver ", StringComparison.OrdinalIgnoreCase);
                return idx >= 0 ? line[..idx].Trim() : line.Trim();
            })
            .ToArray();
    }

    static (string Key, string Value)[] ParseDrivers(string gpus)
    {
        if (string.IsNullOrWhiteSpace(gpus) || gpus == SystemInfo.NA) return Array.Empty<(string, string)>();
        var list = new List<(string, string)>();
        foreach (var raw in gpus.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            int idx = raw.IndexOf("  (driver ", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                string name = raw[..idx].Trim();
                string drv = raw[(idx + 10)..].Trim().TrimEnd(')');
                list.Add((name, $"Versão {drv}"));
            }
            else
            {
                list.Add((raw.Trim(), SystemInfo.NA));
            }
        }
        return list.ToArray();
    }

    void AddSummaryTile(string label, string value, string sub)
    {
        var box = new Border { Style = (Style)FindResource("StaticCard"), Padding = new Thickness(16, 14, 16, 14) };
        var stack = new StackPanel();
        stack.Children.Add(ThemeService.Bind(new TextBlock { Text = label, FontSize = 10, FontWeight = FontWeights.SemiBold },
            TextBlock.ForegroundProperty, "Gold"));
        stack.Children.Add(new TextBlock
        {
            Text = value,
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("Text"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 4, 0, 2),
            ToolTip = value,
        });
        stack.Children.Add(new TextBlock
        {
            Text = sub,
            FontSize = 11.5,
            Foreground = (Brush)FindResource("Muted"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        box.Child = stack;
        SummaryStrip.Children.Add(box);
    }

    void AddDriveRows(StackPanel panel)
    {
        try
        {
            var drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).ToList();
            if (drives.Count == 0)
            {
                AddStaticRow(panel, "Discos", SystemInfo.NA);
                _report.AppendLine($"Discos: {SystemInfo.NA}");
                return;
            }
            foreach (var d in drives)
            {
                double freeGb = d.AvailableFreeSpace / 1073741824.0;
                double totalGb = d.TotalSize / 1073741824.0;
                double usedPct = totalGb > 0 ? 100.0 * (totalGb - freeGb) / totalGb : 0;
                string desc = $"{freeGb:0} GB livres de {totalGb:0} GB ({usedPct:0}% ocupado)";

                var row = new Border { Style = (Style)FindResource("InnerBox"), Margin = new Thickness(0, 0, 0, 8) };
                var stack = new StackPanel();
                var top = new DockPanel();
                top.Children.Add(new TextBlock
                {
                    Text = $"{d.Name.TrimEnd('\\')}  ·  {d.DriveFormat}",
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource("Text"),
                });
                var right = new TextBlock
                {
                    Text = $"{usedPct:0}%",
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource(usedPct >= 90 ? "Orange" : "Gold"),
                    HorizontalAlignment = HorizontalAlignment.Right,
                };
                DockPanel.SetDock(right, Dock.Right);
                top.Children.Insert(0, right);
                stack.Children.Add(top);

                var bar = new AnimatedBar { Height = 6, Margin = new Thickness(0, 7, 0, 6), AutoWarningColors = true };
                bar.Show(usedPct);
                stack.Children.Add(bar);

                stack.Children.Add(new TextBlock { Text = desc, FontSize = 11.5, Foreground = (Brush)FindResource("Muted") });
                row.Child = stack;
                panel.Children.Add(row);

                _report.AppendLine($"{d.Name} {d.DriveFormat}: {freeGb:0} GB livres de {totalGb:0} GB");
            }
        }
        catch
        {
            AddStaticRow(panel, "Discos", SystemInfo.NA);
            _report.AppendLine($"Discos: {SystemInfo.NA}");
        }
    }

    public void Update(Sample s)
    {
        if (_uptime != null)
            _uptime.Text = $"{s.Uptime.Days}d  {s.Uptime.Hours:00}h  {s.Uptime.Minutes:00}m  {s.Uptime.Seconds:00}s";
        if (_ram != null && s.RamTotalGb is double total)
        {
            _ram.Text = $"{total:0.0} GB";
            if (_ramUsage != null && s.RamUsedGb is double used && s.RamPercent is double pct)
                _ramUsage.Text = $"{used:0.0} GB ({pct:0}%)";
        }
    }

    string BuildReport() => _report.ToString() + Environment.NewLine + _batteryReport + Environment.NewLine +
        "== Leituras atuais ==" + Environment.NewLine +
        $"RAM utilizável: {_ram?.Text ?? SystemInfo.NA}" + Environment.NewLine +
        $"Uso de RAM: {_ramUsage?.Text ?? SystemInfo.NA}" + Environment.NewLine +
        $"Tempo desde o boot: {_uptime?.Text ?? SystemInfo.NA}" + Environment.NewLine;

    StackPanel AddCard(string icon, string title, string badgeText, params (string Key, string Value)[] rows)
    {
        var panel = new StackPanel();

        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var tag = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)),
            BorderBrush = (Brush)FindResource("Stroke"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 3, 8, 3),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = badgeText, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Muted") },
        };
        DockPanel.SetDock(tag, Dock.Right);
        head.Children.Add(tag);

        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var iconBox = new Border { Style = (Style)FindResource("IconBadge"), Width = 34, Height = 34 };
        iconBox.Child = ThemeService.Bind(new TextBlock
        {
            Text = icon,
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 15,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        }, TextBlock.ForegroundProperty, "Gold");
        left.Children.Add(iconBox);
        left.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(12, 0, 0, 0),
            Foreground = (Brush)FindResource("Text"),
            VerticalAlignment = VerticalAlignment.Center,
        });
        head.Children.Add(left);
        panel.Children.Add(head);

        _report.AppendLine($"== {title} ==");
        if (rows.Length > 0)
        {
            foreach (var (key, value) in rows)
            {
                AddStaticRow(panel, key, value);
                _report.AppendLine($"{key}: {value}");
            }
        }

        Cards.Children.Add(new Border { Style = (Style)FindResource("CardBox"), Child = panel });
        return panel;
    }

    void AddStaticRow(StackPanel panel, string key, string value)
    {
        panel.Children.Add(MakeRow(key, value, out _));
    }

    TextBlock AddDynamicRow(StackPanel panel, string key, string value)
    {
        panel.Children.Add(MakeRow(key, value, out var valBlock));
        return valBlock;
    }

    Border MakeRow(string key, string value, out TextBlock valueBlock)
    {
        var row = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 8, 0, 9),
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(155) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var k = new TextBlock
        {
            Text = key,
            FontSize = 12.5,
            Foreground = (Brush)FindResource("Muted"),
            VerticalAlignment = VerticalAlignment.Top,
            TextWrapping = TextWrapping.Wrap,
        };
        valueBlock = new TextBlock
        {
            Text = value,
            FontSize = 13.5,
            FontWeight = FontWeights.Medium,
            Foreground = (Brush)FindResource("Text"),
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Right,
            TextAlignment = TextAlignment.Right,
        };
        Grid.SetColumn(valueBlock, 1);
        grid.Children.Add(k);
        grid.Children.Add(valueBlock);
        row.Child = grid;
        return row;
    }

    void OnCopy(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(BuildReport());
            _window.ShowToast("Relatório de hardware copiado para a área de transferência.");
        }
        catch (Exception ex)
        {
            _window.ShowToast("Não foi possível copiar: " + ex.Message, isError: true);
        }
    }

    void OnExport(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = "Texto (*.txt)|*.txt", FileName = "SOLARIS-hardware.txt" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, BuildReport());
            _window.ShowToast("Relatório exportado com sucesso.");
        }
        catch (Exception ex)
        {
            _window.ShowToast("Não foi possível exportar: " + ex.Message, isError: true);
        }
    }
}
