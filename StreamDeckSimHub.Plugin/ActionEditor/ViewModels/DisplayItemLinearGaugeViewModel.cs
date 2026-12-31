// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using System.Globalization;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Model;

namespace StreamDeckSimHub.Plugin.ActionEditor.ViewModels;

public partial class DisplayItemLinearGaugeViewModel(DisplayItemLinearGauge model, IViewModel parentViewModel)
    : DisplayItemGaugeViewModel(model, parentViewModel)
{
    public override ImageSource? Icon => ParentViewModel.ParentWindow.FindResource(DisplayItemLinearGauge.UiIcon) as ImageSource;

    [ObservableProperty] public partial string CornerRadiusText { get; set; } = model.CornerRadius.ToString(CultureInfo.InvariantCulture);

    partial void OnCornerRadiusTextChanged(string value)
    {
        if (TryParseCornerRadius(value, out var radius)) model.CornerRadius = radius;
    }

    protected override string ValidateColumn(string columnName)
    {
        return columnName == nameof(CornerRadiusText) && !TryParseCornerRadius(CornerRadiusText, out _)
            ? "Enter an integer corner radius greater than or equal to 0."
            : base.ValidateColumn(columnName);
    }

    private static bool TryParseCornerRadius(string text, out int radius)
    {
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out radius) && radius >= 0;
    }
}
