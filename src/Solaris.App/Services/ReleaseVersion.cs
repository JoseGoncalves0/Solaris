using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace Solaris.App.Services;

// Semantic versions used in release notes, optionally prefixed with "v".
public sealed class ReleaseVersion : IComparable<ReleaseVersion>
{
    readonly BigInteger[] _core;
    readonly string[] _pre;
    static readonly Regex Pattern = new(@"^v?(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$", RegexOptions.CultureInvariant);

    ReleaseVersion(BigInteger[] core, string[] pre) { _core = core; _pre = pre; }

    public static bool TryParse(string? text, out ReleaseVersion? version)
    {
        version = null;
        if (text == null || text.Length > 256) return false;
        var match = Pattern.Match(text);
        if (!match.Success) return false;
        string[] pre = match.Groups[4].Success ? match.Groups[4].Value.Split('.') : Array.Empty<string>();
        if (pre.Any(p => p.All(char.IsAsciiDigit) && p.Length > 1 && p[0] == '0')) return false;
        var core = Enumerable.Range(1, 3).Select(i => BigInteger.Parse(match.Groups[i].Value, CultureInfo.InvariantCulture)).ToArray();
        version = new ReleaseVersion(core, pre);
        return true;
    }

    public int CompareTo(ReleaseVersion? other)
    {
        if (other == null) return 1;
        for (int i = 0; i < 3; i++)
        {
            int comparison = _core[i].CompareTo(other._core[i]);
            if (comparison != 0) return comparison;
        }
        if (_pre.Length == 0 || other._pre.Length == 0)
            return (_pre.Length == 0 ? 1 : 0).CompareTo(other._pre.Length == 0 ? 1 : 0);
        for (int i = 0; i < Math.Min(_pre.Length, other._pre.Length); i++)
        {
            bool a = BigInteger.TryParse(_pre[i], NumberStyles.None, CultureInfo.InvariantCulture, out var na);
            bool b = BigInteger.TryParse(other._pre[i], NumberStyles.None, CultureInfo.InvariantCulture, out var nb);
            int comparison = a && b ? na.CompareTo(nb) : a != b ? (a ? -1 : 1) : string.CompareOrdinal(_pre[i], other._pre[i]);
            if (comparison != 0) return comparison;
        }
        return _pre.Length.CompareTo(other._pre.Length);
    }
}
