using Microsoft.Extensions.Logging.Abstractions;
using VisionaryRouter.Core.Devices;
using VisionaryRouter.Core.Models;
using VisionaryRouter.Core.Routing;

namespace VisionaryRouter.Tests;

public class InputCheckTests
{
    private const string Ip = "10.0.0.10";

    private static (InputCheckService Inputs, VisionaryDeviceClient Client, FakeTransport Transport, FakeEndpoint Endpoint, Device Encoder) Build(params string[] signals)
    {
        var transport = new FakeTransport();
        var endpoint = transport.AddEncoder(Ip, signal: false);
        endpoint.InputsWithSignal = signals;
        var client = new VisionaryDeviceClient(transport, NullLogger<VisionaryDeviceClient>.Instance);
        var options = new InputCheckOptions { Settle = TimeSpan.Zero, Interval = TimeSpan.Zero, Attempts = 3, RestoreAttempts = 2 };
        var encoder = new Device { Id = Guid.NewGuid(), Name = "Lectern PC", Type = DeviceType.Encoder, IpAddress = Ip };
        return (new InputCheckService(client, options, NullLogger<InputCheckService>.Instance), client, transport, endpoint, encoder);
    }

    private static bool Switched(FakeTransport transport) => transport.Sent.Any(s => s.Command.Contains("&STREAM.VIDEO="));

    [Fact]
    public async Task Every_input_is_read_and_the_original_is_put_back()
    {
        var (inputs, _, _, endpoint, encoder) = Build("HDMI2");
        endpoint.VideoInput = "HDMI2";

        var result = await inputs.CheckAsync(encoder);

        Assert.True(result.Success);
        Assert.Equal([("HDMI1", false), ("HDMI2", true), ("USB-C", false)], result.Readings.Select(r => (r.Input, r.Present!.Value)));
        Assert.Equal("HDMI2", endpoint.VideoInput);
        Assert.Equal("HDMI2", encoder.VideoInput);
        Assert.True(encoder.VideoSignalPresent);
        Assert.False(encoder.InputChanging);
        Assert.False(encoder.InputSignals["USB-C"].Present);
        Assert.Equal("1920×1080 60Hz", encoder.InputSignals["HDMI2"].Timing);
    }

    [Fact]
    public async Task Not_getting_back_to_the_original_input_is_reported()
    {
        var (inputs, _, _, endpoint, encoder) = Build("HDMI1");
        endpoint.IgnoredInput = "HDMI1";

        var result = await inputs.CheckAsync(encoder);

        Assert.False(result.Success);
        Assert.Equal("USB-C", result.SelectedInput);
        Assert.Contains("could not be put back on HDMI 1", result.Error);
        Assert.False(encoder.InputChanging);
    }

    [Fact]
    public async Task An_encoder_on_automatic_input_is_left_alone()
    {
        var (inputs, _, transport, endpoint, encoder) = Build("HDMI1");
        endpoint.VideoInput = "AUTO";

        var result = await inputs.CheckAsync(encoder);

        Assert.False(result.Success);
        Assert.Contains("AUTO", result.Error);
        Assert.False(Switched(transport));
    }

    [Fact]
    public async Task Only_one_change_runs_at_a_time()
    {
        var (inputs, _, transport, _, encoder) = Build("HDMI1");
        using (encoder.BeginInputChange())
        {
            Assert.False((await inputs.CheckAsync(encoder)).Success);
            Assert.False(Switched(transport));
            Assert.True(encoder.InputChanging);
        }

        Assert.True((await inputs.CheckAsync(encoder)).Success);
    }

    [Fact]
    public async Task A_reading_during_a_switch_is_not_remembered_for_an_input()
    {
        var (_, client, _, _, encoder) = Build("HDMI1");
        await client.ReadVideoInputAsync(encoder);

        using (encoder.BeginInputChange()) await client.ReadVideoSignalAsync(encoder);
        Assert.Empty(encoder.InputSignals);

        await client.ReadVideoSignalAsync(encoder);
        Assert.True(encoder.InputSignals["HDMI1"].Present);
    }
}
