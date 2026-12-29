// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using System.ComponentModel;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Model;
using StreamDeckSimHub.Plugin.Actions.Model;
using StreamDeckSimHub.Plugin.PropertyLogic;
using StreamDeckSimHub.Plugin.Tools;

namespace StreamDeckSimHub.PluginTests.Actions.GenericButton.Model;

public class SettingsChangedTests
{
    private readonly NCalcHandler _ncalcHandler = new();

    [Test]
    public void AddDisplayItem_MustFireEvent()
    {
        var settings = new Settings { KeySize = StreamDeckKeyInfoBuilder.DefaultKeyInfo.KeySize };
        PropertyChangedEventArgs? lastArgs = null;
        settings.SettingsChanged += (_, args) => lastArgs = args;

        // Add new DisplayItem
        settings.DisplayItems.Add(DisplayItemText.Create());
        Assert.That(lastArgs, Is.Not.Null);
        Assert.That(lastArgs.PropertyName, Is.EqualTo(nameof(settings.DisplayItems)));
    }

    [Test]
    public void ModifyDisplayItem_Condition_MustFireEvent()
    {
        var settings = new Settings { KeySize = StreamDeckKeyInfoBuilder.DefaultKeyInfo.KeySize };
        // Add new DisplayItem
        settings.DisplayItems.Add(DisplayItemText.Create());

        PropertyChangedEventArgs? lastArgs = null;
        settings.SettingsChanged += (_, args) => lastArgs = args;

        // Add a condition just as the viewmodel would do (see ItemViewModel.cs#OnConditionStringChanged)
        _ncalcHandler.UpdateNCalcHolder("1 > 0", settings.DisplayItems[0].NCalcConditionHolder);
        Assert.That(lastArgs, Is.Not.Null);
    }

    [Test]
    public void ModifyTextItem_Value_MustFireEvent()
    {
        var settings = new Settings { KeySize = StreamDeckKeyInfoBuilder.DefaultKeyInfo.KeySize };
        // Add new DisplayItem
        settings.DisplayItems.Add(DisplayItemValue.Create());

        PropertyChangedEventArgs? lastArgs = null;
        settings.SettingsChanged += (_, args) => lastArgs = args;

        // Add a condition just as the viewmodel would do (see DisplayItemValeViewModel.cs#OnPropertyStringChanged)
        _ncalcHandler.UpdateNCalcHolder("1", ((DisplayItemValue)settings.DisplayItems[0]).NCalcPropertyHolder);
        Assert.That(lastArgs, Is.Not.Null);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TestReorderedOrMovedCommandItemRaisesOneChangeEvent(bool reorderWithinGroup)
    {
        var settings = new Settings { KeySize = StreamDeckKeyInfoBuilder.DefaultKeyInfo.KeySize };
        var command = CommandItemKeypress.Create();
        settings.CommandItems[StreamDeckAction.KeyDown].Add(command);
        if (reorderWithinGroup)
        {
            settings.CommandItems[StreamDeckAction.KeyDown].Clear();
            settings.CommandItems[StreamDeckAction.KeyDown].Add(command);
        }
        else
        {
            settings.CommandItems[StreamDeckAction.KeyDown].Remove(command);
            settings.CommandItems[StreamDeckAction.DialDown].Add(command);
        }

        var propertyChanges = 0;
        settings.SettingsChanged += (sender, args) =>
        {
            if (ReferenceEquals(sender, command) && args.PropertyName == nameof(command.Name)) propertyChanges++;
        };

        command.Name = "Renamed command";

        Assert.That(propertyChanges, Is.EqualTo(1));
    }
}
