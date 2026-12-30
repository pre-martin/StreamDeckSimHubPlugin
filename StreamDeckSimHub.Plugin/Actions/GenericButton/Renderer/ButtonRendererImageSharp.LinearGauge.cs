// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using System.Globalization;
using System.Numerics;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Model;
using StreamDeckSimHub.Plugin.PropertyLogic;
using StreamDeckSimHub.Plugin.Tools;

namespace StreamDeckSimHub.Plugin.Actions.GenericButton.Renderer;

public partial class ButtonRendererImageSharp
{
    private void RenderLinearGauge(Image<Rgba32> image, StreamDeckKeyInfo keyInfo, DisplayItemLinearGauge gauge)
    {
        var parameters = gauge.DisplayParameters;
        var size = parameters.Size ?? keyInfo.KeySize;
        if (size.Width <= 0 || size.Height <= 0 || parameters.Transparency <= 0) return;

        try
        {
            // Apply the item's opacity once, even where the fill overlaps the background.
            using var layer = gauge.UseBackgroundColor && parameters.Transparency < 1f
                ? new Image<Rgba32>(image.Width, image.Height)
                : null;
            var bounds = new RectangleF(parameters.Position.X, parameters.Position.Y, size.Width, size.Height);
            DrawLinearGauge(layer ?? image, gauge, bounds, layer == null ? parameters.Transparency : 1f);
            if (layer != null)
            {
                image.Mutate(ctx => ctx.DrawImage(layer, parameters.Transparency));
            }
        }
        catch (Exception ex)
        {
            _logger.Error(ex, $"({_coords})   Error rendering linear gauge \"{gauge.DisplayName}\"");
        }
    }

    private void DrawLinearGauge(Image<Rgba32> image, DisplayItemLinearGauge gauge, RectangleF bounds, float opacity)
    {
        var center = new Vector2(bounds.Left + bounds.Width / 2f, bounds.Top + bounds.Height / 2f);
        var rotation = Matrix3x2.CreateRotation(gauge.DisplayParameters.Rotation * (MathF.PI / 180f), center);
        var gaugePath = CreateRoundedRectanglePath(bounds, gauge.CornerRadius);

        if (gauge.UseBackgroundColor)
        {
            var background = gauge.BackgroundColor.WithAlpha(opacity);
            image.Mutate(ctx => ctx.Fill(background, gaugePath.Transform(rotation)));
        }

        var minimum = EvaluateGaugeNumber(gauge.Minimum, $"Gauge Min of \"{gauge.DisplayName}\"");
        var maximum = EvaluateGaugeNumber(gauge.Maximum, $"Gauge Max of \"{gauge.DisplayName}\"");
        var value = EvaluateGaugeNumber(gauge.Value, $"Value of \"{gauge.DisplayName}\"");
        if (!double.IsFinite(minimum) || !double.IsFinite(maximum) || !double.IsFinite(value) || maximum <= minimum) return;

        var baseline = gauge.FillFromZero ? Math.Clamp(0d, minimum, maximum) : minimum;
        value = Math.Clamp(value, minimum, maximum);
        var left = NormalizeGaugeValue(Math.Min(value, baseline), minimum, maximum);
        var right = NormalizeGaugeValue(Math.Max(value, baseline), minimum, maximum);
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

    private double EvaluateGaugeNumber(NCalcHolder holder, string loggingContext)
    {
        // The expression editor keeps the last valid compiled expression while the new input is invalid.
        if (holder.NCalcExpression?.ExpressionString != holder.ExpressionString) return double.NaN;

        var value = _conditionEvaluator.Evaluate(holder, loggingContext);
        return value is byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal
            ? Convert.ToDouble(value, CultureInfo.InvariantCulture)
            : double.NaN;
    }

    private static float NormalizeGaugeValue(double value, double minimum, double maximum)
    {
        // Subtracting two finite endpoints with opposite signs can overflow.
        if (double.IsPositiveInfinity(maximum - minimum))
        {
            return (float)((value / 2 - minimum / 2) / (maximum / 2 - minimum / 2));
        }

        return (float)((value - minimum) / (maximum - minimum));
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
