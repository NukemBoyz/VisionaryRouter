using VisionaryRouter.Core.Models;
using VisionaryRouter.Core.Protocol;
using VisionaryRouter.Core.Routing;

namespace VisionaryRouter.Tests;

public class ModelCatalogTests
{
    [Theory]
    // The models on Visionary's 4-Series and 5-Series pages, December 2026.
    [InlineData("E4200", 4, "HDMI1,HDMI2,USB-C")]
    [InlineData("DuetE-2", 4, "HDMI1,HDMI2,USB-C")]
    [InlineData("E4100", 4, "HDMI1")]
    [InlineData("DuetE", 4, "HDMI1")]
    [InlineData("DuetE-WP", 4, "HDMI1")]
    [InlineData("DuetE-WP-H", 4, "HDMI1")]
    [InlineData("DuetE-WP-BT", 4, "HDMI1")]
    [InlineData("E-WP-BT", 4, "HDMI1")]
    [InlineData("E5200", 5, "HDMI1,HDMI2,USB-C")]
    [InlineData("DuetE-5", 5, "HDMI1,HDMI2,USB-C")]
    [InlineData("E5100", 5, "HDMI1")]
    [InlineData("E5000", 5, "HDMI1")]
    [InlineData("E5-WP", 5, "HDMI1")]
    [InlineData("DuetE5-WP-BT", 5, "HDMI1")]
    [InlineData("DuetE5-WP-C", 5, "HDMI1,USB-C")]
    [InlineData("DuetE5-WP-C-BT", 5, "HDMI1,USB-C")]
    public void Encoders_have_the_series_and_inputs_of_their_product_page(string model, int series, string inputs)
    {
        Assert.Equal(DeviceType.Encoder, DeviceClassifier.FromModel(model));
        Assert.Equal(series, ModelCatalog.SeriesOf(model));
        Assert.Equal(inputs.Split(','), ModelCatalog.InputsFor(model));
    }

    [Theory]
    [InlineData("D4100", 4)]
    [InlineData("D4200", 4)]
    [InlineData("DuetD-2", 4)]
    [InlineData("D5000", 5)]
    [InlineData("D5200", 5)]
    [InlineData("DuetD-5", 5)]
    [InlineData("DuetD5-WP", 5)]
    public void Decoders_have_the_series_of_their_product_page(string model, int series)
    {
        Assert.Equal(DeviceType.Decoder, DeviceClassifier.FromModel(model));
        Assert.Equal(series, ModelCatalog.SeriesOf(model));
    }

    [Theory]
    [InlineData("MV4")]
    [InlineData("MV5")]
    [InlineData("XB5")]
    public void Products_that_are_neither_are_left_for_a_person_to_classify(string model) =>
        Assert.Equal(DeviceType.Unknown, DeviceClassifier.FromModel(model));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("E6200")]
    public void An_unknown_model_keeps_every_input_and_gets_no_advice(string? model)
    {
        Assert.Equal(VisionaryCommand.VideoInputs, ModelCatalog.InputsFor(model));
        Assert.Null(ModelCatalog.SeriesOf(model));
        Assert.Null(ModelCatalog.FirmwareAdvice(model, "1.0.0"));
    }

    [Fact]
    public void The_input_an_encoder_reports_is_always_offered()
    {
        var encoder = new Device { Id = Guid.NewGuid(), Name = "Wall", Type = DeviceType.Encoder, IpAddress = "10.0.0.1", Model = "DuetE5-WP-C", VideoInput = "HDMI2" };
        Assert.Equal(["HDMI1", "HDMI2", "USB-C"], ModelCatalog.InputsFor(encoder));
    }

    [Theory]
    [InlineData("E4200", "2.3.152", "cannot go back")]
    [InlineData("D4200", "2.3.165", "support@visionary-av.com")]
    [InlineData("E4200", "2.3.169", null)]
    [InlineData("E4200", "2.4.1-sim", null)]
    [InlineData("E5200", "3.1800.1", null)]
    [InlineData("E4200", null, null)]
    public void Firmware_advice_follows_the_notice_on_the_product_page(string model, string? firmware, string? expected)
    {
        var advice = ModelCatalog.FirmwareAdvice(model, firmware);
        if (expected is null) Assert.Null(advice);
        else Assert.Contains(expected, advice);
    }

    private static RouteOperationResult Dark(int? encoder, int? decoder, bool independent = false) => new()
    {
        EncoderName = "Lectern", EncoderIp = "10.0.0.1", EncoderSeries = encoder, SourceHasSignal = true,
        Results = [new RouteResult { DecoderId = Guid.NewGuid(), DecoderName = "North TV", Status = RouteStatus.Verified, Verified = true, ReceivingVideo = false, DecoderSeries = decoder, Independent = independent }]
    };

    [Fact]
    public void A_dark_display_is_explained_by_the_likeliest_cause()
    {
        Assert.Contains("IGMP", Dark(4, 4).VideoProblem);
        Assert.Contains("IGMP", Dark(null, 5).VideoProblem);
        Assert.Contains("4-Series and 5-Series", Dark(4, 5).VideoProblem);
        Assert.Contains("Linked", Dark(5, 5, independent: true).VideoProblem);
    }
}
