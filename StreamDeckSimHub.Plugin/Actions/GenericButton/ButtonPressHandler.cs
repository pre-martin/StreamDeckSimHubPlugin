// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using NLog;
using StreamDeckSimHub.Plugin.Actions.Model;

namespace StreamDeckSimHub.Plugin.Actions.GenericButton;

/// <summary>Abstraction of a command that can be pressed and released, optionally long and auto-repeating.</summary>
internal sealed record ButtonPressCommand(Func<bool, Task> SetPressed, bool IsLong, bool AutoRepeat);

/// <summary>Manages short presses, long presses, and repeats for a held key or dial.</summary>
internal sealed class ButtonPressHandler
{
    private const int HoldDelayMs = 500;
    private const int RepeatIntervalMs = 100;
    private const int RepeatPulseMs = 30;
    private const int ShortPulseMs = 20;

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly SemaphoreSlim _pressLock = new(1);
    private PressState? _press;
    private volatile bool _stopped;

    /// <summary>Accepts presses again when the action appears.</summary>
    public void Start() => _stopped = false;

    /// <summary>Starts a press with the commands selected by the caller.</summary>
    /// <param name="upAction">The release event that ends this press.</param>
    /// <param name="prepareCommands">Provides the active commands in order and whether any long command is configured.</param>
    public async Task DownAsync(StreamDeckAction upAction, Func<(bool HasLong, IReadOnlyList<ButtonPressCommand> Commands)> prepareCommands)
    {
        await _pressLock.WaitAsync(CancellationToken.None);
        try
        {
            if (_stopped || _press != null) return;

            // Claim the press before evaluating conditions so Up cannot overtake a slow evaluation.
            var (hasLong, commands) = prepareCommands();
            var press = _press = new PressState(upAction);
            if (hasLong)
            {
                press.ShortCommands = commands.Where(command => !command.IsLong).ToList();
                press.BackgroundTask = RunLongPressAsync(press, commands.Where(command => command.IsLong).ToList());
            }
            else
            {
                try
                {
                    await PressCommandsAsync(press, commands);
                    press.BackgroundTask = RepeatAsync(press, commands, HoldDelayMs);
                }
                catch
                {
                    await EndPressAsync(playShortPress: false);
                    throw;
                }
            }
        }
        finally
        {
            _pressLock.Release();
        }
    }

    /// <summary>Ends the matching press and runs a pending short press, if any.</summary>
    public Task UpAsync(StreamDeckAction action) => FinishPressAsync(action);

    /// <summary>Stops accepting presses and releases held commands without triggering a short press.</summary>
    public Task StopAsync() => FinishPressAsync(null);

    private async Task FinishPressAsync(StreamDeckAction? upAction)
    {
        // Up and Stop must acquire the lock to release any active inputs.
        await _pressLock.WaitAsync(CancellationToken.None);
        try
        {
            if (upAction == null)
            {
                _stopped = true;
                await EndPressAsync(playShortPress: false);
            }
            else if (_press?.UpAction == upAction)
            {
                await EndPressAsync(playShortPress: true);
            }
        }
        finally
        {
            _pressLock.Release();
        }
    }

    private async Task EndPressAsync(bool playShortPress)
    {
        if (_press is not { } press) return;
        _press = null;

        using var cancellation = press.Cancellation;
        await cancellation.CancelAsync();
        // Let any in-flight pulse finish releasing before releasing the held commands.
        await press.BackgroundTask;
        await ReleaseCommandsAsync(press.HeldCommands);
        if (playShortPress && press.ShortCommands is { } shortCommands)
        {
            // This short press is triggered by release, after the hold token was canceled.
            await PressCommandsAsync(press, shortCommands, shortPress: true, cancellationToken: CancellationToken.None);
        }
    }

    private async Task RunLongPressAsync(PressState press, IReadOnlyList<ButtonPressCommand> commands)
    {
        try
        {
            await Task.Delay(HoldDelayMs, press.Cancellation.Token);
            press.Cancellation.Token.ThrowIfCancellationRequested();
            // Once the long press starts, releasing the button must not trigger a short press.
            press.ShortCommands = null;
            await PressCommandsAsync(press, commands, cancellationToken: press.Cancellation.Token);
            await RepeatAsync(press, commands, RepeatIntervalMs);
        }
        catch (OperationCanceledException) when (press.Cancellation.IsCancellationRequested)
        {
            // The press ended before all long commands could start.
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error while executing long press commands");
            await ReleaseCommandsAsync(press.HeldCommands);
            press.HeldCommands.Clear();
        }
    }

    private async Task RepeatAsync(PressState press, IReadOnlyList<ButtonPressCommand> commands, int firstIntervalMs)
    {
        var repeatCommands = commands.Where(command => command.AutoRepeat).ToList();
        if (repeatCommands.Count == 0) return;

        var token = press.Cancellation.Token;
        try
        {
            // The interval includes the pulse that already finished.
            await Task.Delay(firstIntervalMs - RepeatPulseMs, token);
            while (true)
            {
                await PressCommandsAsync(press, repeatCommands, cancellationToken: token);
                await Task.Delay(RepeatIntervalMs - RepeatPulseMs, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Released or hidden; don't start another pulse.
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error while repeating press commands");
        }
    }

    private async Task PressCommandsAsync(PressState press, IReadOnlyList<ButtonPressCommand> commands,
        bool shortPress = false, CancellationToken cancellationToken = default)
    {
        var pulsedCommands = new List<ButtonPressCommand>();
        try
        {
            foreach (var command in commands)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var pressedCommands = shortPress || command.AutoRepeat ? pulsedCommands : press.HeldCommands;
                // Track the command before sending, so cleanup also covers a failed send.
                pressedCommands.Add(command);
                await command.SetPressed(true);
            }

            if (pulsedCommands.Count > 0)
            {
                // Cancellation prevents another pulse; a pulse already sent keeps its full duration.
                await Task.Delay(shortPress ? ShortPulseMs : RepeatPulseMs, CancellationToken.None);
            }
        }
        finally
        {
            await ReleaseCommandsAsync(pulsedCommands);
        }
    }

    private static async Task ReleaseCommandsAsync(List<ButtonPressCommand> commands)
    {
        foreach (var command in commands)
        {
            try
            {
                await command.SetPressed(false);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error while releasing a press command");
            }
        }
    }

    /// <summary>
    /// Tracks one key or dial press from button-down until release or stop.
    /// </summary>
    /// <param name="upAction">The release event that matches this press.</param>
    private sealed class PressState(StreamDeckAction upAction)
    {
        public StreamDeckAction UpAction { get; } = upAction;

        /// <summary>Cancels the wait for a long press and prevents further repeat pulses.</summary>
        public CancellationTokenSource Cancellation { get; } = new();

        /// <summary>Commands to release when the press ends. Pulsed commands release themselves.</summary>
        public List<ButtonPressCommand> HeldCommands { get; } = [];

        /// <summary>Commands to pulse if the button is released before the long press starts; otherwise null.</summary>
        public List<ButtonPressCommand>? ShortCommands { get; set; }

        /// <summary>Runs long-press detection or repeat work. Awaited after cancellation so any in-flight pulse can finish.</summary>
        public Task BackgroundTask { get; set; } = Task.CompletedTask;
    }
}
