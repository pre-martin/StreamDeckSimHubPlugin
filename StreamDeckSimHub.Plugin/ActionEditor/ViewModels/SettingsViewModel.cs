// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Model;
using StreamDeckSimHub.Plugin.Actions.Model;
using StreamDeckSimHub.Plugin.SimHub;
using StreamDeckSimHub.Plugin.SimHub.ShakeIt;
using StreamDeckSimHub.Plugin.Tools;
using StreamDeckSimHub.Plugin.Tools.AutoUpdate;

namespace StreamDeckSimHub.Plugin.ActionEditor.ViewModels;

public partial class SettingsViewModel : ObservableObject, IViewModel
{
    private readonly Settings _settings;
    private readonly SettingsConverter _settingsConverter;
    private readonly ImageManager _imageManager;
    private readonly ISimHubConnection _simHubConnection;
    private readonly ShakeItStructureFetcher _shakeItStructureFetcher;
    private List<string> _availableSimHubRoles = [ISimHubConnection.DefaultEmptyRole]; // same default value as used by wotever
    private IList<Profile> _shakeItBassProfiles = [];
    private IList<Profile> _shakeItMotorsProfiles = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NameForTitle))]
    private string _name;

    partial void OnNameChanged(string value)
    {
        _settings.Name = value;
    }

    public string NameForTitle => string.IsNullOrWhiteSpace(Name) ? "Generic Button Editor" : "Generic Button Editor: " + Name;

    public BlinkOverrideViewModel BlinkOverride { get; }

    [ObservableProperty] private bool _isSettingsOverlayVisible;

    [ObservableProperty] private string _version = "Version " + ClientVersion.Current;
    [ObservableProperty] private string _newVersion = string.Empty;
    [ObservableProperty] private Brush _newVersionBrush = Brushes.Transparent;

    /// List of DisplayItems (as ViewModels).
    public ObservableCollection<DisplayItemViewModel> DisplayItems { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedItem))]
    [NotifyPropertyChangedFor(nameof(IsAnyItemSelected))]
    private DisplayItemViewModel? _selectedDisplayItem;

    /// The Dictionary of StreamDeckKey to List of CommandItems (as ViewModels) as a flat list.
    public ObservableCollection<IFlatCommandItemsViewModel> FlatCommandItems { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedItem))]
    [NotifyPropertyChangedFor(nameof(IsAnyItemSelected))]
    private IFlatCommandItemsViewModel? _selectedFlatCommandItem;

    partial void OnSelectedFlatCommandItemChanged(IFlatCommandItemsViewModel? oldValue, IFlatCommandItemsViewModel? newValue)
    {
        CanAddCommandItem = newValue != null;
    }

    /// <summary>
    /// Returns the currently selected DisplayItem or CommandItem, or null if none is selected.
    /// </summary>
    public object? SelectedItem => (object?)SelectedDisplayItem ?? SelectedFlatCommandItem as CommandItemViewModel;

    /// <summary>
    /// True if any DisplayItem or CommandItem is selected.
    /// </summary>
    public bool IsAnyItemSelected => SelectedItem != null;

    partial void OnSelectedDisplayItemChanged(DisplayItemViewModel? value)
    {
        if (value != null) SelectedFlatCommandItem = null; // DisplayItem selected -> no CommandItem selected
    }

    partial void OnSelectedFlatCommandItemChanged(IFlatCommandItemsViewModel? value)
    {
        if (value != null) SelectedDisplayItem = null; // CommandItem selected -> no DisplayItem selected
    }

    public SettingsViewModel(Settings settings, SettingsConverter settingsConverter, ImageManager imageManager,
        ISimHubConnection simHubConnection, ShakeItStructureFetcher shakeItStructureFetcher, Window parentWindow)
    {
        _settings = settings;
        _settingsConverter = settingsConverter;
        _imageManager = imageManager;
        _simHubConnection = simHubConnection;
        _shakeItStructureFetcher = shakeItStructureFetcher;
        ParentWindow = parentWindow;
        _name = settings.Name;
        BlinkOverride = new BlinkOverrideViewModel(settings.BlinkOverride);

        DisplayItems = new ObservableCollection<DisplayItemViewModel>(settings.DisplayItems.Select(DisplayItemToViewModel));

        foreach (var kvp in _settings.CommandItems)
        {
            FlatCommandItems.Add(new StreamDeckActionViewModel(kvp.Key));
            foreach (var commandItem in kvp.Value)
            {
                FlatCommandItems.Add(CommandItemToViewModel(commandItem, kvp.Key));
            }
        }

        if (UpdateStatus.LatestVersionException != null)
        {
            NewVersion = $"Error checking for new version: {UpdateStatus.LatestVersionException.Message}";
        }
        else if (UpdateStatus.LatestVersion > ClientVersion.Release)
        {
            NewVersion = $"New version available: {UpdateStatus.LatestVersion}";
            NewVersionBrush = new SolidColorBrush(Color.FromRgb(170, 80, 80));
        }
        else
        {
            NewVersion = "You are using the latest version.";
            NewVersionBrush = new SolidColorBrush(Color.FromRgb(30, 120, 30));
        }

        DisplayItemTypes =
        [
            // @formatter:off
            new MenuItem { Header = DisplayItemBox.UiName, Icon = new Image { Source = ParentWindow.FindResource(DisplayItemBox.UiIcon) as ImageSource }, Command = AddDisplayItemCommand, CommandParameter = DisplayItemBox.UiName},
            new MenuItem { Header = DisplayItemImage.UiName, Icon = new Image { Source = ParentWindow.FindResource(DisplayItemImage.UiIcon) as ImageSource }, Command = AddDisplayItemCommand, CommandParameter = DisplayItemImage.UiName},
            new MenuItem { Header = DisplayItemText.UiName, Icon = new Image { Source = ParentWindow.FindResource(DisplayItemText.UiIcon) as ImageSource }, Command = AddDisplayItemCommand, CommandParameter = DisplayItemText.UiName},
            new MenuItem { Header = DisplayItemValue.UiName, Icon = new Image { Source = ParentWindow.FindResource(DisplayItemValue.UiIcon) as ImageSource }, Command = AddDisplayItemCommand, CommandParameter = DisplayItemValue.UiName},
            new MenuItem { Header = DisplayItemLinearGauge.UiName, Icon = new Image { Source = ParentWindow.FindResource(DisplayItemLinearGauge.UiIcon) as ImageSource }, Command = AddDisplayItemCommand, CommandParameter = DisplayItemLinearGauge.UiName},
            new MenuItem { Header = DisplayItemArcGauge.UiName, Icon = new Image { Source = ParentWindow.FindResource(DisplayItemArcGauge.UiIcon) as ImageSource }, Command = AddDisplayItemCommand, CommandParameter = DisplayItemArcGauge.UiName}
            // @formatter:on
        ];
        CommandItemTypes =
        [
            // @formatter:off
            new MenuItem { Header = CommandItemKeypress.UiName, Icon = new Image { Source = ParentWindow.FindResource(CommandItemKeypress.UiIcon) as ImageSource }, Command = AddCommandItemCommand, CommandParameter = CommandItemKeypress.UiName},
            new MenuItem { Header = CommandItemSimHubControl.UiName, Icon = new Image { Source = ParentWindow.FindResource(CommandItemSimHubControl.UiIcon) as ImageSource }, Command = AddCommandItemCommand, CommandParameter = CommandItemSimHubControl.UiName},
            new MenuItem { Header = CommandItemSimHubRole.UiName, Icon = new Image { Source = ParentWindow.FindResource(CommandItemSimHubRole.UiIcon) as ImageSource }, Command = AddCommandItemCommand, CommandParameter = CommandItemSimHubRole.UiName}
            // @formatter:on
        ];
    }

    #region IViewModel

    public Window ParentWindow { get; }

    public async Task FetchControlMapperRoles()
    {
        _availableSimHubRoles = await _simHubConnection.FetchControlMapperRoles();
        foreach (var commandItemViewModel in FlatCommandItems)
        {
            if (commandItemViewModel is CommandItemSimHubRoleViewModel roleVm)
            {
                roleVm.SetAvailableRoles(_availableSimHubRoles);
            }
        }
    }

    public async Task<IList<Profile>> FetchShakeItBassProfiles()
    {
        _shakeItBassProfiles = await _shakeItStructureFetcher.FetchBassStructure();
        return _shakeItBassProfiles;
    }

    public async Task<IList<Profile>> FetchShakeItMotorsProfiles()
    {
        _shakeItMotorsProfiles = await _shakeItStructureFetcher.FetchMotorsStructure();
        return _shakeItMotorsProfiles;
    }

    #endregion

    #region AddDisplayItem

    /// List of available display item types
    public ObservableCollection<MenuItem> DisplayItemTypes { get; }

    [RelayCommand]
    private void AddDisplayItem(string type)
    {
        switch (type)
        {
            case DisplayItemBox.UiName:
                AddDisplayItem(DisplayItemBox.Create());
                break;
            case DisplayItemImage.UiName:
                AddDisplayItem(DisplayItemImage.Create());
                break;
            case DisplayItemText.UiName:
                AddDisplayItem(DisplayItemText.Create());
                break;
            case DisplayItemValue.UiName:
                AddDisplayItem(DisplayItemValue.Create());
                break;
            case DisplayItemLinearGauge.UiName:
                AddDisplayItem(DisplayItemLinearGauge.Create(_settings.KeySize));
                break;
            case DisplayItemArcGauge.UiName:
                AddDisplayItem(DisplayItemArcGauge.Create(_settings.KeySize));
                break;
        }
    }

    private void AddDisplayItem(DisplayItem displayItem)
    {
        _settings.DisplayItems.Add(displayItem);
        var vm = DisplayItemToViewModel(displayItem);
        DisplayItems.Add(vm);
        SelectedDisplayItem = vm;
    }

    private DisplayItemViewModel DisplayItemToViewModel(DisplayItem displayItem)
    {
        return displayItem switch
        {
            DisplayItemBox box => new DisplayItemBoxViewModel(box, this),
            DisplayItemImage img => new DisplayItemImageViewModel(img, _imageManager, this),
            DisplayItemText txt => new DisplayItemTextViewModel(txt, this),
            DisplayItemValue val => new DisplayItemValueViewModel(val, this),
            DisplayItemLinearGauge gauge => new DisplayItemLinearGaugeViewModel(gauge, this),
            DisplayItemArcGauge gauge => new DisplayItemArcGaugeViewModel(gauge, this),
            _ => throw new InvalidOperationException($"Unknown DisplayItem type: {displayItem.GetType().FullName}")
        };
    }

    #endregion

    #region AddCommandItem

    /// List of available command item types
    public ObservableCollection<MenuItem> CommandItemTypes { get; }

    [ObservableProperty] private bool _canAddCommandItem;

    [RelayCommand]
    private void AddCommandItem(string type)
    {
        switch (type)
        {
            case CommandItemKeypress.UiName:
                AddCommandItem(CommandItemKeypress.Create());
                break;
            case CommandItemSimHubControl.UiName:
                AddCommandItem(CommandItemSimHubControl.Create());
                break;
            case CommandItemSimHubRole.UiName:
                AddCommandItem(CommandItemSimHubRole.Create());
                break;
        }
    }

    private void AddCommandItem(CommandItem newItem)
    {
        // Determine the action of the currently selected list item
        var action = SelectedFlatCommandItem switch
        {
            StreamDeckActionViewModel actionVm => actionVm.Action,
            CommandItemViewModel itemVm => itemVm.ParentAction,
            _ => throw new InvalidOperationException("Invalid command list item selected.")
        };

        _settings.CommandItems[action].Add(newItem);

        // Find the action in the flat list...
        var actionElement =
            FlatCommandItems.First(item => item is StreamDeckActionViewModel actionVm && actionVm.Action == action);
        // ... and skip all CommandItems - until we reach the next action element or the end. We have to insert right before.
        var index = FlatCommandItems.IndexOf(actionElement) + 1;
        while (index < FlatCommandItems.Count && FlatCommandItems[index] is CommandItemViewModel)
        {
            index++;
        }

        var vm = CommandItemToViewModel(newItem, action);
        FlatCommandItems.Insert(index, vm);
        SelectedFlatCommandItem = vm;
    }

    private CommandItemViewModel CommandItemToViewModel(CommandItem commandItem, StreamDeckAction action)
    {
        switch (commandItem)
        {
            case CommandItemKeypress keypress:
                return new CommandItemKeypressViewModel(keypress, this, action);
            case CommandItemSimHubControl control:
                return new CommandItemSimHubControlViewModel(control, this, action);
            case CommandItemSimHubRole role:
                var roleVm = new CommandItemSimHubRoleViewModel(role, this, action);
                roleVm.SetAvailableRoles(_availableSimHubRoles);
                return roleVm;
            default:
                throw new InvalidOperationException($"Unknown CommandItem type:  {commandItem.GetType().FullName}");
        }
    }

    #endregion

    #region RemoveItem

    [RelayCommand]
    private void CloneDisplayItem(DisplayItemViewModel item)
    {
        var displayItem = (DisplayItem)item.GetModel();
        var clone = _settingsConverter.CloneDisplayItem(displayItem, StreamDeckKeyInfoBuilder.DefaultKeyInfo);
        clone.Name = !string.IsNullOrWhiteSpace(item.Name) ? item.Name + " (copy)" : item.DisplayName + " (copy)";

        var modelIndex = _settings.DisplayItems.IndexOf(displayItem);
        if (modelIndex < 0)
        {
            _settings.DisplayItems.Add(clone);
            var appendedVm = DisplayItemToViewModel(clone);
            DisplayItems.Add(appendedVm);
            SelectedDisplayItem = appendedVm;
            return;
        }

        _settings.DisplayItems.Insert(modelIndex + 1, clone);
        var vm = DisplayItemToViewModel(clone);

        var vmIndex = DisplayItems.IndexOf(item);
        DisplayItems.Insert(vmIndex + 1, vm);
        SelectedDisplayItem = vm;
    }

    [RelayCommand]
    private void CloneCommandItem(CommandItemViewModel commandItemViewModel)
    {
        var commandItem = (CommandItem)commandItemViewModel.GetModel();
        var action = commandItemViewModel.ParentAction;
        var clone = _settingsConverter.CloneCommandItem(commandItem);
        clone.Name = !string.IsNullOrWhiteSpace(commandItem.Name) ? commandItem.Name + " (copy)" : commandItem.DisplayName + " (copy)";

        var modelList = _settings.CommandItems[action];
        var modelIndex = modelList.IndexOf(commandItem);
        if (modelIndex < 0)
        {
            modelList.Add(clone);
        }
        else
        {
            modelList.Insert(modelIndex + 1, clone);
        }

        var vm = CommandItemToViewModel(clone, action);
        var vmIndex = FlatCommandItems.IndexOf(commandItemViewModel);
        FlatCommandItems.Insert(vmIndex + 1, vm);
        SelectedFlatCommandItem = vm;
    }

    public void RemoveDisplayItem(DisplayItemViewModel item)
    {
        // Remove from the underlying model
        var displayItem = (DisplayItem)item.GetModel();
        _settings.DisplayItems.Remove(displayItem);

        // Remove from the ViewModel collection
        DisplayItems.Remove(item);

        // Clear selection if this was the selected item
        if (SelectedDisplayItem == item)
        {
            SelectedDisplayItem = null;
        }
    }

    public void RemoveCommandItem(CommandItemViewModel commandItemViewModel)
    {
        // Remove from the underlying model
        var commandItem = (CommandItem)commandItemViewModel.GetModel();
        var action = commandItemViewModel.ParentAction;
        _settings.CommandItems[action].Remove(commandItem);

        // Remove from the ViewModel collection
        FlatCommandItems.Remove(commandItemViewModel);

        // Clear selection if this was the selected item
        if (SelectedFlatCommandItem == commandItemViewModel)
        {
            SelectedFlatCommandItem = null;
        }
    }

    #endregion

    #region DragDrop

    /// <summary>
    /// Updates the underlying model when DisplayItems are reordered
    /// </summary>
    public void UpdateDisplayItemsOrder()
    {
        // Update the underlying model's DisplayItems list to match the order in the ViewModel
        // We'll create a new list with the same items but in the new order
        var newList = new List<DisplayItem>();
        foreach (var displayItemVm in DisplayItems)
        {
            if (displayItemVm.GetModel() is DisplayItem model)
            {
                newList.Add(model);
            }
        }

        // Clear and repopulate the original list to maintain the reference
        _settings.DisplayItems.Clear();
        foreach (var item in newList)
        {
            _settings.DisplayItems.Add(item);
        }
    }

    /// <summary>
    /// Moves a CommandItem and updates the model to match the order of the destination group.
    /// </summary>
    public void MoveCommandItem(CommandItemViewModel itemToMove, IFlatCommandItemsViewModel target, int sourceIndex, int destinationIndex)
    {
        var targetAction = target switch
        {
            StreamDeckActionViewModel header => header.Action,
            CommandItemViewModel command => command.ParentAction,
            _ => throw new ArgumentException("Invalid command drop target.", nameof(target))
        };

        FlatCommandItems.Move(sourceIndex, destinationIndex);
        if (itemToMove.ParentAction != targetAction)
        {
            // The item was moved to a different action group. Update the underlying model accordingly.
            var commandItem = (CommandItem)itemToMove.GetModel();
            var movedItem = CommandItemToViewModel(commandItem, targetAction);
            _settings.CommandItems[itemToMove.ParentAction].Remove(commandItem);
            FlatCommandItems[destinationIndex] = movedItem;
            SelectedFlatCommandItem = movedItem;
        }

        // Find all CommandItemViewModel instances for this action in the FlatCommandItems collection
        var commandItemVms = FlatCommandItems
            .OfType<CommandItemViewModel>()
            .Where(vm => vm.ParentAction == targetAction)
            .ToList();

        // Create a new list with the items in the new order
        List<CommandItem> newList = commandItemVms
            .Select(vm => vm.GetModel() as CommandItem)
            .Where(item => item != null)
            .ToList()!;

        // Update the list in the dictionary (maintaining the reference)
        var existingList = _settings.CommandItems[targetAction];
        existingList.Clear();
        foreach (var item in newList)
        {
            existingList.Add(item);
        }
    }

    #endregion
}
