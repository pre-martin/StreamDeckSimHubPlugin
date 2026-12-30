// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using CommunityToolkit.Mvvm.ComponentModel;
using SixLabors.ImageSharp;
using StreamDeckSimHub.Plugin.PropertyLogic;

namespace StreamDeckSimHub.Plugin.Actions.GenericButton.Model;

public partial class DisplayItemLinearGauge(NCalcHolder minimum, NCalcHolder maximum, NCalcHolder value)
    : DisplayItemGauge(minimum, maximum, value)
{
    public const string UiName = "Linear Gauge";
    public const string UiIcon = "DiLinearGaugeGray";

    [ObservableProperty] public partial int CornerRadius { get; set; }

    protected override string RawDisplayName => string.IsNullOrWhiteSpace(Name) ? UiName : Name;

    public static DisplayItemLinearGauge Create(Size keySize)
    {
        var (minimum, maximum, value) = CreateDefaultExpressions();

        var width = Math.Max(1, (int)(keySize.Width * 0.90f));
        var height = Math.Max(1, keySize.Height / 6);
        return new DisplayItemLinearGauge(minimum, maximum, value)
        {
            DisplayParameters = new DisplayParameters
            {
                Position = new Point((keySize.Width - width) / 2, (keySize.Height - height) / 2),
                Size = new Size(width, height)
            },
            CornerRadius = height / 4
        };
    }

    partial void OnCornerRadiusChanged(int value)
    {
        CornerRadius = Math.Max(0, value);
    }

    public override Task Accept(IDisplayItemVisitor displayItemVisitor, IVisitorArgs? args = null)
    {
        return displayItemVisitor.Visit(this, args);
    }
}
