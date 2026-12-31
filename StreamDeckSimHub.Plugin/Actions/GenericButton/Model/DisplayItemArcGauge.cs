// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using CommunityToolkit.Mvvm.ComponentModel;
using SixLabors.ImageSharp;
using StreamDeckSimHub.Plugin.PropertyLogic;

namespace StreamDeckSimHub.Plugin.Actions.GenericButton.Model;

public partial class DisplayItemArcGauge(NCalcHolder minimum, NCalcHolder maximum, NCalcHolder value)
    : DisplayItemGauge(minimum, maximum, value)
{
    public const string UiName = "Arc Gauge";
    public const string UiIcon = "DiArcGaugeGray";

    [ObservableProperty] public partial double StartAngle { get; set; } = -135;
    [ObservableProperty] public partial double EndAngle { get; set; } = 135;
    [ObservableProperty] public partial int Thickness { get; set; } = 7;
    [ObservableProperty] public partial bool RoundEnds { get; set; } = true;

    protected override string RawDisplayName => string.IsNullOrWhiteSpace(Name) ? UiName : Name;

    public static DisplayItemArcGauge Create(Size keySize)
    {
        var (minimum, maximum, value) = CreateDefaultExpressions();
        var diameter = Math.Max(1, (int)(Math.Min(keySize.Width, keySize.Height) * 0.90f));
        return new DisplayItemArcGauge(minimum, maximum, value)
        {
            DisplayParameters = new DisplayParameters
            {
                Position = new Point((keySize.Width - diameter) / 2, (keySize.Height - diameter) / 2),
                Size = new Size(diameter, diameter)
            },
            Thickness = Math.Max(1, diameter / 9)
        };
    }

    partial void OnThicknessChanged(int value)
    {
        Thickness = Math.Max(1, value);
    }

    public override Task Accept(IDisplayItemVisitor displayItemVisitor, IVisitorArgs? args = null)
    {
        return displayItemVisitor.Visit(this, args);
    }
}
