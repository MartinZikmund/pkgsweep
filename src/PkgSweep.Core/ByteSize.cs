using System.Globalization;
using System.Text.RegularExpressions;

namespace PkgSweep.Core;

public static partial class ByteSize
{
    private static readonly string[] Units = ["KB", "MB", "GB", "TB"];

    public static string Format(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes} B";
        }

        var value = bytes / 1024d;
        var unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{value:F1} {Units[unit]}");
    }

    /// <summary>Reads sizes like 20GB or 1.5 MB. The unit is required, because a bare number is too easy to get wrong.</summary>
    public static bool TryParse(string? text, out long bytes)
    {
        bytes = 0;
        if (SizePattern().Match(text ?? "") is not { Success: true } match)
        {
            return false;
        }

        var power = Array.IndexOf(Units, match.Groups[2].Value.ToUpperInvariant()) + 1;
        var value = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * Math.Pow(1024, power);
        bytes = value < long.MaxValue ? (long)value : 0;
        return bytes > 0;
    }

    [GeneratedRegex(@"^\s*(\d+(?:\.\d+)?)\s*(B|KB|MB|GB|TB)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex SizePattern();
}
