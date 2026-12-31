using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace DesktopIsland.Services;

/// <summary>Версия по SemVer 2.0: MAJOR.MINOR.PATCH[-pre][+build]. Build на порядок не влияет.</summary>
public sealed partial class SemVer : IComparable<SemVer>, IEquatable<SemVer>
{
    private readonly int _major, _minor, _patch;
    private readonly string[] _pre;
    private readonly string _text;

    private SemVer(int major, int minor, int patch, string[] pre, string text)
    {
        (_major, _minor, _patch, _pre, _text) = (major, minor, patch, pre, text);
    }

    public static SemVer FromVersion(System.Version v)
    {
        int patch = Math.Max(v.Build, 0);
        return new SemVer(v.Major, v.Minor, patch, [], $"{v.Major}.{v.Minor}.{patch}");
    }

    public static bool TryParse(string? text, [NotNullWhen(true)] out SemVer? version)
    {
        version = null;

        if (text is null || Pattern().Match(text) is not { Success: true } m
            || !int.TryParse(m.Groups[1].Value, out int major)
            || !int.TryParse(m.Groups[2].Value, out int minor)
            || !int.TryParse(m.Groups[3].Value, out int patch))
        {
            return false;
        }

        string[] pre = m.Groups[4].Success ? m.Groups[4].Value.Split('.') : [];

        // Числовая часть pre-release не может начинаться с нуля
        if (pre.Any(p => p.Length > 1 && p[0] == '0' && p.All(char.IsAsciiDigit)))
            return false;

        version = new SemVer(major, minor, patch, pre, text);
        return true;
    }

    public int CompareTo(SemVer? other)
    {
        if (other is null)
            return 1;

        int result = (_major, _minor, _patch).CompareTo((other._major, other._minor, other._patch));
        if (result != 0)
            return result;

        // 1.0.0-alpha меньше, чем 1.0.0
        if (_pre.Length == 0 || other._pre.Length == 0)
            return other._pre.Length.CompareTo(_pre.Length);

        for (int i = 0; i < Math.Min(_pre.Length, other._pre.Length); i++)
        {
            result = CompareIdentifier(_pre[i], other._pre[i]);
            if (result != 0)
                return result;
        }

        return _pre.Length.CompareTo(other._pre.Length);
    }

    private static int CompareIdentifier(string a, string b)
    {
        bool aNumber = a.All(char.IsAsciiDigit), bNumber = b.All(char.IsAsciiDigit);

        if (aNumber != bNumber)
            return aNumber ? -1 : 1;

        if (aNumber && a.Length != b.Length)
            return a.Length.CompareTo(b.Length);

        return Math.Sign(string.CompareOrdinal(a, b));
    }

    public bool Equals(SemVer? other) => other is not null && CompareTo(other) == 0;
    public override bool Equals(object? obj) => Equals(obj as SemVer);
    public override int GetHashCode() => HashCode.Combine(_major, _minor, _patch, string.Join('.', _pre));
    public override string ToString() => _text;

    [GeneratedRegex(@"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?\z")]
    private static partial Regex Pattern();
}
