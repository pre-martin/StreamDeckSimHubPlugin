// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Model;
using StreamDeckSimHub.Plugin.Actions.Model;

namespace StreamDeckSimHub.Plugin.ActionEditor.ViewModels;

/// <summary>
/// Common interface for the flat command list with different entries.
/// </summary>
public interface IFlatCommandItemsViewModel;

/// <summary>
/// ViewModel for StreamDeckAction (header in the command list)
/// </summary>
public class StreamDeckActionViewModel(StreamDeckAction action) : ObservableObject, IFlatCommandItemsViewModel
{
    public StreamDeckAction Action { get; } = action;

    public override string ToString() => Action.ToString();
}

/// <summary>
/// Base ViewModel for all CommandItems
/// </summary>
public abstract partial class CommandItemViewModel(
    CommandItem model,
    IViewModel parentViewModel,
    StreamDeckAction parentAction) : ItemViewModel(model, parentViewModel), IFlatCommandItemsViewModel
{
    public StreamDeckAction ParentAction { get; } = parentAction;

    /// <summary>AutoRepeat is only allowed for the same actions that allow long press</summary>
    public bool AutoRepeatAllowed => IsLongPressAllowed(ParentAction);

    [ObservableProperty]
    public partial bool AutoRepeat { get; set; } = model.AutoRepeat;

    partial void OnAutoRepeatChanged(bool value)
    {
        ((CommandItem)GetModel()).AutoRepeat = value;
    }

    /// <summary>Is a long press allowed for this action? Only KeyDown and DialDown allow long press.</summary>
    protected static bool IsLongPressAllowed(StreamDeckAction action)
    {
        // Long press is only allowed for KeyDown and DialDown.
        return action is StreamDeckAction.KeyDown or StreamDeckAction.DialDown;
    }
}

/// <summary>
/// ViewModel for CommandItemKeypress
/// </summary>
public partial class CommandItemKeypressViewModel(
    CommandItemKeypress model,
    IViewModel parentViewModel,
    StreamDeckAction parentAction) : CommandItemViewModel(model, parentViewModel, parentAction)
{
    public override ImageSource? Icon => ParentViewModel.ParentWindow.FindResource(CommandItemKeypress.UiIcon) as ImageSource;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private string _key = model.Key;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private bool _modifierCtrl = model.ModifierCtrl;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private bool _modifierAlt = model.ModifierAlt;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private bool _modifierShift = model.ModifierShift;

    partial void OnKeyChanged(string value)
    {
        model.Key = value;
    }

    partial void OnModifierCtrlChanged(bool value)
    {
        model.ModifierCtrl = value;
    }

    partial void OnModifierAltChanged(bool value)
    {
        model.ModifierAlt = value;
    }

    partial void OnModifierShiftChanged(bool value)
    {
        model.ModifierShift = value;
    }

    [ObservableProperty] private bool _longEnabled = IsLongPressAllowed(parentAction) && model.LongEnabled;

    public bool LongPressAllowed => IsLongPressAllowed(ParentAction);

    partial void OnLongEnabledChanged(bool value)
    {
        model.LongEnabled = value;
    }
}

/// <summary>
/// ViewModel for CommandItemSimHubControl
/// </summary>
public partial class CommandItemSimHubControlViewModel(
    CommandItemSimHubControl model,
    IViewModel parentViewModel,
    StreamDeckAction parentAction) : CommandItemViewModel(model, parentViewModel, parentAction)
{
    public override ImageSource? Icon =>
        ParentViewModel.ParentWindow.FindResource(CommandItemSimHubControl.UiIcon) as ImageSource;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))] // see CommandItemSimHubControl.RawDisplayName which uses Control
    private string _control = model.Control;

    partial void OnControlChanged(string value)
    {
        model.Control = value;
    }

    [ObservableProperty] private bool _longEnabled = IsLongPressAllowed(parentAction) && model.LongEnabled;

    public bool LongPressAllowed => IsLongPressAllowed(ParentAction);

    partial void OnLongEnabledChanged(bool value)
    {
        model.LongEnabled = value;
    }
}

/// <summary>
/// ViewModel for CommandItemSimHubRole
/// </summary>
public partial class CommandItemSimHubRoleViewModel(
    CommandItemSimHubRole model,
    IViewModel parentViewModel,
    StreamDeckAction parentAction)
    : CommandItemViewModel(model, parentViewModel, parentAction)
{
    public override ImageSource? Icon => ParentViewModel.ParentWindow.FindResource(CommandItemSimHubRole.UiIcon) as ImageSource;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))] // see CommandItemSimHubRole.RawDisplayName which uses Control
    private string _role = model.Role;

    partial void OnRoleChanged(string value)
    {
        model.Role = value;
    }

    [ObservableProperty] private bool _longEnabled = IsLongPressAllowed(parentAction) && model.LongEnabled;

    public bool LongPressAllowed => IsLongPressAllowed(ParentAction);

    partial void OnLongEnabledChanged(bool value)
    {
        model.LongEnabled = value;
    }

    public ObservableCollection<string> AvailableRoles { get; } = [];

    public void SetAvailableRoles(IEnumerable<string> roles)
    {
        // Save the current role value
        var currentRole = Role;

        AvailableRoles.Clear();
        foreach (var role in roles)
        {
            AvailableRoles.Add(role);
        }

        if (AvailableRoles.Contains(currentRole))
        {
            Role = currentRole;
        }
        else if (!string.IsNullOrEmpty(currentRole))
        {
            // Either SimHub is offline or SimHub has no roles configured.
            AvailableRoles.Add(currentRole);
            Role = currentRole;
        }
        else
        {
            Role = AvailableRoles[0];
        }
    }

    public ImageSource? ReloadRolesIcon => ParentViewModel.ParentWindow.FindResource("DiCached") as ImageSource;

    [RelayCommand]
    private async Task ReloadRoles()
    {
        try
        {
            await ParentViewModel.FetchControlMapperRoles();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not fetch Control Mapper roles from SimHub. Is SimHub running?\n{ex.Message}",
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
