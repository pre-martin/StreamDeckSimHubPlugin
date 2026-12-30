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

public class LinearGaugeTests
{
    private static readonly StreamDeckKeyInfo KeyInfo = StreamDeckKeyInfoBuilder.DefaultKeyInfo;
    private static readonly Rgba32 Fill = Color.LimeGreen.ToPixel<Rgba32>();
    private static readonly Rgba32 Background = Color.DimGray.ToPixel<Rgba32>();
    private readonly NCalcHandler _ncalc = new();

    [TestCase(72, 72, 64, 12)]
    [TestCase(200, 100, 180, 16)]
    public void TestNewGaugeIsCenteredAndSizedLikeAProgressBar(int keyWidth, int keyHeight, int width, int height)
    {
        var gauge = DisplayItemLinearGauge.Create(new Size(keyWidth, keyHeight));

        Assert.That(gauge.DisplayParameters.Size, Is.EqualTo(new Size(width, height)));
        Assert.That(gauge.DisplayParameters.Position, Is.EqualTo(new Point((keyWidth - width) / 2, (keyHeight - height) / 2)));
    }

    [TestCase(-100, 100, -50, 20, 45)]
    [TestCase(-100, 100, 50, 45, 20)]
    [TestCase(10, 110, 60, 10, 45)]
    [TestCase(-110, -10, -60, 45, 10)]
    [TestCase(-100, 100, -500, 5, 45)]
    public void TestFillFromZero(int minimum, int maximum, int value, int filledX, int emptyX)
    {
        var gauge = CreateFullSizeGauge();
        gauge.FillFromZero = true;
        gauge.UseBackgroundColor = true;
        _ncalc.UpdateNCalcHolder("[Min]", gauge.Minimum);
        _ncalc.UpdateNCalcHolder("[Max]", gauge.Maximum);
        _ncalc.UpdateNCalcHolder("[Value]", gauge.Value);
        var renderer = new ButtonRendererImageSharp(property => property switch
        {
            "Min" => minimum,
            "Max" => maximum,
            "Value" => value,
            _ => null
        });

        using var image = renderer.Render(KeyInfo, [gauge]);

        Assert.That(image[filledX, 36], Is.EqualTo(Fill));
        Assert.That(image[emptyX, 36], Is.EqualTo(Background));
    }

    [TestCase("10", "10", "10")]
    [TestCase("100", "0", "50")]
    [TestCase("0", "100", "'50'")]
    [TestCase("0", "100", "[Unavailable]")]
    [TestCase("0", "100", "50 +")]
    public void TestInvalidReadingLeavesBackground(string minimum, string maximum, string value)
    {
        var gauge = CreateFullSizeGauge();
        gauge.UseBackgroundColor = true;
        _ncalc.UpdateNCalcHolder(minimum, gauge.Minimum);
        _ncalc.UpdateNCalcHolder(maximum, gauge.Maximum);
        _ncalc.UpdateNCalcHolder(value, gauge.Value);

        using var image = new ButtonRendererImageSharp(_ => null).Render(KeyInfo, [gauge]);

        Assert.That(image[10, 36], Is.EqualTo(Background));
    }

    [Test]
    public void TestGradientStaysFixedAndRotatesWithGauge()
    {
        var gauge = CreateFullSizeGauge();
        gauge.Fill = Color.Blue;
        gauge.UseGradient = true;
        gauge.UseMiddleColor = true;
        gauge.MiddleColor = Color.Lime;
        gauge.DisplayParameters.Rotation = 90;
        _ncalc.UpdateNCalcHolder("50", gauge.Value);
        var renderer = new ButtonRendererImageSharp(_ => null);

        using var half = renderer.Render(KeyInfo, [gauge]);
        _ncalc.UpdateNCalcHolder("100", gauge.Value);
        using var full = renderer.Render(KeyInfo, [gauge]);

        Assert.Multiple(() =>
        {
            Assert.That(half[36, 24], Is.EqualTo(full[36, 24]));
            Assert.That(half[36, 45], Is.EqualTo(Color.Black.ToPixel<Rgba32>()));
            Assert.That(full[36, 4].B, Is.GreaterThan(full[36, 4].R));
            Assert.That(full[36, 36].G, Is.GreaterThan(240));
            Assert.That(full[36, 68].R, Is.GreaterThan(full[36, 68].B));
        });
    }

    [Test]
    public void TestRoundedFillIsClippedToGaugeOutline()
    {
        var gauge = DisplayItemLinearGauge.Create(KeyInfo.KeySize);
        gauge.DisplayParameters.Position = new Point(5, 8);
        gauge.DisplayParameters.Size = new Size(60, 20);
        gauge.CornerRadius = 20;
        _ncalc.UpdateNCalcHolder("50", gauge.Value);

        using var image = new ButtonRendererImageSharp(_ => null).Render(KeyInfo, [gauge]);

        Assert.That(image[5, 8], Is.EqualTo(Color.Black.ToPixel<Rgba32>()));
        Assert.That(image[20, 17], Is.EqualTo(Fill));
        Assert.That(image[40, 17], Is.EqualTo(Color.Black.ToPixel<Rgba32>()));
    }

    [Test]
    public void TestGaugeTransparencyAppliesToFillAndBackgroundTogether()
    {
        var gauge = CreateFullSizeGauge();
        gauge.Fill = Color.Red;
        gauge.BackgroundColor = Color.Blue;
        gauge.UseBackgroundColor = true;
        gauge.DisplayParameters.Transparency = 0.5f;
        _ncalc.UpdateNCalcHolder("50", gauge.Value);

        using var image = new ButtonRendererImageSharp(_ => null).Render(KeyInfo, [gauge]);

        Assert.That(image[10, 36].R, Is.EqualTo(128).Within(1));
        Assert.That(image[10, 36].B, Is.Zero);
        Assert.That(image[60, 36].B, Is.EqualTo(128).Within(1));
    }

    [Test]
    public async Task TestGaugeSettingsRoundTripAndScaleToDial()
    {
        var gauge = DisplayItemLinearGauge.Create(KeyInfo.KeySize);
        gauge.DisplayParameters.Position = new Point(18, 18);
        gauge.DisplayParameters.Size = new Size(36, 36);
        gauge.DisplayParameters.Rotation = 180;
        gauge.CornerRadius = 9;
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

        var scaled = (DisplayItemLinearGauge)restored.DisplayItems.Single();
        Assert.Multiple(() =>
        {
            Assert.That(scaled.DisplayParameters.Position, Is.EqualTo(new Point(50, 25)));
            Assert.That(scaled.DisplayParameters.Size, Is.EqualTo(new Size(100, 50)));
            Assert.That(scaled.DisplayParameters.Rotation, Is.EqualTo(180));
            Assert.That(scaled.CornerRadius, Is.EqualTo(12));
            Assert.That(scaled.Minimum.UsedProperties, Is.EquivalentTo(new[] { "Lower" }));
            Assert.That(scaled.Maximum.UsedProperties, Is.EquivalentTo(new[] { "Upper" }));
            Assert.That(scaled.Value.UsedProperties, Is.EquivalentTo(new[] { "Current" }));
            Assert.That(scaled.UseGradient && scaled.UseMiddleColor && scaled.UseBackgroundColor && scaled.FillFromZero, Is.True);
            Assert.That(scaled.MiddleColor, Is.EqualTo(Color.Orange));
            Assert.That(scaled.Modifiers.Single(), Is.TypeOf<ModifierBlink>());
        });
    }

    private static DisplayItemLinearGauge CreateFullSizeGauge()
    {
        var gauge = DisplayItemLinearGauge.Create(KeyInfo.KeySize);
        gauge.DisplayParameters.Position = Point.Empty;
        gauge.DisplayParameters.Size = null;
        gauge.CornerRadius = 0;
        return gauge;
    }
}
