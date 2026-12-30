// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using CommunityToolkit.Mvvm.ComponentModel;
using SixLabors.ImageSharp;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Model.Modifiers;
using StreamDeckSimHub.Plugin.PropertyLogic;

namespace StreamDeckSimHub.Plugin.Actions.GenericButton.Model;

public partial class DisplayItemLinearGauge : DisplayItem, IAcceptsModifierBlink
{
    public const string UiName = "Linear Gauge";
    public const string UiIcon = "DiLinearGaugeGray";

    public NCalcHolder Minimum { get; }
    public NCalcHolder Maximum { get; }
    public NCalcHolder Value { get; }

    [ObservableProperty] public partial Color Fill { get; set; } = Color.LimeGreen;
    [ObservableProperty] public partial bool UseGradient { get; set; }
    [ObservableProperty] public partial bool UseMiddleColor { get; set; }
    [ObservableProperty] public partial Color MiddleColor { get; set; } = Color.Yellow;
    [ObservableProperty] public partial Color EndColor { get; set; } = Color.Red;
    [ObservableProperty] public partial bool UseBackgroundColor { get; set; }
    [ObservableProperty] public partial Color BackgroundColor { get; set; } = Color.DimGray;
    [ObservableProperty] public partial bool FillFromZero { get; set; }
    [ObservableProperty] public partial int CornerRadius { get; set; }

    protected override string RawDisplayName => string.IsNullOrWhiteSpace(Name) ? UiName : Name;

    public DisplayItemLinearGauge(NCalcHolder minimum, NCalcHolder maximum, NCalcHolder value)
    {
        Minimum = minimum;
        Maximum = maximum;
        Value = value;

        foreach (var holder in new[] { minimum, maximum, value })
        {
            holder.PropertyChanged += (_, args) => OnPropertyChanged(args);
        }
    }

    public static DisplayItemLinearGauge Create(Size keySize)
    {
        var ncalcHandler = new NCalcHandler();
        var minimum = new NCalcHolder();
        var maximum = new NCalcHolder();
        var value = new NCalcHolder();
        ncalcHandler.UpdateNCalcHolder("0", minimum);
        ncalcHandler.UpdateNCalcHolder("100", maximum);
        ncalcHandler.UpdateNCalcHolder("75", value);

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
