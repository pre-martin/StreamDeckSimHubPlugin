// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using NLog;
using SharpDeck.Events.Received;
using SixLabors.Fonts;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using StreamDeckSimHub.Plugin.ActionEditor.Tools;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Model;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Model.Modifiers;
using StreamDeckSimHub.Plugin.PropertyLogic;
using StreamDeckSimHub.Plugin.Tools;
using Size = SixLabors.ImageSharp.Size;

namespace StreamDeckSimHub.Plugin.Actions.GenericButton.Renderer;

public class ButtonRendererImageSharp : IButtonRenderer
{
    private readonly Logger _logger = LogManager.GetCurrentClassLogger();
    private readonly StreamDeckKeyInfo _defaultKeyInfo = StreamDeckKeyInfoBuilder.DefaultKeyInfo;
    private readonly NCalcHandler _ncalcHandler = new();
    private readonly FormatHelper _formatHelper = new();
    private readonly ConditionEvaluator _conditionEvaluator;
    private Coordinates _coords = new() { Column = -1, Row = -1 };

    public ButtonRendererImageSharp(GetPropertyDelegate getProperty)
    {
        _conditionEvaluator = new ConditionEvaluator(
            _ncalcHandler,
            getProperty,
            () => _coords.ToString());
    }

    public void SetCoordinates(Coordinates coordinates)
    {
        _coords = coordinates;
    }

    public Image<Rgba32> Render(StreamDeckKeyInfo targetKeyInfo, Collection<DisplayItem> displayItems, BlinkOverride? blinkOverride = null, bool warning = false)
    {
        _logger.Debug($"({_coords}) Rendering...");
        var image = new Image<Rgba32>(targetKeyInfo.KeySize.Width, targetKeyInfo.KeySize.Height, Color.Black);

        // Iterate over all display items.
        foreach (var displayItem in displayItems)
        {
            if (!_conditionEvaluator.IsItemActive(displayItem)) continue;

            // Check if any active ModifierBlink is in the "Off" (= hide) phase.
            // When blinkOverride is enabled, it owns the phase state (all blink in sync). Otherwise, each ModifierBlink uses its own individual phase state.
            var shouldHideForBlink = false;
            foreach (var modifier in displayItem.Modifiers)
            {
                if (modifier is ModifierBlink modifierBlink && _conditionEvaluator.IsModifierActive(modifier))
                {
                    if (blinkOverride is { Enabled: true } ? blinkOverride.IsOffPhase() : modifierBlink.IsOffPhase())
                    {
                        shouldHideForBlink = true;
                        break;
                    }
                }
            }

            if (shouldHideForBlink) continue;

            // Render the item.
            switch (displayItem)
            {
                case DisplayItemBox boxItem:
                    RenderBox(image, targetKeyInfo, boxItem);
                    break;
                case DisplayItemImage imageItem:
                    RenderImage(image, targetKeyInfo, imageItem);
                    break;
                case DisplayItemText textItem:
                    RenderText(image, targetKeyInfo, textItem);
                    break;
                case DisplayItemValue valueItem:
                    RenderValue(image, targetKeyInfo, valueItem);
                    break;
                case DisplayItemGauge gauge:
                    RenderGauge(image, targetKeyInfo.KeySize, gauge);
                    break;
                default:
                    _logger.Warn($"({_coords})   Unknown DisplayItem type: {displayItem.GetType().Name}");
                    break;
            }
            //image.SaveAsPng($@"\image_{_coords}_{DateTime.Now:yyyy-MM-dd-HH-mm-ss-fff}_{displayItem.DisplayName}.png");
        }

        if (warning)
        {
            //image.Mutate(ctx => ctx.Fill(Color.FromRgba(0, 0, 0, 128)));
            RenderDisconnectedWarning(image);
        }

        return image;
    }

    /// <summary>
    /// Renders a box.
    /// </summary>
    private void RenderBox(Image<Rgba32> image, StreamDeckKeyInfo keyInfo, DisplayItemBox boxItem)
    {
        try
        {
            // Color + Transparency + Color Modifiers
            var color = boxItem.Color.WithAlpha(boxItem.DisplayParameters.Transparency);
            foreach (var modifier in boxItem.Modifiers)
            {
                if (modifier is ModifierColor modifierColor && _conditionEvaluator.IsModifierActive(modifier))
                {
                    color = modifierColor.Color.WithAlpha(boxItem.DisplayParameters.Transparency);
                }
            }

            // Position + Size + Corner Radius
            var position = boxItem.DisplayParameters.Position;
            var boundingSize = boxItem.DisplayParameters.Size ?? keyInfo.KeySize;
            var rect = new RectangleF(position.X, position.Y, boundingSize.Width, boundingSize.Height);
            var path = ShapePaths.CreateRoundedRectangle(rect, boxItem.CornerRadius);

            // Rotation
            if (boxItem.DisplayParameters.Rotation == 0)
            {
                // No rotation
                if (boxItem.IsFilled)
                {
                    image.Mutate(ctx => ctx.Fill(color, path));
                }
                else
                {
                    image.Mutate(ctx => ctx.Draw(color, boxItem.BorderWidth, path));
                }
            }
            else
            {
                // With rotation, create a rotated shape using matrix transformation
                var centerPoint = new PointF(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f);
                var rotationRadians = boxItem.DisplayParameters.Rotation * (float)Math.PI / 180f;

                // Create transformation: translate to origin, rotate, translate back to center
                var transform = Matrix3x2.CreateTranslation(-centerPoint) *
                                Matrix3x2.CreateRotation(rotationRadians) *
                                Matrix3x2.CreateTranslation(centerPoint);

                image.Mutate(ctx =>
                {
                    ctx.SetDrawingTransform(transform);
                    if (boxItem.IsFilled)
                    {
                        ctx.Fill(color, path);
                    }
                    else
                    {
                        ctx.Draw(color, boxItem.BorderWidth, path);
                    }
                    ctx.SetDrawingTransform(Matrix3x2.Identity);
                });
            }
        }
        catch (Exception ex)
        {
            _logger.Error(ex, $"({_coords})   Error rendering box item \"{boxItem.DisplayName}\"");
        }
    }

    private void RenderGauge(Image<Rgba32> image, Size keySize, DisplayItemGauge gauge)
    {
        try
        {
            var fillRange = GetGaugeFillRange(gauge);
            switch (gauge)
            {
                case DisplayItemLinearGauge linear:
                    LinearGaugeRenderer.Render(image, keySize, linear, fillRange);
                    break;
                case DisplayItemArcGauge arc:
                    ArcGaugeRenderer.Render(image, keySize, arc, fillRange);
                    break;
                default:
                    _logger.Warn($"({_coords})   Unknown DisplayItem type: {gauge.GetType().Name}");
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.Error(ex, $"({_coords})   Error rendering {gauge.GetType().Name} \"{gauge.DisplayName}\"");
        }
    }

    private (float From, float To)? GetGaugeFillRange(DisplayItemGauge gauge)
    {
        var minimum = EvaluateGaugeNumber(gauge.Minimum, $"Gauge Min of \"{gauge.DisplayName}\"");
        var maximum = EvaluateGaugeNumber(gauge.Maximum, $"Gauge Max of \"{gauge.DisplayName}\"");
        var value = EvaluateGaugeNumber(gauge.Value, $"Value of \"{gauge.DisplayName}\"");
        if (!double.IsFinite(minimum) || !double.IsFinite(maximum) || !double.IsFinite(value) || maximum <= minimum) return null;

        var baseline = gauge.FillFromZero ? Math.Clamp(0d, minimum, maximum) : minimum;
        value = Math.Clamp(value, minimum, maximum);
        var from = NormalizeGaugeValue(Math.Min(value, baseline), minimum, maximum);
        var to = NormalizeGaugeValue(Math.Max(value, baseline), minimum, maximum);
        return to > from ? (from, to) : null;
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

    /// <summary>
    /// Renders an image.
    /// </summary>
    private void RenderImage(Image<Rgba32> image, StreamDeckKeyInfo keyInfo, DisplayItemImage imageItem)
    {
        try
        {
            // Position + Size
            var position = imageItem.DisplayParameters.Position;
            var boundingSize = imageItem.DisplayParameters.Size ?? keyInfo.KeySize;

            var resizedImage = imageItem.Image.Clone(ctx => ctx.Resize(new ResizeOptions
            {
                Size = boundingSize,
                Mode = ResizeMode.Max,
                Position = AnchorPositionMode.Center,
                Sampler = KnownResamplers.Lanczos3
            }));

            // Rotation
            var rotatedImage = imageItem.DisplayParameters.Rotation == 0
                ? resizedImage
                : resizedImage.Clone(ctx => ctx.Rotate(imageItem.DisplayParameters.Rotation));
            // Calculate new position, as the rotated image may be larger than before rotation.
            var newPosition = new Point(
                position.X - (rotatedImage.Width - boundingSize.Width) / 2,
                position.Y - (rotatedImage.Height - boundingSize.Height) / 2);

            image.Mutate(ctx => ctx.DrawImage(rotatedImage, newPosition, imageItem.DisplayParameters.Transparency));
        }
        catch (Exception ex)
        {
            _logger.Error(ex, $"({_coords})   Error rendering image item \"{imageItem.DisplayName}\"");
        }
    }

    /// <summary>
    /// Renders a text display item to the image.
    /// </summary>
    private void RenderText(Image<Rgba32> image, StreamDeckKeyInfo keyInfo, DisplayItemText textItem)
    {
        if (string.IsNullOrWhiteSpace(textItem.Text)) return;

        try
        {
            RenderString(image, keyInfo, textItem, textItem.Font, textItem.Color, textItem.Text);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, $"({_coords})   Error rendering text item \"{textItem.DisplayName}\"");
        }
    }

    /// <summary>
    /// Renders a value display item to the image.
    /// </summary>
    private void RenderValue(Image<Rgba32> image, StreamDeckKeyInfo keyInfo, DisplayItemValue valueItem)
    {
        try
        {
            var value = _conditionEvaluator.Evaluate(valueItem.NCalcPropertyHolder, $"Value of \"{valueItem.DisplayName}\"");
            var format = _formatHelper.CompleteFormatString(valueItem.DisplayFormat);
            var formattedValue = string.Format(CultureInfo.CurrentCulture, format, value);
            RenderString(image, keyInfo, valueItem, valueItem.Font, valueItem.Color, formattedValue);
        }
        catch (FormatException ex)
        {
            _logger.Warn(
                $"({_coords})   Error formatting value for item \"{valueItem.DisplayName}\" with format \"{valueItem.DisplayFormat}\": {ex.Message}");
        }
        catch (Exception ex)
        {
            _logger.Error(ex, $"({_coords})   Error rendering value item \"{valueItem.DisplayName}\"");
        }
    }

    private void RenderString(Image<Rgba32> image, StreamDeckKeyInfo keyInfo,
        DisplayItem displayItem, Font font, Color color, string s)
    {
        // Scale font to the device key size
        var scaledFont = ScaleFont(font, keyInfo.KeySize);

        // Color + Transparency + Color Modifiers
        var colorWithAlpha = color.WithAlpha(displayItem.DisplayParameters.Transparency);
        foreach (var modifier in displayItem.Modifiers)
        {
            if (modifier is ModifierColor modifierColor && _conditionEvaluator.IsModifierActive(modifier))
            {
                colorWithAlpha = modifierColor.Color.WithAlpha(displayItem.DisplayParameters.Transparency);
            }
        }

        // Position + Size
        var position = displayItem.DisplayParameters.Position;
        var boundingSize = displayItem.DisplayParameters.Size ?? keyInfo.KeySize;
        var boundingRect = new RectangleF(position.X, position.Y, boundingSize.Width, boundingSize.Height);

        // Center point of the bounding rectangle
        var centerPoint = new PointF(boundingRect.X + boundingRect.Width / 2f,
            boundingRect.Y + boundingRect.Height / 2f);

        // Configure text options - set origin to the center point for proper rotation
        var textOptions = new RichTextOptions(scaledFont)
        {
            HorizontalAlignment = HorizontalAlignment.Center, // text box
            VerticalAlignment = VerticalAlignment.Center, // text box
            TextAlignment = TextAlignment.Center, // text alignment within the text box
            WrappingLength = boundingRect.Width,
            WordBreaking = WordBreaking.BreakAll,
            Origin = centerPoint
        };

        // Rotation
        var rotationRadians = displayItem.DisplayParameters.Rotation * (float)Math.PI / 180f;

        // Move the center point to origin, apply rotation, then move back to the original center point.
        var transform = Matrix3x2.CreateTranslation(-centerPoint) *
                        Matrix3x2.CreateRotation(rotationRadians) *
                        Matrix3x2.CreateTranslation(centerPoint);

        image.Mutate(ctx =>
        {
            ctx.SetDrawingTransform(transform);
            ctx.DrawText(textOptions, s, colorWithAlpha);
            //ctx.Draw(Color.LightGray, 2f, boundingRect); // Debug: Draw the bounding rectangle
            //ctx.Fill(Color.Red, new EllipsePolygon(centerPoint, 3f)); // Debug: Draw center point
            ctx.SetDrawingTransform(Matrix3x2.Identity);
        });
    }

    /// <summary>
    /// Scale the font size based on the key resolution. So we can use the same font size across different Stream Deck models.
    /// Base size is a standard Stream Deck with 72 x 72 pixels.
    /// </summary>
    private Font ScaleFont(Font font, Size keySize)
    {
        if (keySize.Height == _defaultKeyInfo.KeySize.Height) return font;

        var scaleFactor = (float)keySize.Height / _defaultKeyInfo.KeySize.Height;
        return new Font(font.Family, font.Size * scaleFactor, font.FontStyle());
    }

    /// <summary>
    /// Renders a small red warning triangle with an exclamation mark in the top-left corner.
    /// The size is relative to the image dimensions so it looks consistent across all Stream Deck models.
    /// </summary>
    private void RenderDisconnectedWarning(Image<Rgba32> image)
    {
        // Size: 22% of the shorter side, minimum 14px.
        var size = Math.Max(14, (int)(Math.Min(image.Width, image.Height) * 0.22f));
        const int margin = 3;

        // Equilateral triangle pointing up, anchored top-left.
        var x = margin;
        var y = margin;
        var top = new PointF(x + size / 2f, y);
        var bottomLeft = new PointF(x, y + size);
        var bottomRight = new PointF(x + size, y + size);

        var triangle = new Polygon(new LinearLineSegment(top, bottomLeft, bottomRight));
        var red = Color.FromRgb(220, 40, 40);

        image.Mutate(ctx =>
        {
            ctx.Fill(red, triangle);

            // Exclamation mark: a small filled rect for the stem and a dot below.
            var stemWidth = Math.Max(2, size / 8);
            var stemX = x + size / 2f - stemWidth / 2f;
            var stemTop = y + size * 0.25f;
            var stemHeight = size * 0.35f;
            var dotSize = Math.Max(2, stemWidth);
            var dotY = y + size * 0.72f;

            ctx.Fill(Color.White, new RectangularPolygon(stemX, stemTop, stemWidth, stemHeight));
            ctx.Fill(Color.White, new EllipsePolygon(x + size / 2f, dotY + dotSize / 2f, dotSize / 2f));
        });
    }
}
