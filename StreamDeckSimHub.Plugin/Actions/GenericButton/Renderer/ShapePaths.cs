// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing;

namespace StreamDeckSimHub.Plugin.Actions.GenericButton.Renderer;

internal static class ShapePaths
{
    internal static IPath CreateRoundedRectangle(RectangleF rect, float cornerRadius)
    {
        var left = rect.Left;
        var top = rect.Top;
        var right = rect.Right;
        var bottom = rect.Bottom;
        var radius = Math.Clamp(cornerRadius, 0f, MathF.Min(rect.Width, rect.Height) / 2f);

        if (radius <= 0f)
        {
            return new RectangularPolygon(rect);
        }

        var pathBuilder = new PathBuilder();
        pathBuilder.StartFigure();
        pathBuilder.MoveTo(new PointF(left + radius, top));
        pathBuilder.LineTo(right - radius, top);
        pathBuilder.ArcTo(radius, radius, 0, false, true, new PointF(right, top + radius));
        pathBuilder.LineTo(right, bottom - radius);
        pathBuilder.ArcTo(radius, radius, 0, false, true, new PointF(right - radius, bottom));
        pathBuilder.LineTo(left + radius, bottom);
        pathBuilder.ArcTo(radius, radius, 0, false, true, new PointF(left, bottom - radius));
        pathBuilder.LineTo(left, top + radius);
        pathBuilder.ArcTo(radius, radius, 0, false, true, new PointF(left + radius, top));
        pathBuilder.CloseFigure();

        return pathBuilder.Build();
    }
}
