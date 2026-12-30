// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using System.IO.Abstractions.TestingHelpers;
using Newtonsoft.Json;
using SharpDeck.Enums;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using StreamDeckSimHub.Plugin.Actions.GenericButton.JsonSettings;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Model;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Model.Modifiers;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Renderer;
using StreamDeckSimHub.Plugin.PropertyLogic;
using StreamDeckSimHub.Plugin.Tools;

namespace StreamDeckSimHub.PluginTests.Actions.GenericButton;

public class ArcGaugeTests
{
    private static readonly StreamDeckKeyInfo KeyInfo = StreamDeckKeyInfoBuilder.DefaultKeyInfo;
    private static readonly Rgba32 Fill = Color.LimeGreen.ToPixel<Rgba32>();
    private static readonly Rgba32 Background = Color.DimGray.ToPixel<Rgba32>();
    private static readonly Rgba32 Black = Color.Black.ToPixel<Rgba32>();
    private readonly NCalcHandler _ncalc = new();
    private readonly ButtonRendererImageSharp _renderer = new(_ => null);

    [Test]
    public void TestDefaultArcIsCenteredAndOpenAtTheBottom()
    {
        var gauge = DisplayItemArcGauge.Create(KeyInfo.KeySize);
        gauge.UseBackgroundColor = true;

        using var image = _renderer.Render(KeyInfo, [gauge]);

        Assert.That(image[36, 8], Is.EqualTo(Fill));
        Assert.That(image[36, 64], Is.EqualTo(Black));
    }

    [TestCase(180, 58, 13)]
    [TestCase(-180, 13, 58)]
    public void TestArcSweepDirection(int endAngle, int arcX, int otherX)
    {
        var gauge = CreateFullSizeGauge(start: 0, end: endAngle);
        gauge.UseBackgroundColor = true;
        _ncalc.UpdateNCalcHolder("50", gauge.Value);

        using var image = _renderer.Render(KeyInfo, [gauge]);

        Assert.That(image[arcX, 13], Is.EqualTo(Fill));
        Assert.That(image[arcX, 58], Is.EqualTo(Background));
        Assert.That(image[otherX, 13], Is.EqualTo(Black));
    }

    [TestCase("-50", 58, 13)]
    [TestCase("50", 13, 58)]
    public void TestFillFromZero(string value, int filledX, int emptyX)
    {
        var gauge = CreateFullSizeGauge(start: 0, end: 360);
        gauge.UseBackgroundColor = true;
        gauge.FillFromZero = true;
        _ncalc.UpdateNCalcHolder("-100", gauge.Minimum);
        _ncalc.UpdateNCalcHolder(value, gauge.Value);

        using var image = _renderer.Render(KeyInfo, [gauge]);

        Assert.That(image[filledX, 58], Is.EqualTo(Fill));
        Assert.That(image[emptyX, 58], Is.EqualTo(Background));
    }

    [Test]
    public void TestRoundEndsExtendBeyondFlatEnds()
    {
        var gauge = CreateFullSizeGauge(start: 0, end: 90);
        _ncalc.UpdateNCalcHolder("100", gauge.Value);
        using var flat = _renderer.Render(KeyInfo, [gauge]);
        gauge.RoundEnds = true;
        using var round = _renderer.Render(KeyInfo, [gauge]);

        Assert.That(flat[34, 4], Is.EqualTo(Black));
        Assert.That(flat[67, 38], Is.EqualTo(Black));
        Assert.That(round[34, 4], Is.EqualTo(Fill));
        Assert.That(round[67, 38], Is.EqualTo(Fill));
    }

    [Test]
    public void TestAngularGradientStaysFixedAndRotates()
    {
        var gauge = CreateFullSizeGauge(start: 0, end: 180);
        gauge.DisplayParameters.Rotation = 90;
        gauge.UseGradient = true;
        gauge.UseMiddleColor = true;
        gauge.Fill = Color.Blue;
        gauge.MiddleColor = Color.Lime;
        _ncalc.UpdateNCalcHolder("50", gauge.Value);
        using var half = _renderer.Render(KeyInfo, [gauge]);
        _ncalc.UpdateNCalcHolder("100", gauge.Value);
        using var full = _renderer.Render(KeyInfo, [gauge]);

        Assert.Multiple(() =>
        {
            Assert.That(half[58, 58], Is.EqualTo(full[58, 58]));
            Assert.That(half[13, 58], Is.EqualTo(Black));
            Assert.That(full[67, 42].B, Is.GreaterThan(200));
            Assert.That(full[36, 67].G, Is.GreaterThan(240));
            Assert.That(full[4, 40].R, Is.GreaterThan(200));
        });
    }

    [Test]
    public void TestFullCircleIsCircularOnWideDial()
    {
        var gauge = CreateFullSizeGauge(start: 0, end: -360);
        gauge.DisplayParameters.Size = null;
        _ncalc.UpdateNCalcHolder("100", gauge.Value);
        var dial = new StreamDeckKeyInfo(DeviceType.StreamDeckPlus, true, new Size(200, 100), true);

        using var image = _renderer.Render(dial, [gauge]);

        Assert.Multiple(() =>
        {
            Assert.That(image[100, 4], Is.EqualTo(Fill));
            Assert.That(image[100, 95], Is.EqualTo(Fill));
            Assert.That(image[54, 50], Is.EqualTo(Fill));
            Assert.That(image[145, 50], Is.EqualTo(Fill));
            Assert.That(image[100, 50], Is.EqualTo(Black));
            Assert.That(image[33, 50], Is.EqualTo(Black));
        });
    }

    [Test]
    public void TestZeroSweepAndInvalidReading()
    {
        var gauge = CreateFullSizeGauge(start: 0, end: 0);
        gauge.UseBackgroundColor = true;
        using var zeroSweep = _renderer.Render(KeyInfo, [gauge]);
        gauge.EndAngle = 180;
        _ncalc.UpdateNCalcHolder("[Unavailable]", gauge.Value);
        using var invalidValue = _renderer.Render(KeyInfo, [gauge]);

        Assert.That(zeroSweep[58, 13], Is.EqualTo(Black));
        Assert.That(invalidValue[58, 13], Is.EqualTo(Background));
    }

    [Test]
    public async Task TestArcGaugeRoundTripsAndScalesThickness()
    {
        var gauge = DisplayItemArcGauge.Create(KeyInfo.KeySize);
        Assert.That(gauge.StartAngle, Is.EqualTo(-135));
        Assert.That(gauge.EndAngle, Is.EqualTo(135));
        Assert.That(gauge.RoundEnds, Is.True);
        Assert.That(gauge.FillFromZero, Is.False);

        gauge.StartAngle = -110.5;
        gauge.EndAngle = 120.5;
        gauge.Thickness = 8;
        gauge.RoundEnds = false;
        gauge.UseGradient = gauge.UseMiddleColor = gauge.UseBackgroundColor = gauge.FillFromZero = true;
        gauge.MiddleColor = Color.Orange;
        gauge.Modifiers.Add(ModifierBlink.Create());
        _ncalc.UpdateNCalcHolder("[Lower]", gauge.Minimum);
        _ncalc.UpdateNCalcHolder("[Upper]", gauge.Maximum);
        _ncalc.UpdateNCalcHolder("[Current]", gauge.Value);
        var settings = new Settings { KeySize = KeyInfo.KeySize };
        settings.DisplayItems.Add(gauge);
        var converter = new SettingsConverter(new ImageManager(new MockFileSystem(), Mock.Of<ImageUtils>()), _ncalc);
        var json = JsonConvert.SerializeObject(converter.SettingsToDto(settings));
        var dto = JsonConvert.DeserializeObject<SettingsDto>(json)!;
        var dial = new StreamDeckKeyInfo(DeviceType.StreamDeckPlus, true, new Size(200, 100), true);
        var restored = converter.SettingsToModel(dto, dial, strict: true);

        await new ItemScaler().ScaleDisplayItems(restored.DisplayItems,
            (float)dial.KeySize.Width / restored.KeySize.Width, (float)dial.KeySize.Height / restored.KeySize.Height);

        var scaled = (DisplayItemArcGauge)restored.DisplayItems.Single();
        Assert.Multiple(() =>
        {
            Assert.That(scaled.StartAngle, Is.EqualTo(-110.5));
            Assert.That(scaled.EndAngle, Is.EqualTo(120.5));
            Assert.That(scaled.RoundEnds, Is.False);
            Assert.That(scaled.Thickness, Is.EqualTo(11));
            Assert.That(scaled.DisplayParameters.Size, Is.EqualTo(new Size(177, 88)));
            Assert.That(scaled.Minimum.UsedProperties, Is.EquivalentTo(new[] { "Lower" }));
            Assert.That(scaled.Maximum.UsedProperties, Is.EquivalentTo(new[] { "Upper" }));
            Assert.That(scaled.Value.UsedProperties, Is.EquivalentTo(new[] { "Current" }));
            Assert.That(scaled.UseGradient && scaled.UseMiddleColor && scaled.UseBackgroundColor && scaled.FillFromZero, Is.True);
            Assert.That(scaled.MiddleColor, Is.EqualTo(Color.Orange));
            Assert.That(scaled.Modifiers.Single(), Is.TypeOf<ModifierBlink>());
        });
    }

    private static DisplayItemArcGauge CreateFullSizeGauge(double start, double end)
    {
        var gauge = DisplayItemArcGauge.Create(KeyInfo.KeySize);
        gauge.DisplayParameters.Position = Point.Empty;
        gauge.DisplayParameters.Size = null;
        gauge.StartAngle = start;
        gauge.EndAngle = end;
        gauge.Thickness = 8;
        gauge.RoundEnds = false;
        return gauge;
    }
}
