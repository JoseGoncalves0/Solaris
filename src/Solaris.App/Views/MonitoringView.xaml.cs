using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Solaris.App.Controls;
using Solaris.Hardware;

namespace Solaris.App.Views;

public partial class MonitoringView : UserControl
{
    public MonitoringView()
    {
        InitializeComponent();
        OneMinute.Style = FiveMinutes.Style = (Style)FindResource("Chip");
        OneMinute.GroupName = FiveMinutes.GroupName = "Range";
        RamChart.SetResourceReference(LineChart.StrokeProperty, "GoldColor");
        SensorsView.SetRange(60);

        bool first = true;
        Loaded += (_, _) =>
        {
            if (!first) return;
            first = false;
            int i = 0;
            foreach (UIElement child in Root.Children) Fx.FadeIn(child, 70 * i++, 320);
        };
    }

    void OnRange(object sender, RoutedEventArgs e)
    {
        if (CpuChart == null || RamChart == null) return;
        int seconds = sender == FiveMinutes ? 300 : 60;
        CpuChart.SetSeconds(seconds);
        RamChart.SetSeconds(seconds);
        SensorsView?.SetRange(seconds);
        var cStats = CpuChart.Stats();
        var rStats = RamChart.Stats();
        if (cStats != "") CpuStats.Text = CpuMiniStats.Text = cStats;
        if (rStats != "") RamStats.Text = rStats;
    }

    public void UpdateTelemetry(HardwareSnapshot snapshot) => SensorsView.Update(snapshot);

    public void Update(Sample s)
    {
        if (s.CpuPercent is double c)
        {
            Cpu.Text = $"{c:0}%";
            CpuRing.Show(c);
            CpuBar.Show(c);
            CpuChart.Push(c);
            var stats = CpuChart.Stats();
            if (stats != "") CpuStats.Text = CpuMiniStats.Text = stats;
        }
        else
        {
            Cpu.Text = SystemInfo.NA;
            CpuRing.Show(null);
            CpuBar.Show(null);
        }

        if (s.RamPercent is double r)
        {
            Ram.Text = $"{r:0}%";
            RamDetail.Text = $"{s.RamUsedGb:0.0} / {s.RamTotalGb:0.0} GB";
            RamRing.Show(r);
            RamBar.Show(r);
            RamChart.Push(r);
            var stats = RamChart.Stats();
            if (stats != "") RamStats.Text = stats;
        }
        else
        {
            Ram.Text = SystemInfo.NA;
            RamDetail.Text = SystemInfo.NA;
            RamRing.Show(null);
            RamBar.Show(null);
        }

        DiskTitle.Text = $"DISCO ({s.DiskName.TrimEnd('\\')})";
        if (s.DiskFreeGb is double f && s.DiskTotalGb is double total && total > 0)
        {
            double usedPct = 100.0 * (total - f) / total;
            DiskPct.Text = $"{usedPct:0}%";
            DiskDetail.Text = $"{f:0} GB livres de {total:0} GB";
            DiskRing.Show(usedPct);
            DiskBar.Show(usedPct);
        }
        else
        {
            DiskPct.Text = SystemInfo.NA;
            DiskDetail.Text = SystemInfo.NA;
            DiskRing.Show(null);
            DiskBar.Show(null);
        }
    }
}
