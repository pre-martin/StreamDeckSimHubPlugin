// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using System.Globalization;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using StreamDeckSimHub.Plugin.ActionEditor.Tools;
using StreamDeckSimHub.Plugin.ActionEditor.Views.Controls;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Model;
using StreamDeckSimHub.Plugin.PropertyLogic;
using Color = SixLabors.ImageSharp.Color;

namespace StreamDeckSimHub.Plugin.ActionEditor.ViewModels;

public partial class DisplayItemLinearGaugeViewModel : DisplayItemViewModel
{
    private readonly DisplayItemLinearGauge _model;

    public override ImageSource? Icon => ParentViewModel.ParentWindow.FindResource(DisplayItemLinearGauge.UiIcon) as ImageSource;

    public ExpressionControlViewModel MinimumExpression { get; }
    public ExpressionControlViewModel MaximumExpression { get; }
    public ExpressionControlViewModel ValueExpression { get; }
    public IColorSelectable Fill { get; }
    public IColorSelectable MiddleColor { get; }
    public IColorSelectable EndColor { get; }
    public IColorSelectable BackgroundColor { get; }

    [ObservableProperty] public partial bool UseGradient { get; set; }
    [ObservableProperty] public partial bool UseMiddleColor { get; set; }
    [ObservableProperty] public partial bool UseBackgroundColor { get; set; }
    [ObservableProperty] public partial bool FillFromZero { get; set; }
    [ObservableProperty] public partial string CornerRadiusText { get; set; }

    public DisplayItemLinearGaugeViewModel(DisplayItemLinearGauge model, IViewModel parentViewModel) : base(model, parentViewModel)
    {
        _model = model;
        MinimumExpression = CreateExpressionEditor(model.Minimum, "Gauge Min:", null);
        MaximumExpression = CreateExpressionEditor(model.Maximum, "Gauge Max:", null);
        ValueExpression = CreateExpressionEditor(model.Value, "Value:", null);
        Fill = new GaugeColorViewModel(model.Fill, color => model.Fill = color);
        MiddleColor = new GaugeColorViewModel(model.MiddleColor, color => model.MiddleColor = color);
        EndColor = new GaugeColorViewModel(model.EndColor, color => model.EndColor = color);
        BackgroundColor = new GaugeColorViewModel(model.BackgroundColor, color => model.BackgroundColor = color);
        UseGradient = model.UseGradient;
        UseMiddleColor = model.UseMiddleColor;
        UseBackgroundColor = model.UseBackgroundColor;
        FillFromZero = model.FillFromZero;
        CornerRadiusText = model.CornerRadius.ToString(CultureInfo.InvariantCulture);
    }

    partial void OnUseGradientChanged(bool value) => _model.UseGradient = value;
    partial void OnUseMiddleColorChanged(bool value) => _model.UseMiddleColor = value;
    partial void OnUseBackgroundColorChanged(bool value) => _model.UseBackgroundColor = value;
    partial void OnFillFromZeroChanged(bool value) => _model.FillFromZero = value;

    partial void OnCornerRadiusTextChanged(string value)
    {
        if (TryParseCornerRadius(value, out var radius)) _model.CornerRadius = radius;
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

    private ExpressionControlViewModel CreateExpressionEditor(NCalcHolder holder, string label, string? example)
    {
        return new ExpressionControlViewModel(holder)
        {
            ExpressionLabel = label,
            ExpressionToolTip = "Enter a NCalc expression that returns a number.",
            Example = example,
            FetchShakeItProfilesCallback = FetchShakeItProfilesCallback
        };
    }

    private partial class GaugeColorViewModel(Color color, Action<Color> setColor) : ObservableObject, IColorSelectable
    {
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ColorHex), nameof(ColorAsWpf))]
        private Color _imageSharpColor = color;

        public string ColorHex => $"#{ImageSharpColor.ToHexWithoutAlpha()}";
        public System.Windows.Media.Color ColorAsWpf => ImageSharpColor.ToWpfColor();

        partial void OnImageSharpColorChanged(Color value) => setColor(value);
    }
}
