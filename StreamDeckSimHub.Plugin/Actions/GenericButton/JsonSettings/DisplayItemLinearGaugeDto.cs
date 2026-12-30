// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using StreamDeckSimHub.Plugin.PropertyLogic;

namespace StreamDeckSimHub.Plugin.Actions.GenericButton.JsonSettings;

public class DisplayItemLinearGaugeDto : DisplayItemDto
{
    public string Minimum { get; set; } = "0";
    public string Maximum { get; set; } = "100";
    public string Value { get; set; } = "75";
    public Dictionary<string, List<ShakeItEntry>> MinimumShakeItDictionary { get; set; } = [];
    public Dictionary<string, List<ShakeItEntry>> MaximumShakeItDictionary { get; set; } = [];
    public Dictionary<string, List<ShakeItEntry>> ValueShakeItDictionary { get; set; } = [];

    public string Fill { get; set; } = string.Empty;
    public bool UseGradient { get; set; }
    public bool UseMiddleColor { get; set; }
    public string MiddleColor { get; set; } = string.Empty;
    public string EndColor { get; set; } = string.Empty;
    public bool UseBackgroundColor { get; set; }
    public string BackgroundColor { get; set; } = string.Empty;
    public bool FillFromZero { get; set; }
    public int CornerRadius { get; set; }
}
