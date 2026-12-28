// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using System.Collections.ObjectModel;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Model;
using StreamDeckSimHub.Plugin.Actions.Model;
using StreamDeckSimHub.Plugin.SimHub;
using StreamDeckSimHub.Plugin.Tools;

namespace StreamDeckSimHub.Plugin.Actions.GenericButton;

/// <summary>
/// Selects and dispatches commands for key presses, dial actions, and touch taps.
/// </summary>
public class CommandItemHandler(ISimHubConnection simHubConnection, IKeyboardUtils keyboardUtils)
{
    private readonly SimHubManager _simHubManager = new(simHubConnection);
    private readonly ButtonPressHandler _buttonPressHandler = new();
    private readonly ButtonPulseQueue _buttonPulseQueue = new();
    private readonly SemaphoreSlim _lifecycleLock = new(1);

    /// <summary>The Stream Deck action context used as the owner of SimHub roles.</summary>
    public string Context { get; set; } = "no valid context";

    /// <summary>Starts processing commands when the action appears.</summary>
    public async Task StartAsync()
    {
        await _lifecycleLock.WaitAsync();
        try
        {
            _buttonPulseQueue.Start();
            _buttonPressHandler.Start();
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    /// <summary>Stops command processing and releases active inputs when the action disappears.</summary>
    public async Task Stop()
    {
        await _lifecycleLock.WaitAsync();
        try
        {
            // Both handlers must finish sending before the shared SimHub manager is deactivated.
            await Task.WhenAll(_buttonPulseQueue.StopAsync(), _buttonPressHandler.StopAsync());
            await _simHubManager.Deactivate();
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    #region Key, Dial and Touch actions

    /// <summary>Starts a key press on active commands.</summary>
    /// <param name="commandItems">All command items that shall be considered.</param>
    /// <param name="isActive">A function that determines whether a command item is active.</param>
    public Task KeyDown(Collection<CommandItem> commandItems, Func<CommandItem, bool> isActive) =>
        DownAsync(commandItems, isActive, StreamDeckAction.KeyUp);

    /// <summary>Ends the current key press.</summary>
    public Task KeyUp() => _buttonPressHandler.UpAsync(StreamDeckAction.KeyUp);

    /// <summary>Starts a dial press on active commands.</summary>
    /// <param name="commandItems">All command items that shall be considered.</param>
    /// <param name="isActive">A function that determines whether a command item is active.</param>
    public Task DialDown(Collection<CommandItem> commandItems, Func<CommandItem, bool> isActive) =>
        DownAsync(commandItems, isActive, StreamDeckAction.DialUp);

    /// <summary>Ends the current dial press.</summary>
    public Task DialUp() => _buttonPressHandler.UpAsync(StreamDeckAction.DialUp);

    /// <summary>Queues one pulse per dial tick for each active command.</summary>
    /// <param name="commandItems">The commands for the reported direction.</param>
    /// <param name="isActive">A function that determines whether a command item is active.</param>
    /// <param name="ticks">The number of ticks, negative for left, positive for right.</param>
    public Task DialRotate(Collection<CommandItem> commandItems, Func<CommandItem, bool> isActive, int ticks) =>
        EnqueuePulses(commandItems, isActive, Math.Abs(ticks));

    /// <summary>Queues one pulse for each active command on a touch tap.</summary>
    /// <param name="commandItems">All command items that shall be considered.</param>
    /// <param name="isActive">A function that determines whether a command item is active.</param>
    public Task TouchTap(Collection<CommandItem> commandItems, Func<CommandItem, bool> isActive) =>
        EnqueuePulses(commandItems, isActive, 1);

    private Task EnqueuePulses(Collection<CommandItem> commandItems, Func<CommandItem, bool> isActive, int count)
    {
        var commands = commandItems.Where(isActive).Select(PrepareCommand).ToList();
        foreach (var command in commands)
        {
            _buttonPulseQueue.Enqueue(command.SetPressed, count);
        }

        return Task.CompletedTask;
    }

    private Task DownAsync(Collection<CommandItem> commandItems, Func<CommandItem, bool> isActive, StreamDeckAction upAction) =>
        _buttonPressHandler.DownAsync(upAction, () =>
        {
            // A configured long command changes press handling even if its condition is false.
            var hasLong = commandItems.Any(item => item is ICommandItemLong { LongEnabled: true });
            var commands = commandItems.Where(isActive).Select(PrepareCommand).ToList();
            return (hasLong, commands);
        });

    /// <summary>
    /// Creates a snapshot of the given command item for a held press or a queued pulse.
    /// Reason: The editor can change command targets before execution finishes. All press and release calls must use the original target.
    /// </summary>
    /// <param name="item">The active command item to prepare.</param>
    private ButtonPressCommand PrepareCommand(CommandItem item)
    {
        var setPressed = item switch
        {
            CommandItemKeypress keypress => KeyboardCommand(keypress.Hotkey),
            CommandItemSimHubControl control => ControlCommand(control.Control),
            CommandItemSimHubRole role => RoleCommand(Context, role.Role),
            _ => throw new NotSupportedException($"Unsupported command item: {item.GetType().Name}")
        };
        return new ButtonPressCommand(setPressed, item is ICommandItemLong { LongEnabled: true }, item.AutoRepeat);
    }

    private Func<bool, Task> KeyboardCommand(Hotkey? hotkey) => pressed =>
    {
        if (pressed) keyboardUtils.KeyDown(hotkey);
        else keyboardUtils.KeyUp(hotkey);
        return Task.CompletedTask;
    };

    private Func<bool, Task> ControlCommand(string control) => pressed => pressed
        ? _simHubManager.TriggerInputPressed(control)
        : _simHubManager.TriggerInputReleased(control);

    private Func<bool, Task> RoleCommand(string context, string role) => pressed => pressed
        ? _simHubManager.RolePressed(context, role)
        : _simHubManager.RoleReleased(context, role);

    #endregion
}
