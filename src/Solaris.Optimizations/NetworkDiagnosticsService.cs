using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Solaris.Optimizations;

public sealed record NetworkAdapterInfo(
    string Name,
    string Type,
    string SpeedMbps,
    string IPv4,
    string Gateway,
    string DnsServers);

public sealed record PingReport(
    string Target,
    int Sent,
    int Received,
    double PacketLossPct,
    double? MinMs,
    double? AvgMs,
    double? MaxMs,
    double? JitterMs,
    double? DnsLookupMs,
    List<string> Recommendations);

/// Seção 3E: Diagnóstico real de latência, jitter, perda de pacotes, DNS e renovação de rede.
public static class NetworkDiagnosticsService
{
    public static List<NetworkAdapterInfo> GetActiveAdapters()
    {
        var list = new List<NetworkAdapterInfo>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                var props = ni.GetIPProperties();
                var ipv4 = string.Join(", ", props.UnicastAddresses
                    .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(a => a.Address.ToString()));
                var gw = string.Join(", ", props.GatewayAddresses
                    .Where(g => g.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(g => g.Address.ToString()));
                var dns = string.Join(", ", props.DnsAddresses
                    .Where(d => d.AddressFamily == AddressFamily.InterNetwork || d.AddressFamily == AddressFamily.InterNetworkV6)
                    .Select(d => d.ToString()));
                string speed = ni.Speed > 0 ? $"{ni.Speed / 1_000_000.0:0} Mbps" : "Não informado";

                list.Add(new NetworkAdapterInfo(
                    ni.Name,
                    ni.NetworkInterfaceType.ToString(),
                    speed,
                    string.IsNullOrEmpty(ipv4) ? "Sem IPv4" : ipv4,
                    string.IsNullOrEmpty(gw) ? "Sem gateway" : gw,
                    string.IsNullOrEmpty(dns) ? "Automático / não informado" : dns));
            }
        }
        catch { }
        return list;
    }

    public static async Task<PingReport> RunDiagnosticAsync(string host = "1.1.1.1", int count = 10,
        string dnsTestHost = "microsoft.com", CancellationToken cancellationToken = default)
    {
        var rtts = new List<double>();
        int received = 0;

        using var ping = new Ping();
        for (int i = 0; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var reply = await ping.SendPingAsync(host, TimeSpan.FromSeconds(2), cancellationToken: cancellationToken).ConfigureAwait(false);
                if (reply.Status == IPStatus.Success)
                {
                    received++;
                    rtts.Add(reply.RoundtripTime);
                }
            }
            catch { cancellationToken.ThrowIfCancellationRequested(); }
            cancellationToken.ThrowIfCancellationRequested();
            if (i < count - 1) await Task.Delay(120, cancellationToken).ConfigureAwait(false);
        }

        double? dnsMs = null;
        try
        {
            var sw = Stopwatch.StartNew();
            var addrs = await Dns.GetHostAddressesAsync(dnsTestHost, cancellationToken).ConfigureAwait(false);
            sw.Stop();
            if (addrs.Length > 0) dnsMs = sw.Elapsed.TotalMilliseconds;
        }
        catch { cancellationToken.ThrowIfCancellationRequested(); }
        cancellationToken.ThrowIfCancellationRequested();

        double loss = count > 0 ? 100.0 * (count - received) / count : 100.0;
        double? min = rtts.Count > 0 ? rtts.Min() : null;
        double? avg = rtts.Count > 0 ? rtts.Average() : null;
        double? max = rtts.Count > 0 ? rtts.Max() : null;
        double? jitter = null;
        if (rtts.Count >= 2)
        {
            double sumDiff = 0;
            for (int i = 1; i < rtts.Count; i++) sumDiff += Math.Abs(rtts[i] - rtts[i - 1]);
            jitter = sumDiff / (rtts.Count - 1);
        }

        var recs = BuildRecommendations(loss, avg, jitter, dnsMs);
        return new PingReport(host, count, received, loss, min, avg, max, jitter, dnsMs, recs);
    }

    static List<string> BuildRecommendations(double loss, double? avg, double? jitter, double? dnsMs)
    {
        var recs = new List<string>();
        var adapters = GetActiveAdapters();
        bool onWifi = adapters.Any(a => a.Type.Contains("Wireless", StringComparison.OrdinalIgnoreCase));

        if (avg == null)
        {
            recs.Add("Sem resposta ICMP do destino testado. Verifique sua conexão física/Wi-Fi ou se o servidor bloqueia ping.");
            return recs;
        }
        if (loss > 0)
            recs.Add($"Perda de pacotes detectada ({loss:0.#}%). Verifique cabo Ethernet, sinal Wi-Fi, interferências ou reinicie o roteador.");
        if (jitter > 12)
            recs.Add($"Jitter elevado ({jitter:0.0} ms), causando variação de latência em jogos. {(onWifi ? "Você está no Wi-Fi — usar cabo Ethernet costuma reduzir drasticamente o jitter." : "Verifique downloads/uploads simultâneos na rede local.")}");
        if (dnsMs > 120)
            recs.Add($"Resolução DNS lenta ({dnsMs:0} ms). Limpar o cache DNS ou testar o servidor DNS do roteador/provedor pode ajudar.");
        if (onWifi && (jitter <= 12 || loss == 0))
            recs.Add("Conexão via Wi-Fi ativa. Para menor variação de ping em partidas competitivas, prefira cabo Ethernet quando possível.");
        if (recs.Count == 0)
            recs.Add("Conexão estável: latência consistente, zero perda de pacotes e resolução DNS rápida. Nenhuma alteração de registro necessária.");
        return recs;
    }

    public static async Task<OpResult> FlushDnsAsync(Engine engine)
    {
        var res = await RunIpConfigAsync("/flushdns", "Cache DNS limpo com sucesso.");
        engine.Log("Limpar cache DNS", res, "Rede");
        return res;
    }

    public static async Task<OpResult> RenewIpAsync(Engine engine)
    {
        var r1 = await RunIpConfigAsync("/release", "IP liberado.");
        if (!r1.Success)
        {
            engine.Log("Renovar configurações de rede", r1, "Rede");
            return r1;
        }
        var r2 = await RunIpConfigAsync("/renew", "Configurações DHCP/IP renovadas.");
        engine.Log("Renovar configurações de rede", r2, "Rede");
        return r2;
    }

    static async Task<OpResult> RunIpConfigAsync(string arg, string okMessage)
    {
        try
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "ipconfig.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            psi.ArgumentList.Add(arg);
            using var p = Process.Start(psi)!;
            var outTask = p.StandardOutput.ReadToEndAsync();
            var errTask = p.StandardError.ReadToEndAsync();
            await p.WaitForExitAsync();
            string output = (await outTask + "\n" + await errTask).Trim();
            return p.ExitCode == 0
                ? new OpResult(true, okMessage)
                : new OpResult(false, string.IsNullOrWhiteSpace(output) ? $"ipconfig {arg} retornou código {p.ExitCode}." : output);
        }
        catch (Exception ex) { return new(false, ex.Message); }
    }
}
