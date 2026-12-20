using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Solaris.Optimizations;

public sealed record RestorePointResult(
    bool Success,
    bool ProtectionDisabled,
    bool CooldownLimited,
    bool Cancelled,
    string Message);

/// Seção 7: Verificação de Proteção do Sistema e criação de Ponto de Restauração via Solaris.Elevated.
public static class RestorePointService
{
    public static bool? IsSystemProtectionLikelyEnabled()
    {
        try
        {
            using var sr = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore");
            if (sr?.GetValue("DisableSR") is int d && d == 1) return false;

            using var clients = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SPP\Clients");
            if (clients?.GetValue("{09F7EDC5-294E-4180-AFEF-FBBD997373A8}") is string[] arr)
            {
                string sysDrive = (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").TrimEnd('\\');
                foreach (var entry in arr)
                {
                    if (entry.Contains(sysDrive, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                return false;
            }
            return null; // indeterminado sem elevação
        }
        catch { return null; }
    }

    public static async Task<RestorePointResult> CreateAsync(Engine engine)
    {
        if (IsSystemProtectionLikelyEnabled() == false)
        {
            var res = new RestorePointResult(
                false, true, false, false,
                "A Proteção do Sistema está desabilitada na unidade do Windows. Abra 'Criar ponto de restauração' (sysdm.cpl) → aba Proteção do Sistema → Configurar → Ativar a proteção do sistema.");
            engine.Log("Ponto de restauração do Windows", new OpResult(false, res.Message), "Ponto de Restauração");
            return res;
        }

        try
        {
            int code = await AdminHelper.RunAsync("restore-point");
            RestorePointResult res = code switch
            {
                0 => new(true, false, false, false,
                    $"Ponto de restauração 'SOLARIS - Antes das otimizações - {DateTime.Now:dd/MM/yyyy HH:mm}' criado e validado no Windows."),
                7 => new(false, true, false, false,
                    "A Proteção do Sistema está desabilitada para a unidade do Windows. Ative-a manualmente em Propriedades do Sistema → Proteção do Sistema."),
                8 => new(false, false, true, false,
                    "O Windows limitou a criação porque já existe um ponto de restauração criado nas últimas 24 horas."),
                _ => new(false, false, false, false,
                    $"Não foi possível confirmar a criação do ponto de restauração (código {code})."),
            };
            engine.Log("Ponto de restauração do Windows", new OpResult(res.Success, res.Message), "Ponto de Restauração");
            return res;
        }
        catch (OperationCanceledException ex)
        {
            var res = new RestorePointResult(false, false, false, true, ex.Message);
            engine.Log("Ponto de restauração do Windows", new OpResult(false, res.Message), "Ponto de Restauração");
            return res;
        }
        catch (Exception ex)
        {
            var res = new RestorePointResult(false, false, false, false, "Falha ao criar ponto de restauração: " + ex.Message);
            engine.Log("Ponto de restauração do Windows", new OpResult(false, res.Message), "Ponto de Restauração");
            return res;
        }
    }
}
