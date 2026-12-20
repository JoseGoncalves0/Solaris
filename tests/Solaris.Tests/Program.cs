// Autoteste do motor de otimização. Só toca em HKCU\Software\SolarisAutoteste e numa pasta de teste.
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;
using Solaris.Elevated;
using Solaris.Optimizations;

const string KeyPath = @"Software\SolarisAutoteste";
bool readOnlyMode = args.Contains("--readonly", StringComparer.OrdinalIgnoreCase);
var work = Path.Combine(AppContext.BaseDirectory, "autoteste-" + Guid.NewGuid().ToString("N"));
int failures = 0;
void Check(bool ok, string name) { Console.WriteLine((ok ? "  PASSOU  " : "  FALHOU  ") + name); if (!ok) failures++; }
if (BenchmarkProcessTests.TryRunChild(args, out int childExit)) return childExit;
if (args.Length == 2 && args[0] == "--capture-visuals")
{
    VisualCapture.Run(Path.GetFullPath(args[1]));
    return 0;
}
if (args.Contains("--visual-resources-only", StringComparer.OrdinalIgnoreCase))
{
    VisualResourceTests.Run(Check);
    return failures == 0 ? 0 : 1;
}
if (args.Contains("--memory-disk-only", StringComparer.OrdinalIgnoreCase))
{
    await MemoryDiskBenchmarkTests.RunAsync(Check);
    return failures == 0 ? 0 : 1;
}
if (args.Contains("--battery-only", StringComparer.OrdinalIgnoreCase))
{
    BatteryTests.Run(Check);
    return failures == 0 ? 0 : 1;
}
if (args.Contains("--battery-live", StringComparer.OrdinalIgnoreCase))
{
    var result = Solaris.Hardware.BatteryReader.Read();
    Console.WriteLine($"Consulta WMI disponível: {result.Available}; baterias informadas: {result.Batteries.Count}");
    return result.Available ? 0 : 1;
}
if (args.Contains("--benchmark-process-only", StringComparer.OrdinalIgnoreCase))
{
    BenchmarkProcessTests.Run(Check);
    return failures == 0 ? 0 : 1;
}
if (args.Contains("--release-catalog-only", StringComparer.OrdinalIgnoreCase))
{
    ReleaseCatalogTests.Run(Check);
    return failures == 0 ? 0 : 1;
}
if (args.Contains("--release-catalog-live", StringComparer.OrdinalIgnoreCase))
{
    try
    {
        var release = await Solaris.App.Services.ReleaseCatalog.GetLatestAsync();
        Console.WriteLine(release == null ? "Nenhuma release publicada." : $"Release encontrada: {release.Tag}");
        return 0;
    }
    catch (Exception ex)
    {
        Console.WriteLine("Consulta indisponível: " + ex.Message);
        return 1;
    }
}
if (args.Contains("--portable-data-only", StringComparer.OrdinalIgnoreCase))
{
    PortableDataTests.Run(Check);
    return failures == 0 ? 0 : 1;
}
if (args.Contains("--release-version-only", StringComparer.OrdinalIgnoreCase))
{
    ReleaseVersionTests.Run(Check);
    return failures == 0 ? 0 : 1;
}
if (args.Contains("--theme-only", StringComparer.OrdinalIgnoreCase))
{
    ThemeTests.Run(Check);
    return failures == 0 ? 0 : 1;
}
if (args.Contains("--profile-only", StringComparer.OrdinalIgnoreCase))
{
    SmartProfileTests.Run(Check);
    return failures == 0 ? 0 : 1;
}
if (args.Contains("--profile-live", StringComparer.OrdinalIgnoreCase))
{
    var profile = Solaris.Hardware.HardwareProfileReader.Read(Solaris.Hardware.SystemInfo.Read());
    Check(profile.Cpus.Length > 0, "WMI retornou processador");
    Console.WriteLine($"CPU: {profile.Cpus.Length}, GPU: {profile.Gpus.Length}, módulos RAM: {profile.Memory.Length}, build: {profile.WindowsBuild}");
    foreach (var cpu in profile.Cpus)
        Console.WriteLine($"  CPU: {cpu.Name} · {cpu.Vendor} · {cpu.Generation ?? "geração desconhecida"}");
    foreach (var gpu in profile.Gpus)
        Console.WriteLine($"  GPU: {gpu.Name} · {gpu.Vendor} · {gpu.Series ?? "série desconhecida"}");
    return failures == 0 ? 0 : 1;
}
if (args.Contains("--telemetry-only", StringComparer.OrdinalIgnoreCase))
{
    TelemetryTests.Run(Check);
    return failures == 0 ? 0 : 1;
}
if (args.Contains("--telemetry-live", StringComparer.OrdinalIgnoreCase))
{
    var sample = await TelemetryTests.ReadLiveAsync();
    Check(sample != null, "coleta em segundo plano retornou uma amostra");
    if (sample != null)
    {
        Console.WriteLine($"Sensores disponíveis: {sample.Sensors.Count}. {sample.Note}");
        foreach (var group in sample.Sensors.GroupBy(s => s.Group))
            Console.WriteLine($"  {group.Key}: {string.Join(", ", group.GroupBy(s => s.Kind).Select(g => $"{g.Key}={g.Count()}"))}");
    }
    return failures == 0 ? 0 : 1;
}
object? Get(string name) { using var k = Registry.CurrentUser.OpenSubKey(KeyPath); return k?.GetValue(name); }
void Set(string name, object value, RegistryValueKind kind) { using var k = Registry.CurrentUser.CreateSubKey(KeyPath); k.SetValue(name, value, kind); }

var tweak = new RegistryTweak { Id = "teste", Name = "Teste", Category = "Teste", Description = "", Benefit = "", Changes = "",
    Values = new[] { (KeyPath, "Existente", 0), (KeyPath, "Ausente", 1) } };
try
{
    var engine = new Engine(Path.Combine(work, "historico"));

    if (!readOnlyMode)
    {
        Registry.CurrentUser.DeleteSubKeyTree(KeyPath, false);
        Set("Existente", 7, RegistryValueKind.DWord);

        Console.WriteLine("Verificar");
        Check(engine.Check(tweak).Status == Status.Available, "detecta que ainda não foi aplicado");
        Check(engine.History().Count == 0, "verificar não cria registro");

        Console.WriteLine("Aplicar + backup + validar");
        var r = await engine.ApplyAsync(tweak);
        Check(r.Success, "aplicação concluída");
        Check(Equals(Get("Existente"), 0) && Equals(Get("Ausente"), 1), "valores realmente gravados no registro");
        var rec = engine.Active("teste");
        Check(rec != null && rec.Before.Values.Contains("7") && rec.Before.Values.Contains(null), "backup guarda o 7 e o valor ausente");
        Check(engine.Check(tweak).Status == Status.RevertAvailable, "status: reversão disponível");
        Check((await engine.ApplyAsync(tweak)).Success && engine.History().Count == 1, "aplicar de novo não sobrescreve o backup");

        Console.WriteLine("Alteração externa");
        Set("Existente", 3, RegistryValueKind.DWord);
        Check(engine.Check(tweak).Status == Status.Attention, "detecta mudança feita por fora");
        Check(engine.RevertWarning(tweak) != null, "pede confirmação antes de reverter por cima");
        Check(!(await engine.ApplyAsync(tweak)).Success, "recusa aplicar por cima de backup ativo");

        Console.WriteLine("Reverter");
        r = await new Engine(Path.Combine(work, "historico")).RevertAsync(tweak);
        Check(r.Success, "reverte mesmo depois de reabrir o programa");
        Check(Equals(Get("Existente"), 7), "valor original voltou");
        Check(Get("Ausente") == null, "valor que não existia foi removido");
        Check(engine.Active("teste") == null, "backup marcado como usado");

        Console.WriteLine("Erros");
        Set("Existente", "texto", RegistryValueKind.String);
        Check(!(await engine.ApplyAsync(tweak)).Success, "tipo inesperado: recusa aplicar");
        Check(Equals(Get("Existente"), "texto") && Get("Ausente") == null, "tipo inesperado: nada foi alterado");
        Check(engine.Check(tweak).Status == Status.Error, "tipo inesperado: status de erro");
    }
    else
    {
        Console.WriteLine("Modo --readonly: testes de escrita em HKCU pulados.");
    }

    Console.WriteLine("Lista fechada do processo administrativo");
    string[][] ok =
    {
        new[] { "service:SysMain", "disabled" },
        new[] { "service:WSearch", "delayed-auto" },
        new[] { "hags", "absent" },
        new[] { "appraiser", "enabled" },
        new[] { "sfc" },
        new[] { "restore-point" },
        new[] { "ssd-trim", "enable" },
        new[] { "optimize-drive", "C:" },
        new[] { "defender", "disable" },
        new[] { "wupause", "7" },
        new[] { "wupause", "clear" },
        new[] { "hvci", "enable" },
    };
    string[][] bad =
    {
        new[] { "service:WinDefend", "disabled" },
        new[] { "service:wuauserv", "disabled" },
        new[] { "service:SysMain", "disabled & calc" },
        new[] { "hags", "999" },
        new[] { "cmd", "/c calc" },
        new[] { "sfc", "extra" },
        new[] { "optimize-drive", "C:\\Windows" },
        new[] { "optimize-drive", "1:" },
        new[] { "wupause", "365" },
        new[] { "defender", "bypass" },
        new[] { "hvci", "2" },
        Array.Empty<string>()
    };
    foreach (var a in ok) Check(Policy.Classify(a) != Kind.Invalid, "aceita: " + string.Join(" ", a));
    foreach (var a in bad) Check(Policy.Classify(a) == Kind.Invalid, "recusa: " + string.Join(" ", a));

    Console.WriteLine("Isolamento das opções de segurança do Windows");
    Check(Catalog.All.Count(t => t.IsSecurityOption) == 3, "existem exatamente 3 opções isoladas de segurança");
    Check(Catalog.All.Where(t => t.IsSecurityOption).All(t => !t.Safe && t.Category == Catalog.Advanced), "opções de segurança ficam só em Avançado e fora de Safe");
    foreach (var gp in new[] { GamingProfile.Balanced, GamingProfile.Gaming, GamingProfile.MaxPerformance })
        Check(GamingModeService.GetPlan(gp).Tweaks.All(t => !t.IsSecurityOption), $"GamingMode {gp} não inclui opções de segurança");

    Console.WriteLine("Limpeza (em pasta de teste)");
    var dir = Path.Combine(work, "limpeza");
    Directory.CreateDirectory(dir);
    var old = Path.Combine(dir, "velho.tmp"); var fresh = Path.Combine(dir, "novo.tmp");
    File.WriteAllText(old, "x"); File.WriteAllText(fresh, "x");
    File.SetCreationTimeUtc(old, DateTime.UtcNow.AddDays(-3)); File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-3));
    var plan = Cleanup.Scan(dir, TimeSpan.FromHours(24));
    Check(File.Exists(old), "analisar não apaga nada");
    Check(plan.Files.Count == 1, "só lista o arquivo antigo");
    var keep = Path.Combine(dir, "dados"); Directory.CreateDirectory(keep);
    var backup = Path.Combine(keep, "backup.json"); File.WriteAllText(backup, "x");
    Check(Cleanup.Scan(dir, TimeSpan.FromSeconds(-60), keep).Files.All(f => f != backup), "nunca lista a pasta de backups do SOLARIS");
    var outside = Path.Combine(work, "fora.txt"); File.WriteAllText(outside, "x");
    plan.Files.Add(outside);
    Cleanup.Run(plan);
    Check(!File.Exists(old), "apaga o arquivo antigo");
    Check(File.Exists(fresh), "mantém o arquivo recente");
    Check(File.Exists(outside), "recusa apagar fora da pasta analisada");

    Console.WriteLine("Leituras reais do sistema (somente leitura)");
    var scan = SmartScanService.Run(engine, work);
    Check(scan.Findings.Count > 0 && scan.Findings.All(f => f.Tweak == null || !f.Tweak.IsSecurityOption), "SmartScan executa e exclui opções de segurança");
    var procs = ProcessManagerService.GetTopConsumers(10);
    Check(procs.Count > 0, $"ProcessManagerService listou {procs.Count} processo(s)");
    var nv = GpuAndNvidiaService.InspectNvidia();
    Check(!string.IsNullOrWhiteSpace(nv.Model), $"GpuAndNvidiaService executou ({nv.Model})");
    var adapters = NetworkDiagnosticsService.GetActiveAdapters();
    Check(adapters != null, $"NetworkDiagnosticsService listou {adapters!.Count} adaptador(es)");
    var startup = WindowsServicesHelper.ListStartupApps();
    Check(startup != null, $"WindowsServicesHelper listou {startup!.Count} item(ns) de inicialização");
}
catch (Exception ex) { Console.WriteLine("  FALHOU  exceção inesperada: " + ex); failures++; }
finally
{
    try { Registry.CurrentUser.DeleteSubKeyTree(KeyPath, false); } catch { }
    try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch { }
}
Console.WriteLine();
Console.WriteLine(failures == 0 ? "TODOS OS TESTES PASSARAM" : $"{failures} TESTE(S) FALHARAM");
return failures == 0 ? 0 : 1;




