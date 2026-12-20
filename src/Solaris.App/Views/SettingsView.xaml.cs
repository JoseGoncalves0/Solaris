using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Solaris.App.Controls;
using Solaris.App.Services;

namespace Solaris.App.Views;

public partial class SettingsView : UserControl
{
    readonly MainWindow _window;
    bool _syncColor;
    int _copySequence;

    public SettingsView(MainWindow window)
    {
        _window = window;
        InitializeComponent();
        DarkMode.IsChecked = !ThemeService.IsLight;
        LightMode.IsChecked = ThemeService.IsLight;
        SetDraft(ThemeService.CurrentHex);
        InstalledRelease.Text = "Versão instalada · " + ReleaseCatalog.InstalledVersion;
        DataPath.Text = AppPaths.Data;
        Animations.IsChecked = Fx.Enabled;
        try { Startup.IsChecked = AppSettings.StartsWithWindows; }
        catch (Exception ex) { _window.ShowToast("Não foi possível ler a inicialização: " + ex.Message, isError: true); }

        bool first = true;
        Loaded += (_, _) =>
        {
            if (!first) return;
            first = false;
            int i = 0;
            foreach (UIElement child in Root.Children) Fx.FadeIn(child, 70 * i++, 300);
        };
    }

    void OnMode(object sender, RoutedEventArgs e)
    {
        bool light = sender == LightMode;
        try
        {
            AppSettings.SaveLightMode(light);
            ThemeService.ApplyMode(light);
            _window.PlayThemeTransition();
            _window.ShowToast(light ? "Tema claro aplicado." : "Tema escuro aplicado.");
        }
        catch (Exception ex)
        {
            DarkMode.IsChecked = !ThemeService.IsLight;
            LightMode.IsChecked = ThemeService.IsLight;
            _window.ShowToast("Não foi possível salvar o tema: " + ex.Message, true);
        }
    }

    void OnAnimations(object sender, RoutedEventArgs e)
    {
        try
        {
            bool on = Animations.IsChecked == true;
            AppSettings.SetAnimations(on);
            _window.ShowToast(on ? "Animações ativadas." : "Animações desativadas.");
        }
        catch (Exception ex)
        {
            Animations.IsChecked = Fx.Enabled;
            _window.ShowToast("Não foi possível salvar: " + ex.Message, isError: true);
        }
    }

    void OnStartup(object sender, RoutedEventArgs e)
    {
        bool wanted = Startup.IsChecked == true;
        try
        {
            AppSettings.StartsWithWindows = wanted;
            bool now = AppSettings.StartsWithWindows;
            Startup.IsChecked = now;
            if (now && AppSettings.DisabledByWindows)
                _window.ShowToast("Entrada criada, mas o Windows manteve o SOLARIS desativado nos Aplicativos de inicialização.", isError: true);
            else if (now == wanted)
                _window.ShowToast(now ? "O SOLARIS vai iniciar junto com o Windows." : "Inicialização com o Windows desativada.");
            else
                _window.ShowToast("O Windows não manteve a alteração.", isError: true);
        }
        catch (Exception ex)
        {
            Startup.IsChecked = !wanted;
            _window.ShowToast("Não foi possível alterar: " + ex.Message, isError: true);
        }
    }

    void OnOpenData(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Data);
            Process.Start(new ProcessStartInfo(AppPaths.Data) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _window.ShowToast("Não foi possível abrir a pasta: " + ex.Message, isError: true);
        }
    }

    void OnCopyPath(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(AppPaths.Data);
            _window.ShowToast("Caminho copiado para a área de transferência.");
        }
        catch (Exception ex)
        {
            _window.ShowToast("Não foi possível copiar: " + ex.Message, isError: true);
        }
    }

    void SetDraft(string hex)
    {
        if (!AccentPreferences.TryNormalize(hex, out string normalized)) return;
        _syncColor = true;
        try
        {
            ColorHex.Text = normalized;
            var color = (Color)ColorConverter.ConvertFromString(normalized)!;
            RedSlider.Value = color.R;
            GreenSlider.Value = color.G;
            BlueSlider.Value = color.B;
            ColorPreview.Background = new SolidColorBrush(color);
            ColorStatus.Text = $"Prévia · {normalized}";
            ApplyColor.IsEnabled = true;
        }
        finally { _syncColor = false; }
    }

    void OnPreset(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string hex }) SetDraft(hex);
    }

    void OnHexChanged(object sender, TextChangedEventArgs e)
    {
        if (_syncColor || RedSlider == null || GreenSlider == null || BlueSlider == null ||
            ColorPreview == null || ColorStatus == null || ApplyColor == null) return;
        if (AccentPreferences.TryNormalize(ColorHex.Text, out string hex))
        {
            string typed = ColorHex.Text;
            SetDraft(hex);
            _syncColor = true;
            ColorHex.Text = typed;
            ColorHex.CaretIndex = typed.Length;
            _syncColor = false;
        }
        else
        {
            ApplyColor.IsEnabled = false;
            ColorStatus.Text = "Informe uma cor HEX com seis dígitos.";
        }
    }

    void OnRgbChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncColor || ColorHex == null || RedSlider == null || GreenSlider == null ||
            BlueSlider == null || ColorPreview == null || ColorStatus == null || ApplyColor == null) return;
        SetDraft($"#{(int)RedSlider.Value:X2}{(int)GreenSlider.Value:X2}{(int)BlueSlider.Value:X2}");
    }

    void SaveColor(string hex)
    {
        try
        {
            AppSettings.SaveAccent(hex);
            ThemeService.Apply(hex);
            SetDraft(ThemeService.CurrentHex);
            _window.ShowToast("Cor do tema salva.");
        }
        catch (Exception ex) { _window.ShowToast("Não foi possível salvar a cor: " + ex.Message, true); }
    }

    void OnApplyColor(object sender, RoutedEventArgs e)
    {
        if (AccentPreferences.TryNormalize(ColorHex.Text, out string hex)) SaveColor(hex);
    }

    void OnResetColor(object sender, RoutedEventArgs e) => SaveColor(AccentPreferences.DefaultHex);

    async void OnCheckRelease(object sender, RoutedEventArgs e)
    {
        CheckRelease.IsEnabled = false;
        ReleaseNotesBox.Visibility = Visibility.Collapsed;
        LaterRelease.Visibility = Visibility.Collapsed;
        ReleaseStatus.Text = "Consultando releases no GitHub…";
        try
        {
            var release = await ReleaseCatalog.GetLatestAsync();
            if (release == null)
            {
                ReleaseStatus.Text = "Nenhuma release publicada foi encontrada.";
                await ReleaseCatalog.RecordCheckAsync("no-release");
                return;
            }
            bool newer = ReleaseCatalog.IsNewer(release.Tag, ReleaseCatalog.InstalledVersion);
            ReleaseStatus.Text = newer
                ? $"Nova versão disponível · {release.Tag}"
                : $"Versão publicada · {release.Tag}. Nenhuma versão mais recente foi identificada.";
            if (newer)
            {
                ReleaseNotes.Text = string.IsNullOrWhiteSpace(release.Notes) ? "Sem notas de versão." : release.Notes;
                ReleaseNotesBox.Visibility = Visibility.Visible;
                LaterRelease.Visibility = Visibility.Visible;
                _window.ShowToast("Uma nova versão do SOLARIS está disponível.");
            }
            await ReleaseCatalog.RecordCheckAsync(newer ? "newer" : "current");
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or FormatException or InvalidDataException)
        {
            ReleaseStatus.Text = "Os metadados da release são inválidos. Nenhuma atualização foi iniciada.";
            await ReleaseCatalog.RecordCheckAsync("invalid-metadata");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or InvalidOperationException)
        {
            ReleaseStatus.Text = "Não foi possível consultar a versão. Verifique a conexão e tente novamente.";
            await ReleaseCatalog.RecordCheckAsync("check-failed");
        }
        finally { CheckRelease.IsEnabled = true; }
    }

    void OnLaterRelease(object sender, RoutedEventArgs e)
    {
        ReleaseNotesBox.Visibility = Visibility.Collapsed;
        LaterRelease.Visibility = Visibility.Collapsed;
        ReleaseStatus.Text = "Consulta adiada. Verifique novamente quando desejar.";
    }

    async void OnCopyDiscord(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText("solpqp");
            int sequence = ++_copySequence;
            CopyStatus.Text = "Copiado";
            await Task.Delay(2200);
            if (sequence == _copySequence) CopyStatus.Text = "";
        }
        catch (Exception ex) { _window.ShowToast("Não foi possível copiar: " + ex.Message, true); }
    }
}
