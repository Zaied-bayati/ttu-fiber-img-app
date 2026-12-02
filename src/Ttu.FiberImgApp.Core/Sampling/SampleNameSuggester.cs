using System.Globalization;
using System.Text.RegularExpressions;

namespace Ttu.FiberImgApp.Core.Sampling;

/// <summary>
/// Suggests the next sample name from the last one, so an operator saving hundreds of samples can usually just
/// press Save: a trailing number is incremented and keeps its zero padding (<c>beard_007</c> → <c>beard_008</c>,
/// <c>S9</c> → <c>S10</c>). A name without a trailing number is suggested unchanged.
/// </summary>
public static partial class SampleNameSuggester
{
    public static string Next(string? last)
    {
        if (string.IsNullOrWhiteSpace(last))
            return string.Empty;

        var name = last.Trim();
        var match = TrailingNumber().Match(name);
        if (!match.Success)
            return name;

        var digits = match.Groups[1].Value;
        if (digits.Length > 18 || !long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            return name;

        var next = (value + 1).ToString(CultureInfo.InvariantCulture).PadLeft(digits.Length, '0');
        return name[..match.Index] + next;
    }

    [GeneratedRegex(@"(\d+)$")]
    private static partial Regex TrailingNumber();
}
