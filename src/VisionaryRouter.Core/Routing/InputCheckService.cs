using Microsoft.Extensions.Logging;
using VisionaryRouter.Core.Devices;
using VisionaryRouter.Core.Models;
using VisionaryRouter.Core.Protocol;

namespace VisionaryRouter.Core.Routing;

public sealed class InputCheckOptions
{
    /// <summary>Wait after a switch before believing a reading: for a moment the encoder may still describe the old input.</summary>
    public TimeSpan Settle { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>How many readings an input gets to show a signal after settling.</summary>
    public int Attempts { get; set; } = 8;

    public TimeSpan Interval { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>How many times to send the switch back to the original input before reporting that it failed.</summary>
    public int RestoreAttempts { get; set; } = 5;
}

/// <summary>What one input showed. Null means it could not be checked.</summary>
public sealed record InputReading(string Input, bool? Present, string? Timing);

public sealed record InputCheckResult(bool Success, string? SelectedInput, IReadOnlyList<InputReading> Readings, string? Error);

/// <summary>
/// Finds out which of an encoder's inputs have a signal.
///
/// The endpoint only reports a signal for the input it is using, so the one way to know about
/// the others is to switch to each in turn. That interrupts the picture on every display
/// following the encoder, so it only ever runs when an operator asks, and putting the
/// original input back matters more than anything else here.
/// </summary>
public sealed class InputCheckService(
    VisionaryDeviceClient client, InputCheckOptions options, ILogger<InputCheckService> logger)
{
    public async Task<InputCheckResult> CheckAsync(Device encoder)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        using var change = encoder.BeginInputChange();
        if (change is null) return Refuse(encoder, $"{encoder.Name}'s input is already being changed. Try again in a moment.");

        var original = await client.ReadVideoInputAsync(encoder);
        if (string.IsNullOrWhiteSpace(original)) return Refuse(encoder, $"{encoder.Name} did not answer, so its inputs were not checked.");
        if (!VisionaryCommand.VideoInputs.Contains(original, StringComparer.Ordinal))
        {
            // AUTO, for example: we have no command that would put it back.
            return Refuse(encoder, $"{encoder.Name} is set to {original}, which this app cannot put back, so its inputs were not checked.");
        }

        var inputs = ModelCatalog.InputsFor(encoder);
        if (inputs.Count < 2) return Refuse(encoder, $"{encoder.Name} has only one input.");

        logger.LogInformation("INPUT CHECK {Encoder}: starting from {Input}", encoder.Name, original);

        var readings = new List<InputReading>();
        var before = await client.ReadVideoSignalAsync(encoder);
        readings.Add(Remember(encoder, original, before));

        bool restored;
        try
        {
            foreach (var input in inputs.Where(i => i != original))
            {
                var present = await SelectAsync(encoder, input) ? await ReadSettledSignalAsync(encoder) : null;
                readings.Add(Remember(encoder, input, present));
            }
        }
        finally
        {
            restored = false;
            for (var attempt = 0; attempt < Math.Max(1, options.RestoreAttempts) && !restored; attempt++)
            {
                restored = await SelectAsync(encoder, original);
            }
        }

        var ordered = inputs.Select(i => readings.Single(r => r.Input == i)).ToList();

        if (!restored)
        {
            var left = await client.ReadVideoInputAsync(encoder);
            logger.LogWarning("INPUT CHECK {Encoder}: could not return to {Input}, encoder reports {Left}", encoder.Name, original, left);
            return new InputCheckResult(false, left, ordered,
                $"{encoder.Name} could not be put back on {Label(original)}. It reports {(left is null ? "nothing" : Label(left))}. Choose the input again.");
        }

        var after = await ReadSettledSignalAsync(encoder);
        Remember(encoder, original, after);
        var lost = before == true && after != true;
        return new InputCheckResult(!lost, original, ordered,
            lost ? $"{encoder.Name} is back on {Label(original)}, but its signal has not returned yet." : null);
    }

    private async Task<bool> SelectAsync(Device encoder, string input)
    {
        var sent = await client.SelectVideoInputAsync(encoder, input);
        if (!sent.Success) return false;

        for (var attempt = 0; attempt < 4; attempt++)
        {
            await Task.Delay(options.Interval);
            if (await client.ReadVideoInputAsync(encoder) == input) return true;
        }

        return false;
    }

    /// <summary>Two readings in a row have to agree on a signal, so a leftover from the previous input does not count.</summary>
    private async Task<bool?> ReadSettledSignalAsync(Device encoder)
    {
        await Task.Delay(options.Settle);

        bool? last = null;
        var inARow = 0;
        for (var attempt = 0; attempt < Math.Max(2, options.Attempts); attempt++)
        {
            if (attempt > 0) await Task.Delay(options.Interval);
            last = await client.ReadVideoSignalAsync(encoder);
            inARow = last == true ? inARow + 1 : 0;
            if (inARow == 2) return true;
        }

        return last;
    }

    private static InputReading Remember(Device encoder, string input, bool? present)
    {
        var timing = present == true ? encoder.VideoTiming : null;
        if (present is { } known) encoder.InputSignals[input] = new InputSignal(known, timing, DateTime.UtcNow);
        return new InputReading(input, present, timing);
    }

    private static InputCheckResult Refuse(Device encoder, string error) => new(false, encoder.VideoInput, [], error);

    private static string Label(string input) => input.Replace("HDMI", "HDMI ");
}
