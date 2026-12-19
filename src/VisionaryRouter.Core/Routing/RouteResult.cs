namespace VisionaryRouter.Core.Routing;

public enum RouteStatus
{
    Pending = 0,
    Switching = 1,
    Verified = 2,
    Failed = 3,
    Offline = 4,
    Accepted = 5
}

/// <summary>Outcome of routing one decoder.</summary>
public sealed record RouteResult
{
    public required Guid DecoderId { get; init; }
    public required string DecoderName { get; init; }
    public required RouteStatus Status { get; init; }

    /// <summary>The endpoint accepted the command.</summary>
    public bool Commanded { get; init; }

    /// <summary>The decoder reported back the encoder we asked for. This is the one that matters.</summary>
    public bool Verified { get; init; }

    public string? ReportedEncoderIp { get; init; }
    public string? Error { get; init; }

    /// <summary>
    /// Whether the decoder reports video actually arriving, or null if we could not tell.
    ///
    /// Separate from <see cref="Verified"/> on purpose. Verified means the decoder is set to
    /// the requested encoder; this means a picture is reaching it. A false here with Verified
    /// true is usually the source having no input signal rather than a routing failure, so it
    /// is reported rather than treated as an error.
    /// </summary>
    public bool? ReceivingVideo { get; init; }

    /// <summary>4 or 5, when the decoder's model says.</summary>
    public int? DecoderSeries { get; init; }

    /// <summary>The decoder routes video, audio and USB separately, so this route may not reach its picture.</summary>
    public bool Independent { get; init; }

    public bool Success => Status is RouteStatus.Verified or RouteStatus.Accepted;
}

/// <summary>
/// Outcome of a whole routing operation, which may cover many decoders.
///
/// A group route is not all-or-nothing. One dead display must not make three working ones
/// look like a failure, and it must not be buried under a cheerful "route complete" either -
/// so every decoder reports its own result and the caller is expected to show them.
/// </summary>
public sealed record RouteOperationResult
{
    public required string EncoderName { get; init; }
    public required string EncoderIp { get; init; }
    public required IReadOnlyList<RouteResult> Results { get; init; }

    /// <summary>4 or 5, when the encoder's model says.</summary>
    public int? EncoderSeries { get; init; }

    /// <summary>The input the encoder is on, such as HDMI1, when known.</summary>
    public string? EncoderInput { get; init; }

    /// <summary>Whether the encoder reports a video signal on that input, or null if we could not tell.</summary>
    public bool? SourceHasSignal { get; init; }

    /// <summary>
    /// What to tell the operator when the routes were made but there is no picture to see;
    /// null when nothing is known to be wrong. A source without a signal explains every dark
    /// display behind it, so that is said instead of listing the displays.
    /// </summary>
    public string? VideoProblem
    {
        get
        {
            if (SourceHasSignal == false)
            {
                var input = string.IsNullOrWhiteSpace(EncoderInput) ? "" : " on " + EncoderInput.Replace("HDMI", "HDMI ");
                return $"{EncoderName} has no video signal{input}. Check that its source is on and plugged in, or try another input.";
            }

            var displays = Results.Where(r => r.Verified && r.ReceivingVideo == false).ToList();
            if (displays.Count == 0) return null;
            var dark = string.Join(", ", displays.Select(r => r.DecoderName));
            if (displays.Find(r => r.Independent) is { } separate)
                return $"No video is reaching {dark}. {separate.DecoderName} is set to route video, audio and USB separately. Set it to Linked on its own web page.";
            if (SourceHasSignal != true) return $"No video is reaching {dark}.";
            return displays.Exists(r => r.DecoderSeries is { } series && EncoderSeries is { } own && series != own)
                ? $"No video is reaching {dark}, although {EncoderName} has a signal. This mixes 4-Series and 5-Series units, which may not be able to share a stream."
                : $"No video is reaching {dark}, although {EncoderName} has a signal. Check the network switch's multicast (IGMP) settings.";
        }
    }

    public int SuccessCount => Results.Count(r => r.Success);
    public int FailureCount => Results.Count(r => !r.Success);
    public bool AllSucceeded => Results.Count > 0 && FailureCount == 0;
}
