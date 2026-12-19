using System.Text.RegularExpressions;
using VisionaryRouter.Core.Protocol;

namespace VisionaryRouter.Core.Models;

/// <summary>
/// What is known about a model beyond encoder or decoder: which series it belongs to, which
/// video inputs it has, and whether its firmware is behind what Visionary lists.
///
/// From the product pages on visionary-av.com, read in December 2026. A model that is not
/// covered gets every input and no advice, so a new product still works.
/// </summary>
public static partial class ModelCatalog
{
    private static readonly string[] OneHdmi = ["HDMI1"];
    private static readonly string[] HdmiAndUsbC = ["HDMI1", "USB-C"];
    private static readonly string[] OnlyUsbC = ["USB-C"];

    /// <summary>The newest 4-Series version on the E4200 page. Its one-way warning is on the same page.</summary>
    public static readonly Version Listed4Series = new(2, 3, 169);

    /// <summary>4 or 5, or null when the model does not say.</summary>
    public static int? SeriesOf(string? model)
    {
        var name = Normalize(model);
        if (name.Length == 0) return null;
        if (FiveSeries().IsMatch(name)) return 5;
        return FourSeries().IsMatch(name) ? 4 : null;
    }

    /// <summary>The inputs an encoder can be switched between, in the order they are shown.</summary>
    public static IReadOnlyList<string> InputsFor(string? model)
    {
        var name = Normalize(model);
        if (name.Contains("WP-C")) return HdmiAndUsbC;
        if (name.Contains("-WP") || SingleHdmi().IsMatch(name)) return OneHdmi;
        if (name.StartsWith("XB5", StringComparison.Ordinal)) return OnlyUsbC;
        return VisionaryCommand.VideoInputs;
    }

    /// <summary>The same, and the input the encoder says it is on if that is not among them.</summary>
    public static IReadOnlyList<string> InputsFor(Device encoder)
    {
        var inputs = InputsFor(encoder.Model);
        return encoder.VideoInput is { } current && VisionaryCommand.VideoInputs.Contains(current) && !inputs.Contains(current)
            ? VisionaryCommand.VideoInputs.Where(i => i == current || inputs.Contains(i)).ToList()
            : inputs;
    }

    /// <summary>One line when Visionary lists newer firmware for this unit, otherwise null.</summary>
    public static string? FirmwareAdvice(string? model, string? firmware)
    {
        if (SeriesOf(model) != 4 || !Version.TryParse(firmware?.Trim(), out var running) || running >= Listed4Series) return null;
        var found = $"Visionary lists {Listed4Series} for the 4-Series.";
        return running >= new Version(2, 3, 160)
            ? $"{found} Units on {running} need help from support@visionary-av.com to update."
            : $"{found} A unit updated to it cannot go back to an older version.";
    }

    private static string Normalize(string? model) => (model ?? "").Trim().Replace(" ", "").ToUpperInvariant();

    [GeneratedRegex(@"^([ED]5\d{3}|[ED]5-WP|DUET[ED]-5|DUET[ED]5|XB5|MV5)")]
    private static partial Regex FiveSeries();

    [GeneratedRegex(@"^([ED]4\d{3}|E-WP|DUET[ED]-2|DUET[ED]-WP|DUET[ED]$|MV4)")]
    private static partial Regex FourSeries();

    [GeneratedRegex(@"^(E[45][01]00|DUETE$)")]
    private static partial Regex SingleHdmi();
}
