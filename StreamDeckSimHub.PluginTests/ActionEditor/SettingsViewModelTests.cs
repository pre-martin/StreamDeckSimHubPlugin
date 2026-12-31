// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using System.IO.Abstractions.TestingHelpers;
using System.Windows;
using System.Windows.Media;
using Microsoft.Extensions.Options;
using StreamDeckSimHub.Plugin.ActionEditor.ViewModels;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Model;
using StreamDeckSimHub.Plugin.Actions.Model;
using StreamDeckSimHub.Plugin.PropertyLogic;
using StreamDeckSimHub.Plugin.SimHub;
using StreamDeckSimHub.Plugin.Tools;

namespace StreamDeckSimHub.PluginTests.ActionEditor;

[Apartment(ApartmentState.STA)]
public class SettingsViewModelTests
{
    [TestCase(1, 5, 5, StreamDeckAction.DialDown, 0)] // Onto a populated group header below.
    [TestCase(6, 3, 4, StreamDeckAction.DialLeft, 0)] // Onto an empty group header above.
    [TestCase(1, 6, 6, StreamDeckAction.DialDown, 1)] // After a command in the destination group.
    [TestCase(6, 2, 2, StreamDeckAction.KeyDown, 1)] // Before a command in the destination group.
    [TestCase(1, 2, 2, StreamDeckAction.KeyDown, 1)] // Reorder within the same group.
    public void TestMoveCommandItem(int sourceIndex, int targetIndex, int destinationIndex, StreamDeckAction targetAction,
        int destinationModelIndex)
    {
        var keyInfo = StreamDeckKeyInfoBuilder.DefaultKeyInfo;
        var settings = new Settings { KeySize = keyInfo.KeySize };
        settings.CommandItems[StreamDeckAction.KeyDown].Add(new CommandItemKeypress { Name = "A", LongEnabled = true, AutoRepeat = true });
        settings.CommandItems[StreamDeckAction.KeyDown].Add(new CommandItemKeypress { Name = "B" });
        settings.CommandItems[StreamDeckAction.DialDown].Add(new CommandItemKeypress { Name = "C", LongEnabled = true, AutoRepeat = true });
        settings.CommandItems[StreamDeckAction.DialDown].Add(new CommandItemKeypress { Name = "D" });

        var imageManager = new ImageManager(new MockFileSystem(), Mock.Of<ImageUtils>());
        var converter = new SettingsConverter(imageManager, new NCalcHandler());
        var window = new Window();
        try
        {
            foreach (var iconKey in new[]
                     {
                         DisplayItemBox.UiIcon, DisplayItemImage.UiIcon, DisplayItemText.UiIcon, DisplayItemValue.UiIcon,
                         DisplayItemLinearGauge.UiIcon, DisplayItemArcGauge.UiIcon,
                         CommandItemKeypress.UiIcon, CommandItemSimHubControl.UiIcon, CommandItemSimHubRole.UiIcon
                     })
            {
                window.Resources[iconKey] = new DrawingImage();
            }

            var editor = new SettingsViewModel(settings, converter, imageManager, Mock.Of<ISimHubConnection>(),
                new ShakeItStructureFetcher(Options.Create(new ConnectionSettings())), window);
            var sourceItem = (CommandItemKeypressViewModel)editor.FlatCommandItems[sourceIndex];
            var command = (CommandItemKeypress)sourceItem.GetModel();

            editor.MoveCommandItem(sourceItem, editor.FlatCommandItems[targetIndex], sourceIndex, destinationIndex);

            var movedItem = (CommandItemKeypressViewModel)editor.FlatCommandItems[destinationIndex];
            var supportsPressOptions = targetAction is StreamDeckAction.KeyDown or StreamDeckAction.DialDown;
            var restored = converter.SettingsToModel(converter.SettingsToDto(settings), keyInfo);
            var restoredCommand = (CommandItemKeypress)restored.CommandItems[targetAction][destinationModelIndex];

            Assert.Multiple(() =>
            {
                Assert.That(settings.CommandItems.Values.Sum(group => group.Count), Is.EqualTo(4));
                Assert.That(settings.CommandItems[targetAction][destinationModelIndex], Is.SameAs(command));
                Assert.That(movedItem.GetModel(), Is.SameAs(command));
                Assert.That(movedItem.ParentAction, Is.EqualTo(targetAction));
                Assert.That(movedItem.LongPressAllowed, Is.EqualTo(supportsPressOptions));
                Assert.That(movedItem.AutoRepeatAllowed, Is.EqualTo(supportsPressOptions));
                Assert.That(restoredCommand.Name, Is.EqualTo(command.Name));
                Assert.That(restoredCommand.LongEnabled, Is.True);
                Assert.That(restoredCommand.AutoRepeat, Is.True);
                if (sourceItem.ParentAction != targetAction)
                {
                    Assert.That(editor.SelectedFlatCommandItem, Is.SameAs(movedItem));
                }
            });
        }
        finally
        {
            window.Close();
        }
    }
}
