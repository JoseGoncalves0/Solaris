using Solaris.App.Services;

static class ReleaseVersionTests
{
    public static void Run(Action<bool, string> check)
    {
        static int Compare(string a, string b)
        {
            if (!ReleaseVersion.TryParse(a, out var first) || !ReleaseVersion.TryParse(b, out var second))
                throw new ArgumentException("Versão inválida no teste.");
            return first!.CompareTo(second);
        }
        check(Compare("v0.10.0", "0.9.0") > 0, "compara componentes numericamente");
        check(Compare("1.0.0", "1.0.0-rc.1") > 0, "versão final supera prévia");
        check(Compare("1.0.0-rc.10", "1.0.0-rc.2") > 0, "compara prévias numericamente");
        check(Compare("1.0.0+build.1", "1.0.0+build.2") == 0, "ignora metadados na precedência");
        check(!ReleaseVersion.TryParse("1.0.0-01", out _) && !ReleaseVersion.TryParse("1.0", out _), "rejeita versões inválidas");
    }
}
