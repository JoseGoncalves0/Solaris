using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Solaris.App.Controls;

namespace Solaris.App.Views;

public partial class ToolsView : UserControl
{
    readonly MainWindow _window;

    public ToolsView(MainWindow window)
    {
        _window = window;
        InitializeComponent();

        bool first = true;
        Loaded += (_, _) =>
        {
            if (!first) return;
            first = false;
            int i = 0;
            foreach (UIElement child in Root.Children) Fx.FadeIn(child, 70 * i++, 300);
        };
    }

    void OnOpen(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string target }) return;
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            _window.ShowToast("Ferramenta aberta.");
        }
        catch (Exception ex)
        {
            _window.ShowToast("Não foi possível abrir: " + ex.Message, isError: true);
        }
    }

    void OnFortnite(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }) return;
        var wanted = tag == "AboveNormal" ? ProcessPriorityClass.AboveNormal : ProcessPriorityClass.Normal;
        var found = Process.GetProcessesByName("FortniteClient-Win64-Shipping");
        if (found.Length == 0)
        {
            _window.ShowToast("O Fortnite não está aberto no momento.", isError: true);
            return;
        }
        int verified = 0;
        string error = "o Windows não manteve a prioridade.";
        foreach (var p in found)
        {
            using (p)
            {
                try
                {
                    p.PriorityClass = wanted;
                    p.Refresh();
                    if (p.PriorityClass == wanted) verified++;
                }
                catch (Exception ex) { error = ex.Message; }
            }
        }
        if (verified == found.Length)
            _window.ShowToast("Prioridade alterada e confirmada.");
        else
            _window.ShowToast($"Prioridade confirmada em {verified} de {found.Length} processo(s): {error}", isError: true);
    }
}
