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

internal static class ArcGaugeRenderer
{
    internal static void Render(Image<Rgba32> image, Size keySize, DisplayItemArcGauge gauge, (float From, float To)? fillRange)
    {
        var parameters = gauge.DisplayParameters;
        var size = parameters.Size ?? keySize;
        var radius = Math.Min(size.Width, size.Height) / 2f;
        if (radius <= 0f || parameters.Transparency <= 0f || !double.IsFinite(gauge.StartAngle) || !double.IsFinite(gauge.EndAngle))
        {
            return;
        }

        var sweep = (float)Math.Clamp(gauge.EndAngle - gauge.StartAngle, -360d, 360d);
        if (Math.Abs(sweep) <= 0f) return;

        var start = (float)((gauge.StartAngle % 360d + parameters.Rotation) % 360d);
        var center = new PointF(parameters.Position.X + size.Width / 2f, parameters.Position.Y + size.Height / 2f);
        var thickness = Math.Min(gauge.Thickness, radius);

        // Apply the item's opacity once where the background and fill overlap.
        using var layer = gauge.UseBackgroundColor && parameters.Transparency < 1f
            ? new Image<Rgba32>(image.Width, image.Height)
            : null;
        var target = layer ?? image;
        var opacity = layer == null ? parameters.Transparency : 1f;
        if (gauge.UseBackgroundColor)
        {
            var background = CreateArcPath(center, radius, thickness, start, sweep, gauge.RoundEnds);
            target.Mutate(ctx => ctx.Fill(gauge.BackgroundColor.WithAlpha(opacity), background));
        }

        if (fillRange is { } range)
        {
            var fill = CreateArcPath(center, radius, thickness, start + sweep * range.From, sweep * (range.To - range.From), gauge.RoundEnds);
            if (gauge.UseGradient)
            {
                DrawArcGradient(target, fill, gauge, center, start, sweep, range, opacity);
            }
            else
            {
                target.Mutate(ctx => ctx.Fill(gauge.Fill.WithAlpha(opacity), fill));
            }
        }

        if (layer != null)
        {
            image.Mutate(ctx => ctx.DrawImage(layer, parameters.Transparency));
        }
    }

    private static IPath CreateArcPath(PointF center, float radius, float thickness, float start, float sweep, bool roundEnds)
    {
        if (Math.Abs(sweep) >= 360f)
        {
            var outer = new EllipsePolygon(center, radius);
            var innerRadius = radius - thickness;
            return innerRadius > 0f ? new ComplexPolygon(outer, new EllipsePolygon(center, innerRadius)) : outer;
        }

        var strokeRadius = radius - thickness / 2f;
        var path = new PathBuilder();
        // ImageSharp measures the starting angle from three o'clock.
        path.AddArc(center, strokeRadius, strokeRadius, 0f, start - 90f, sweep);
        return path.Build().GenerateOutline(thickness, JointStyle.Round, roundEnds ? EndCapStyle.Round : EndCapStyle.Butt);
    }

    private static void DrawArcGradient(Image<Rgba32> image, IPath fill, DisplayItemArcGauge gauge, PointF center,
        float start, float sweep, (float From, float To) range, float opacity)
    {
        // Use the antialiased path as the mask and assign each covered pixel a color by its angle.
        using var mask = new Image<Rgba32>(image.Width, image.Height);
        mask.Mutate(ctx => ctx.Fill(Color.White, fill));
        var startColor = gauge.Fill.ToPixel<Rgba32>().ToVector4();
        var middleColor = gauge.MiddleColor.ToPixel<Rgba32>().ToVector4();
        var endColor = gauge.EndColor.ToPixel<Rgba32>().ToVector4();
        var useMiddleColor = gauge.UseMiddleColor;
        var direction = Math.Sign(sweep);
        var length = Math.Abs(sweep);
        var midAngle = length * (range.From + range.To) / 2f;

        mask.ProcessPixelRows(accessor =>
        {
            for (var y = 0; y < accessor.Height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (var x = 0; x < row.Length; x++)
                {
                    var alpha = row[x].A;
                    if (alpha == 0) continue;

                    var angle = MathF.Atan2(x + 0.5f - center.X, center.Y - (y + 0.5f)) * (180f / MathF.PI);
                    var distance = (angle - start) * direction;
                    // Unwrap around the visible segment so round caps crossing zero keep the endpoint color.
                    distance += MathF.Round((midAngle - distance) / 360f) * 360f;
                    var position = Math.Clamp(distance / length, range.From, range.To);
                    var color = InterpolateArcColor(position, startColor, middleColor, endColor, useMiddleColor);
                    color.A = alpha;
                    row[x] = color;
                }
            }
        });
        image.Mutate(ctx => ctx.DrawImage(mask, opacity));
    }

    private static Rgba32 InterpolateArcColor(float position, Vector4 start, Vector4 middle, Vector4 end, bool useMiddleColor)
    {
        var color = !useMiddleColor ? Vector4.Lerp(start, end, position)
            : position <= 0.5f ? Vector4.Lerp(start, middle, position * 2f)
            : Vector4.Lerp(middle, end, (position - 0.5f) * 2f);
        return new Rgba32(color);
    }
}
