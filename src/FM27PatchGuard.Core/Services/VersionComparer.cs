using System.Text.RegularExpressions;

namespace FM27PatchGuard.Core.Services;

public static partial class VersionComparer
{
    [GeneratedRegex(@"(\d+(?:\.\d+)+)")]
    private static partial Regex DottedVersionRegex();

    [GeneratedRegex(@"be\.(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex BepInExBuildRegex();

    public static string Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "";

        var trimmed = raw.Trim();
        if (trimmed.StartsWith("v", StringComparison.OrdinalIgnoreCase) && trimmed.Length > 1 && char.IsDigit(trimmed[1]))
            trimmed = trimmed[1..];
        return trimmed;
    }

    /// <summary>
    /// Compares two version strings. Returns negative if left is older, 0 if equal,
    /// positive if left is newer, or null if the strings cannot be reliably ordered.
    /// </summary>
    public static int? Compare(string? left, string? right)
    {
        var a = Normalize(left);
        var b = Normalize(right);
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
            return null;

        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
            return 0;

        var beA = BepInExBuildRegex().Match(a);
        var beB = BepInExBuildRegex().Match(b);
        if (beA.Success && beB.Success
            && int.TryParse(beA.Groups[1].Value, out var numA)
            && int.TryParse(beB.Groups[1].Value, out var numB))
        {
            return numA.CompareTo(numB);
        }

        var dotA = DottedVersionRegex().Match(a);
        var dotB = DottedVersionRegex().Match(b);
        if (dotA.Success && dotB.Success
            && TryParsePaddedVersion(dotA.Groups[1].Value, out var verA)
            && TryParsePaddedVersion(dotB.Groups[1].Value, out var verB))
        {
            return verA.CompareTo(verB);
        }

        return null;
    }

    private static bool TryParsePaddedVersion(string text, out Version version)
    {
        var parts = text.Split('.').Take(4).ToList();
        while (parts.Count < 2)
            parts.Add("0");
        return Version.TryParse(string.Join('.', parts), out version!);
    }
}
