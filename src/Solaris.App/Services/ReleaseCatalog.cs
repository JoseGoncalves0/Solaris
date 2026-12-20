using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json.Serialization;

namespace Solaris.App.Services;

public sealed record ReleaseInfo(string Tag, string Notes, DateTimeOffset? PublishedAt);

public static class ReleaseCatalog
{
    public const string ReleasesPage = "https://github.com/JoseGoncalves0/Solaris/releases";
    const string LatestEndpoint = "https://api.github.com/repos/JoseGoncalves0/Solaris/releases/latest";
    static readonly HttpClient Client = CreateClient();

    static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SOLARIS/0.3");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static string InstalledVersion
    {
        get
        {
            var version = typeof(ReleaseCatalog).Assembly.GetName().Version
                ?? throw new InvalidOperationException("Versão instalada indisponível.");
            return $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";
        }
    }

    sealed class ApiRelease
    {
        [JsonPropertyName("tag_name")] public string? Tag { get; set; }
        [JsonPropertyName("body")] public string? Body { get; set; }
        [JsonPropertyName("published_at")] public DateTimeOffset? PublishedAt { get; set; }
    }

    public static Task<ReleaseInfo?> GetLatestAsync(CancellationToken cancellationToken = default)
        => GetLatestAsync(Client, cancellationToken);

    public static async Task<ReleaseInfo?> GetLatestAsync(HttpClient client, CancellationToken cancellationToken = default)
    {
        using var response = await client.GetAsync(LatestEndpoint, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        var release = await response.Content.ReadFromJsonAsync<ApiRelease>(cancellationToken: cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(release?.Tag)) throw new InvalidDataException("A release não informou uma versão.");
        if (!ReleaseVersion.TryParse(release.Tag, out _)) throw new InvalidDataException("Versão da release inválida.");
        return new ReleaseInfo(release.Tag, release.Body ?? "", release.PublishedAt);
    }

    public static bool IsNewer(string candidate, string installed)
    {
        if (!ReleaseVersion.TryParse(candidate, out var latest) || !ReleaseVersion.TryParse(installed, out var current))
            throw new FormatException("A versão informada não segue o formato esperado.");
        return latest!.CompareTo(current) > 0;
    }

    public static async Task RecordCheckAsync(string outcome)
    {
        try
        {
            string directory = Path.Combine(AppPaths.Data, "logs");
            Directory.CreateDirectory(directory);
            await File.AppendAllTextAsync(Path.Combine(directory, "release-check.log"),
                $"{DateTimeOffset.UtcNow:O} {outcome}{Environment.NewLine}").ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A logging failure must not prevent checking the release.
        }
    }
}

