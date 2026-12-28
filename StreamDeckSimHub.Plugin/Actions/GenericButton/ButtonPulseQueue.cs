// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using System.Threading.Channels;
using NLog;

namespace StreamDeckSimHub.Plugin.Actions.GenericButton;

/// <summary>Runs dial and touch pulses in the order they were queued.</summary>
internal sealed class ButtonPulseQueue
{
    private const int PulseDurationMs = 20;
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private volatile Channel<PulseBatch>? _channel;
    private Task _worker = Task.CompletedTask;

    /// <summary>Starts accepting pulses.</summary>
    public void Start()
    {
        if (_channel != null) return;

        var channel = Channel.CreateUnbounded<PulseBatch>(new UnboundedChannelOptions { SingleReader = true });
        _channel = channel;
        _worker = RunAsync(channel);
    }

    /// <summary>Queues consecutive pulses.</summary>
    /// <param name="setPressed">The function that presses and releases the input for each pulse.</param>
    /// <param name="count">The number of pulses to send.</param>
    public void Enqueue(Func<bool, Task> setPressed, int count)
    {
        if (count > 0)
        {
            _channel?.Writer.TryWrite(new PulseBatch(setPressed, count));
        }
    }

    /// <summary>Discards pending pulses and waits for the current pulse to release its input.</summary>
    public Task StopAsync()
    {
        var channel = _channel;
        // Detach the channel to reject new work and tell the worker to skip its backlog.
        _channel = null;
        channel?.Writer.TryComplete();
        return _worker;
    }

    private async Task RunAsync(Channel<PulseBatch> channel)
    {
        await foreach (var batch in channel.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            for (var i = 0; i < batch.Count; i++)
            {
                // Check between pulses so stopping also discards the rest of a multi-tick batch.
                if (_channel != channel) return;

                try
                {
                    await PulseAsync(batch.SetPressed).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "Error while executing a queued button pulse");
                }
            }
        }
    }

    private static async Task PulseAsync(Func<bool, Task> setPressed)
    {
        try
        {
            await setPressed(true).ConfigureAwait(false);
            await Task.Delay(PulseDurationMs).ConfigureAwait(false);
        }
        finally
        {
            // Release the same target even if the press send failed partway through.
            await setPressed(false).ConfigureAwait(false);
        }
    }

    private sealed record PulseBatch(Func<bool, Task> SetPressed, int Count);
}
