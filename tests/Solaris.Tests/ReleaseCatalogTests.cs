using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using Solaris.App.Services;

static class ReleaseCatalogTests
{
    sealed class StubHandler(Func<HttpResponseMessage> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(response());
    }

    static ReleaseInfo? Read(HttpStatusCode status, string body)
    {
        using var client = new HttpClient(new StubHandler(() => new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        }));
        return ReleaseCatalog.GetLatestAsync(client).GetAwaiter().GetResult();
    }

    static bool Throws<T>(Action action) where T : Exception
    {
        try { action(); return false; }
        catch (T) { return true; }
    }

    public static void Run(Action<bool, string> check)
    {
        check(ReleaseCatalog.InstalledVersion == "0.3.0", "versão instalada do aplicativo");
        check(ReleaseCatalog.IsNewer("v0.4.0", "0.3.0"), "identifica release mais recente");
        check(!ReleaseCatalog.IsNewer("v0.3.0", "0.3.0"), "versão igual não atualiza");
        check(!ReleaseCatalog.IsNewer("v0.2.0", "0.3.0"), "versão anterior não atualiza");
        bool invalid = false;
        try { ReleaseCatalog.IsNewer("desconhecida", "0.3.0"); }
        catch (FormatException) { invalid = true; }
        check(invalid, "versão inválida é informada");
        var release = Read(HttpStatusCode.OK, """{"tag_name":"v0.4.0","body":"Notas de teste","published_at":"2026-01-01T00:00:00Z"}""");
        check(release?.Tag == "v0.4.0" && release.Notes == "Notas de teste" && release.PublishedAt.HasValue,
            "interpreta metadados de teste");
        check(Read(HttpStatusCode.NotFound, "") == null, "trata ausência de release");
        check(Throws<InvalidDataException>(() => Read(HttpStatusCode.OK, """{"tag_name":"invalida"}""")),
            "rejeita versão inválida nos metadados");
        check(Throws<System.Text.Json.JsonException>(() => Read(HttpStatusCode.OK, "{")),
            "trata JSON inválido");
        check(Throws<HttpRequestException>(() => Read(HttpStatusCode.ServiceUnavailable, "")),
            "trata falha HTTP");
        using var offline = new HttpClient(new StubHandler(() => throw new HttpRequestException("Falha simulada")));
        check(Throws<HttpRequestException>(() => ReleaseCatalog.GetLatestAsync(offline).GetAwaiter().GetResult()),
            "trata falha de conexão");
    }
}
