// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using System.Globalization;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Model;

namespace StreamDeckSimHub.Plugin.ActionEditor.ViewModels;

public partial class DisplayItemArcGaugeViewModel(DisplayItemArcGauge model, IViewModel parentViewModel)
    : DisplayItemGaugeViewModel(model, parentViewModel)
{
    public override ImageSource? Icon => ParentViewModel.ParentWindow.FindResource(DisplayItemArcGauge.UiIcon) as ImageSource;

    [ObservableProperty] public partial string StartAngleText { get; set; } = model.StartAngle.ToString(CultureInfo.CurrentCulture);
    [ObservableProperty] public partial string EndAngleText { get; set; } = model.EndAngle.ToString(CultureInfo.CurrentCulture);
    [ObservableProperty] public partial string ThicknessText { get; set; } = model.Thickness.ToString(CultureInfo.CurrentCulture);
    [ObservableProperty] public partial bool RoundEnds { get; set; } = model.RoundEnds;

    partial void OnStartAngleTextChanged(string value)
    {
        if (TryParseAngle(value, out var angle)) model.StartAngle = angle;
    }

    partial void OnEndAngleTextChanged(string value)
    {
        if (TryParseAngle(value, out var angle)) model.EndAngle = angle;
    }

    partial void OnThicknessTextChanged(string value)
    {
        if (TryParseThickness(value, out var thickness)) model.Thickness = thickness;
    }

    partial void OnRoundEndsChanged(bool value) => model.RoundEnds = value;

    protected override string ValidateColumn(string columnName)
    {
        return columnName switch
        {
            nameof(StartAngleText) when !TryParseAngle(StartAngleText, out _) => "Enter a finite start angle in degrees.",
            nameof(EndAngleText) when !TryParseAngle(EndAngleText, out _) => "Enter a finite end angle in degrees.",
            nameof(ThicknessText) when !TryParseThickness(ThicknessText, out _) => "Enter a positive integer thickness.",
            _ => base.ValidateColumn(columnName)
        };
    }

    private static bool TryParseAngle(string text, out double angle)
    {
        return double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out angle) && double.IsFinite(angle);
    }

    private static bool TryParseThickness(string text, out int thickness)
    {
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out thickness) && thickness > 0;
    }
}
