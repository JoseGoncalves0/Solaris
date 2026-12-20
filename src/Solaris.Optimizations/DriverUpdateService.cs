using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Solaris.Hardware;

namespace Solaris.Optimizations;

/// Seção 2, 3 e 6: Pesquisa real de atualizações (Windows Update Agent) + proteção + instalação segura.
public static class DriverUpdateService
{
    public static async Task<DriverScanSummary> ScanAndCheckUpdatesAsync(SystemInfo? sysInfo, bool queryWindowsUpdate = true)
    {
        var devices = await Task.Run(() => DriverScanService.ScanDevices(sysInfo));
        var updates = new List<DriverUpdateCandidate>();
        bool wuaQueried = false;
        string wuaNote = "Consulta ao Windows Update não executada.";

        if (queryWindowsUpdate)
        {
            var (queried, note, wuaUpdates) = await Task.Run(() => QueryWindowsUpdateDrivers(devices));
            wuaQueried = queried;
            wuaNote = note;
            updates.AddRange(wuaUpdates);
        }

        // Atualiza o status dos dispositivos que possuem atualização real encontrada no WUA
        var updatedDevices = new List<DriverDeviceInfo>(devices.Count);
        foreach (var d in devices)
        {
            var match = updates.FirstOrDefault(u => u.Device?.InstanceId == d.InstanceId);
            if (match != null)
            {
                bool isOptional = match.Source.Contains("Opcional", StringComparison.OrdinalIgnoreCase);
                updatedDevices.Add(d with
                {
                    Status = isOptional ? DriverStatus.OptionalDriver : DriverStatus.UpdateAvailable,
                    StatusDetail = $"Atualização disponível via {match.Source}: {match.AvailableVersion}",
                });
            }
            else
            {
                updatedDevices.Add(d);
            }
        }

        return new DriverScanSummary(
            ScannedAt: DateTime.Now,
            Devices: updatedDevices,
            Updates: updates,
            WindowsUpdateQueried: wuaQueried,
            WindowsUpdateNote: wuaNote,
            UpdatedCount: updatedDevices.Count(d => d.Status == DriverStatus.Updated),
            UpdateAvailableCount: updatedDevices.Count(d => d.Status == DriverStatus.UpdateAvailable),
            MissingCount: updatedDevices.Count(d => d.Status == DriverStatus.MissingDriver),
            ProblemCount: updatedDevices.Count(d => d.Status == DriverStatus.Problem),
            UnknownCount: updatedDevices.Count(d => d.Status == DriverStatus.UnknownDevice),
            CannotVerifyCount: updatedDevices.Count(d => d.Status == DriverStatus.CannotVerify),
            OptionalCount: updatedDevices.Count(d => d.Status == DriverStatus.OptionalDriver));
    }

    static (bool Queried, string Note, List<DriverUpdateCandidate> Updates) QueryWindowsUpdateDrivers(List<DriverDeviceInfo> devices)
    {
        var list = new List<DriverUpdateCandidate>();
        try
        {
            var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
            if (sessionType == null)
                return (false, "Agente do Windows Update (WUA) não está registrado neste sistema.", list);

            dynamic session = Activator.CreateInstance(sessionType)!;
            dynamic searcher = session.CreateUpdateSearcher();
            dynamic result = searcher.Search("IsInstalled=0 and Type='Driver'");

            int count = (int)result.Updates.Count;
            for (int i = 0; i < count; i++)
            {
                dynamic u = result.Updates.Item(i);
                string title = u.Title?.ToString() ?? "Driver do Windows Update";
                string model = u.DriverModel?.ToString() ?? title;
                string mfg = u.DriverManufacturer?.ToString() ?? "Fabricante";
                string ver = u.DriverVerDate?.ToString() ?? "Atualização assinada";
                string pubDate = "";
                try { pubDate = ((DateTime)u.LastDeploymentChangeTime).ToString("dd/MM/yyyy"); } catch { }
                long sizeBytes = 0;
                try { sizeBytes = (long)u.MaxDownloadSize; } catch { }
                string sizeText = sizeBytes > 0 ? $"{sizeBytes / 1048576.0:0.#} MB" : "Tamanho variável";
                string updateId = u.Identity?.UpdateID?.ToString() ?? Guid.NewGuid().ToString("N");
                bool reboot = false;
                try { reboot = (bool)u.RebootRequired; } catch { }
                bool isBeta = title.Contains("Beta", StringComparison.OrdinalIgnoreCase)
                           || title.Contains("Preview", StringComparison.OrdinalIgnoreCase);

                var matchedDevice = devices.FirstOrDefault(d =>
                    d.Name.Contains(model, StringComparison.OrdinalIgnoreCase) ||
                    model.Contains(d.Name, StringComparison.OrdinalIgnoreCase));

                string source = isBeta ? "Windows Update (Opcional / Preview)" : "Windows Update (Assinado Microsoft)";
                list.Add(new DriverUpdateCandidate(
                    Id: updateId,
                    DeviceName: matchedDevice?.Name ?? model,
                    Manufacturer: mfg,
                    InstalledVersion: matchedDevice?.DriverVersion ?? "Verificar no dispositivo",
                    AvailableVersion: ver,
                    PublishedDate: pubDate == "" ? "Não informada" : pubDate,
                    DownloadSizeText: sizeText,
                    Source: source,
                    Compatibility: "Compatível com o hardware e Windows atual (validado pelo Windows Update)",
                    StatusText: reboot ? "Disponível (requer reiniciar)" : "Disponível",
                    IsCompatible: true,
                    IsSigned: true,
                    RequiresReboot: reboot,
                    IsCriticalCategory: matchedDevice?.IsCriticalCategory ?? false,
                    OfficialUrl: matchedDevice?.OfficialSupportUrl,
                    UpdateId: updateId,
                    Device: matchedDevice));
            }

            string note = count == 0
                ? "Windows Update consultado com sucesso: nenhuma atualização de driver pendente no catálogo da Microsoft."
                : $"Windows Update consultado com sucesso: {count} atualização(ões) oficial(is) de driver encontrada(s).";
            return (true, note, list);
        }
        catch (UnauthorizedAccessException)
        {
            return (false, "Sem permissão para consultar o Windows Update neste ambiente (E_ACCESSDENIED).", list);
        }
        catch (Exception ex)
        {
            return (false, "Não foi possível consultar o Windows Update agora (offline ou serviço indisponível): " + ex.Message, list);
        }
    }

    /// Instala um pacote .inf local após validar assinatura digital e existência, usando Solaris.Elevated.
    public static async Task<(bool Success, bool RebootRequired, string Message)> InstallLocalInfAsync(
        string infPath,
        string deviceName,
        string previousVersion,
        Engine engine)
    {
        if (string.IsNullOrWhiteSpace(infPath) || !File.Exists(infPath) || !infPath.EndsWith(".inf", StringComparison.OrdinalIgnoreCase))
            return (false, false, "Arquivo INF inválido ou não encontrado.");

        try
        {
            int code = await AdminHelper.RunAsync("driver-install", infPath);
            if (code == 9)
            {
                var blocked = new OpResult(false, $"Instalação bloqueada: '{Path.GetFileName(infPath)}' não possui catálogo (.cat) com assinatura digital válida.");
                engine.Log($"Instalar driver: {deviceName}", blocked, "Driver Center");
                return (false, false, blocked.Message);
            }
            if (code == 10)
            {
                var rebootRes = new OpResult(true, $"Driver '{Path.GetFileName(infPath)}' instalado. Reinicialização necessária para concluir.");
                engine.Log($"Instalar driver: {deviceName}", rebootRes, "Driver Center", $"Versão anterior: {previousVersion} · INF: {infPath}");
                return (true, true, rebootRes.Message);
            }
            if (code == 0)
            {
                var okRes = new OpResult(true, $"Driver '{Path.GetFileName(infPath)}' instalado e validado pelo PnPUtil.");
                engine.Log($"Instalar driver: {deviceName}", okRes, "Driver Center", $"Versão anterior: {previousVersion} · INF: {infPath}");
                return (true, false, okRes.Message);
            }

            var fail = new OpResult(false, $"PnPUtil retornou falha ao instalar '{Path.GetFileName(infPath)}' (código {code}).");
            engine.Log($"Instalar driver: {deviceName}", fail, "Driver Center");
            return (false, false, fail.Message);
        }
        catch (OperationCanceledException ex)
        {
            engine.Log($"Instalar driver: {deviceName}", new OpResult(false, ex.Message), "Driver Center");
            return (false, false, ex.Message);
        }
        catch (Exception ex)
        {
            var err = new OpResult(false, "Erro ao instalar driver: " + ex.Message);
            engine.Log($"Instalar driver: {deviceName}", err, "Driver Center");
            return (false, false, err.Message);
        }
    }

    public static HashSet<string> LoadIgnoredIds(string dataDir)
    {
        try
        {
            string path = Path.Combine(dataDir, "ignored-drivers.json");
            if (!File.Exists(path)) return new(StringComparer.OrdinalIgnoreCase);
            var arr = JsonSerializer.Deserialize<string[]>(File.ReadAllText(path));
            return arr != null ? new(arr, StringComparer.OrdinalIgnoreCase) : new(StringComparer.OrdinalIgnoreCase);
        }
        catch { return new(StringComparer.OrdinalIgnoreCase); }
    }

    public static void SaveIgnoredId(string dataDir, string id)
    {
        Directory.CreateDirectory(dataDir);
        var set = LoadIgnoredIds(dataDir);
        set.Add(id);
        string path = Path.Combine(dataDir, "ignored-drivers.json");
        File.WriteAllText(path, JsonSerializer.Serialize(set.ToArray(), new JsonSerializerOptions { WriteIndented = true }));
    }
}
