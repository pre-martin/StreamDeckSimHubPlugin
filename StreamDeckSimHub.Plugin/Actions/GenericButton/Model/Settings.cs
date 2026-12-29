// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using SixLabors.ImageSharp;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Model.Modifiers;
using StreamDeckSimHub.Plugin.Actions.Model;

namespace StreamDeckSimHub.Plugin.Actions.GenericButton.Model;

/// <summary>
/// Model for the <c>GenericButton</c>.
/// </summary>
public partial class Settings : ObservableObject
{
    public static readonly Size NewActionKeySize = new(0, 0);

    [ObservableProperty] private string _name = string.Empty;

    /// <summary>
    /// Information about the key size on which these elements are used.
    /// </summary>
    public required Size KeySize { get; set; } = NewActionKeySize;

    /// <summary>
    /// List of elements that should be displayed.
    /// </summary>
    public ObservableCollection<DisplayItem> DisplayItems { get; } = [];

    [ObservableProperty] private BlinkOverride _blinkOverride = new();

    /// <summary>
    /// Contains the list of actions for each possible Stream Deck action.
    /// </summary>
    public SortedDictionary<StreamDeckAction, ObservableCollection<CommandItem>> CommandItems { get; } = new();

    public event PropertyChangedEventHandler? SettingsChanged;

    public Settings()
    {
        DisplayItems.CollectionChanged += (_, args) =>
        {
            if (args is { Action: NotifyCollectionChangedAction.Add, NewItems: not null })
            {
                // Register on PropertyChanged of child DisplayItems, so that we can propagate these changes
                foreach (var item in args.NewItems)
                {
                    if (item is DisplayItem displayItem)
                    {
                        displayItem.PropertyChanged += (sender, a) => SettingsChanged?.Invoke(sender, a);
                    }
                }
            }

            SettingsChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayItems)));
        };

        BlinkOverride.PropertyChanged += (sender, a) => SettingsChanged?.Invoke(sender, a);

        foreach (var action in ModelDefinitions.GetCommandItemActions())
        {
            CommandItems[action] = [];
            CommandItems[action].CollectionChanged += (_, args) =>
            {
                if (args.Action != NotifyCollectionChangedAction.Move)
                {
                    // A command can move between groups; only the current group forwards its changes.
                    if (args.OldItems != null)
                    {
                        foreach (CommandItem item in args.OldItems)
                        {
                            item.PropertyChanged -= OnCommandItemChanged;
                        }
                    }
                    if (args.NewItems != null)
                    {
                        foreach (CommandItem item in args.NewItems)
                        {
                            // Reordering a group clears and re-adds its items. Clear does not supply OldItems.
                            item.PropertyChanged -= OnCommandItemChanged;
                            item.PropertyChanged += OnCommandItemChanged;
                        }
                    }
                }

                SettingsChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CommandItems)));
            };
        }
    }

    private void OnCommandItemChanged(object? sender, PropertyChangedEventArgs args)
    {
        SettingsChanged?.Invoke(sender, args);
    }

    partial void OnBlinkOverrideChanged(BlinkOverride value)
    {
        value.PropertyChanged += (sender, a) => SettingsChanged?.Invoke(sender, a);
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        SettingsChanged?.Invoke(this, e);
    }
}