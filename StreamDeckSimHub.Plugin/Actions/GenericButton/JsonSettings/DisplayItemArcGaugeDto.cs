// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

namespace StreamDeckSimHub.Plugin.Actions.GenericButton.JsonSettings;

public class DisplayItemArcGaugeDto : DisplayItemGaugeDto
{
    public double StartAngle { get; set; } = -135;
    public double EndAngle { get; set; } = 135;
    public int Thickness { get; set; } = 7;
    public bool RoundEnds { get; set; } = true;
}
