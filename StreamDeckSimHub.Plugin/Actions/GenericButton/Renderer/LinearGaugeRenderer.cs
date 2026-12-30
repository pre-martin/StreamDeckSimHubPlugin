// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using System.Numerics;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Model;

namespace StreamDeckSimHub.Plugin.Actions.GenericButton.Renderer;

internal static class LinearGaugeRenderer
{
    internal static void Render(Image<Rgba32> image, Size keySize, DisplayItemLinearGauge gauge, (float From, float To)? fillRange)
    {
        var parameters = gauge.DisplayParameters;
        var size = parameters.Size ?? keySize;
        if (size.Width <= 0 || size.Height <= 0 || parameters.Transparency <= 0) return;

        // Apply the item's opacity once, even where the fill overlaps the background.
        using var layer = gauge.UseBackgroundColor && parameters.Transparency < 1f
            ? new Image<Rgba32>(image.Width, image.Height)
            : null;
        var bounds = new RectangleF(parameters.Position.X, parameters.Position.Y, size.Width, size.Height);
        DrawLinearGauge(layer ?? image, gauge, bounds, layer == null ? parameters.Transparency : 1f, fillRange);
        if (layer != null)
        {
            image.Mutate(ctx => ctx.DrawImage(layer, parameters.Transparency));
        }
    }

    private static void DrawLinearGauge(Image<Rgba32> image, DisplayItemLinearGauge gauge, RectangleF bounds, float opacity,
        (float From, float To)? fillRange)
    {
        var center = new Vector2(bounds.Left + bounds.Width / 2f, bounds.Top + bounds.Height / 2f);
        var rotation = Matrix3x2.CreateRotation(gauge.DisplayParameters.Rotation * (MathF.PI / 180f), center);
        var gaugePath = ShapePaths.CreateRoundedRectangle(bounds, gauge.CornerRadius);

        if (gauge.UseBackgroundColor)
        {
            var background = gauge.BackgroundColor.WithAlpha(opacity);
            image.Mutate(ctx => ctx.Fill(background, gaugePath.Transform(rotation)));
        }

        if (fillRange is not { } range) return;
        var (left, right) = range;
        var fillBounds = new RectangleF(bounds.Left + left * bounds.Width, bounds.Top, (right - left) * bounds.Width, bounds.Height);
        if (fillBounds.Width <= 0 || fillBounds.Right <= fillBounds.Left) return;

        IPath fillPath = new RectangularPolygon(fillBounds);
        if (gauge.CornerRadius > 0)
        {
            // Clip to the track shape, keeping the outer radius fixed as the value changes.
            fillPath = left <= 0f && right >= 1f
                ? gaugePath
                : gaugePath.Clip(new ShapeOptions { ClippingOperation = ClippingOperation.Intersection }, fillPath);
        }

        var brush = CreateGaugeFillBrush(gauge, bounds, rotation, opacity);
        image.Mutate(ctx => ctx.Fill(brush, fillPath.Transform(rotation)));
    }

    private static Brush CreateGaugeFillBrush(DisplayItemLinearGauge gauge, RectangleF bounds, Matrix3x2 rotation, float opacity)
    {
        var fill = gauge.Fill.WithAlpha(opacity);
        if (!gauge.UseGradient) return new SolidBrush(fill);

        var end = gauge.EndColor.WithAlpha(opacity);
        ColorStop[] colors = gauge.UseMiddleColor
            ? [new ColorStop(0f, fill), new ColorStop(0.5f, gauge.MiddleColor.WithAlpha(opacity)), new ColorStop(1f, end)]
            : [new ColorStop(0f, fill), new ColorStop(1f, end)];

        // The brush spans the full gauge, not just the portion that is currently filled.
        var startPoint = PointF.Transform(new PointF(bounds.Left, bounds.Top), rotation);
        var endPoint = PointF.Transform(new PointF(bounds.Right, bounds.Top), rotation);
        return new LinearGradientBrush(startPoint, endPoint, GradientRepetitionMode.None, colors);
    }
}
