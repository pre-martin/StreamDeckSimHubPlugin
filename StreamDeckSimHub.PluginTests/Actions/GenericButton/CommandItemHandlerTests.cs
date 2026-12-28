// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using StreamDeckSimHub.Plugin.Actions.GenericButton;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Model;
using StreamDeckSimHub.Plugin.Actions.Model;
using StreamDeckSimHub.Plugin.SimHub;
using StreamDeckSimHub.Plugin.Tools;

namespace StreamDeckSimHub.PluginTests.Actions.GenericButton;

public class CommandItemHandlerTests
{
    private readonly TimeSpan _timeSpanShorter = TimeSpan.FromMilliseconds(50);
    private readonly TimeSpan _timeSpanLonger = TimeSpan.FromMilliseconds(1000);
    private readonly Hotkey _keyS = KeyboardUtils.CreateHotkey(false, false, false, "S")!;
    private readonly Hotkey _keyL = KeyboardUtils.CreateHotkey(false, false, false, "L")!;
    private Mock<ISimHubConnection> _simHubConnectionMock;
    private Mock<IKeyboardUtils> _keyboardUtilsMock;
    private CommandItemHandler _commandItemHandler;

    [SetUp]
    public void Setup()
    {
        _simHubConnectionMock = new Mock<ISimHubConnection>();
        _keyboardUtilsMock = new Mock<IKeyboardUtils>();
        _commandItemHandler = new CommandItemHandler(_simHubConnectionMock.Object, _keyboardUtilsMock.Object);
    }

    [Test]
    public async Task TestShortKeypress()
    {
        var settings = CreateSettings();

        await _commandItemHandler.KeyDown(settings.CommandItems[StreamDeckAction.KeyDown], _ => true);
        await Task.Delay(_timeSpanShorter);
        await _commandItemHandler.KeyUp();

        _keyboardUtilsMock.Verify(x => x.KeyDown(_keyS), Times.Once);
        _simHubConnectionMock.Verify(x => x.SendTriggerInputPressed("S"), Times.Once);
        _simHubConnectionMock.Verify(x => x.SendTriggerInputReleased("S"), Times.Once);
        _keyboardUtilsMock.Verify(x => x.KeyDown(_keyL), Times.Never);
        _simHubConnectionMock.Verify(x => x.SendTriggerInputPressed("L"), Times.Never);
        _simHubConnectionMock.Verify(x => x.SendTriggerInputReleased("L"), Times.Never);
    }

    [Test]
    public async Task TestLongKeypress()
    {
        var settings = CreateSettings();

        await _commandItemHandler.KeyDown(settings.CommandItems[StreamDeckAction.KeyDown], _ => true);
        await Task.Delay(_timeSpanLonger);
        await _commandItemHandler.KeyUp();

        _keyboardUtilsMock.Verify(x => x.KeyDown(_keyS), Times.Never);
        _simHubConnectionMock.Verify(x => x.SendTriggerInputPressed("S"), Times.Never);
        _simHubConnectionMock.Verify(x => x.SendTriggerInputReleased("S"), Times.Never);
        _keyboardUtilsMock.Verify(x => x.KeyDown(_keyL), Times.Once);
        _simHubConnectionMock.Verify(x => x.SendTriggerInputPressed("L"), Times.Once);
        _simHubConnectionMock.Verify(x => x.SendTriggerInputReleased("L"), Times.Once);
    }

    [Test]
    public async Task TestStopWaitsForInFlightRepeatAndReleasesCommands()
    {
        var repeatStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finishRepeat = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var presses = 0;
        _simHubConnectionMock.Setup(x => x.SendTriggerInputPressed("Repeat")).Returns(() =>
        {
            if (++presses == 1) return Task.CompletedTask;
            repeatStarted.TrySetResult();
            return finishRepeat.Task;
        });
        _commandItemHandler.Context = "button";

        try
        {
            await _commandItemHandler.KeyDown([
                new CommandItemKeypress { Key = "S", AutoRepeat = true },
                new CommandItemSimHubRole { Role = "Volume", AutoRepeat = true },
                new CommandItemSimHubControl { Control = "Repeat", AutoRepeat = true },
                new CommandItemKeypress { Key = "L" },
                new CommandItemSimHubControl { Control = "Inactive", AutoRepeat = true }
            ], item => item is not CommandItemSimHubControl { Control: "Inactive" });

            await repeatStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var stop = _commandItemHandler.Stop();
            Assert.That(stop.IsCompleted, Is.False);
            finishRepeat.SetResult();
            await stop;

            _simHubConnectionMock.Verify(x => x.SendTriggerInputPressed("Repeat"), Times.Exactly(2));
            _simHubConnectionMock.Verify(x => x.SendTriggerInputReleased("Repeat"), Times.Exactly(2));
            _simHubConnectionMock.Verify(x => x.SendTriggerInputPressed("Inactive"), Times.Never);
            _simHubConnectionMock.Verify(x => x.SendControlMapperRole("button", "Volume", true), Times.Exactly(2));
            _simHubConnectionMock.Verify(x => x.SendControlMapperRole("button", "Volume", false), Times.Exactly(2));
            _keyboardUtilsMock.Verify(x => x.KeyDown(_keyS), Times.Exactly(2));
            _keyboardUtilsMock.Verify(x => x.KeyUp(_keyS), Times.Exactly(2));
            _keyboardUtilsMock.Verify(x => x.KeyDown(_keyL), Times.Once);
            _keyboardUtilsMock.Verify(x => x.KeyUp(_keyL), Times.Once);
        }
        finally
        {
            finishRepeat.TrySetResult();
            await _commandItemHandler.Stop();
        }
    }

    [Test]
    public async Task TestLongDialPressRepeatsOnlyLongCommands()
    {
        var repeatStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var presses = 0;
        _keyboardUtilsMock.Setup(x => x.KeyDown(_keyL)).Callback(() =>
        {
            if (++presses == 2) repeatStarted.SetResult();
        });

        await _commandItemHandler.DialDown([
            new CommandItemKeypress { Key = "S", AutoRepeat = true },
            new CommandItemKeypress { Key = "L", LongEnabled = true, AutoRepeat = true }
        ], _ => true);

        try
        {
            _keyboardUtilsMock.Verify(x => x.KeyDown(_keyL), Times.Never);
            await repeatStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            await _commandItemHandler.DialUp();
        }

        _keyboardUtilsMock.Verify(x => x.KeyDown(_keyS), Times.Never);
        _keyboardUtilsMock.Verify(x => x.KeyUp(_keyL), Times.Exactly(presses));
    }

    [Test]
    public async Task TestDialAndTouchPulsesRunInOrder()
    {
        var events = new List<(string Target, bool Pressed)>();
        var touchReleased = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _simHubConnectionMock.Setup(x => x.SendTriggerInputPressed(It.IsAny<string>())).Returns((string target) =>
        {
            events.Add((target, true));
            return Task.CompletedTask;
        });
        _simHubConnectionMock.Setup(x => x.SendTriggerInputReleased(It.IsAny<string>())).Returns((string target) =>
        {
            events.Add((target, false));
            if (target == "Touch") touchReleased.TrySetResult();
            return Task.CompletedTask;
        });

        await _commandItemHandler.StartAsync();
        try
        {
            await _commandItemHandler.DialRotate([
                new CommandItemSimHubControl { Control = "Left" },
                new CommandItemSimHubControl { Control = "Inactive" }
            ], item => item is CommandItemSimHubControl { Control: "Left" }, ticks: -2);
            await _commandItemHandler.TouchTap([
                new CommandItemSimHubControl { Control = "Touch", AutoRepeat = true, LongEnabled = true }
            ], _ => true);

            await touchReleased.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            await _commandItemHandler.Stop();
        }

        Assert.That(events, Is.EqualTo(new[]
        {
            ("Left", true), ("Left", false), ("Left", true), ("Left", false), ("Touch", true), ("Touch", false)
        }));
    }

    [Test]
    public async Task TestStopReleasesCurrentPulseAndDiscardsPendingPulses()
    {
        var pulseStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finishPulse = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var freshPulseReleased = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _simHubConnectionMock.Setup(x => x.SendTriggerInputPressed("Dial")).Returns(() =>
        {
            pulseStarted.TrySetResult();
            return finishPulse.Task;
        });
        _simHubConnectionMock.Setup(x => x.SendTriggerInputReleased("Fresh")).Returns(() =>
        {
            freshPulseReleased.TrySetResult();
            return Task.CompletedTask;
        });

        await _commandItemHandler.StartAsync();
        try
        {
            await _commandItemHandler.DialRotate([new CommandItemSimHubControl { Control = "Dial" }], _ => true, ticks: 3);
            await pulseStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await _commandItemHandler.TouchTap([new CommandItemSimHubControl { Control = "Pending" }], _ => true);

            var stop = _commandItemHandler.Stop();
            Assert.That(stop.IsCompleted, Is.False);
            finishPulse.SetResult();
            await stop;

            await _commandItemHandler.StartAsync();
            await _commandItemHandler.TouchTap([new CommandItemSimHubControl { Control = "Fresh" }], _ => true);
            await freshPulseReleased.Task.WaitAsync(TimeSpan.FromSeconds(5));

            _simHubConnectionMock.Verify(x => x.SendTriggerInputPressed("Dial"), Times.Once);
            _simHubConnectionMock.Verify(x => x.SendTriggerInputReleased("Dial"), Times.Once);
            _simHubConnectionMock.Verify(x => x.SendTriggerInputPressed("Pending"), Times.Never);
        }
        finally
        {
            finishPulse.TrySetResult();
            await _commandItemHandler.Stop();
        }
    }

    private Settings CreateSettings()
    {
        var settings = new Settings { KeySize = StreamDeckKeyInfoBuilder.DefaultKeyInfo.KeySize };
        settings.CommandItems[StreamDeckAction.KeyDown].Add(new CommandItemKeypress { Key = "S" });
        settings.CommandItems[StreamDeckAction.KeyDown].Add(new CommandItemSimHubControl { Control = "S" });
        settings.CommandItems[StreamDeckAction.KeyDown].Add(new CommandItemKeypress { Key = "L", LongEnabled = true });
        settings.CommandItems[StreamDeckAction.KeyDown].Add(new CommandItemSimHubControl { Control = "L", LongEnabled = true });

        return settings;
    }
}
