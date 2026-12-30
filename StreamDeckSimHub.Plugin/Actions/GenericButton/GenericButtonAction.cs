// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using System.ComponentModel;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using SharpDeck;
using SharpDeck.Events.Received;
using SharpDeck.Layouts;
using SharpDeck.PropertyInspectors;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Processing;
using StreamDeckSimHub.Plugin.ActionEditor;
using StreamDeckSimHub.Plugin.Actions.GenericButton.JsonSettings;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Model;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Model.Modifiers;
using StreamDeckSimHub.Plugin.Actions.GenericButton.Renderer;
using StreamDeckSimHub.Plugin.PropertyLogic;
using StreamDeckSimHub.Plugin.SimHub;
using StreamDeckSimHub.Plugin.Tools;
using Application = System.Windows.Application;
using Clipboard = System.Windows.Clipboard;
using StreamDeckAction = StreamDeckSimHub.Plugin.Actions.Model.StreamDeckAction;

namespace StreamDeckSimHub.Plugin.Actions.GenericButton;

/// <summary>
/// Completely customizable button.
/// </summary>
[StreamDeckAction(GenericButtonAction.ActionId)]
public class GenericButtonAction : StreamDeckAction<SettingsDto>
{
    private const string ActionId = "net.planetrenner.simhub.generic-button";
    private readonly SettingsConverter _settingsConverter;
    private readonly ItemScaler _itemScaler;
    private readonly ImageManager _imageManager;
    private readonly ActionEditorManager _actionEditorManager;
    private readonly IPropertySource _propertySource;
    private readonly ConditionEvaluator _conditionEvaluator;
    private readonly IPropertyChangedReceiver _statePropertyChangedReceiver;
    private readonly IPropertyChangedReceiver _connectedPropertyChangedReceiver;
    private readonly IButtonRenderer _buttonRenderer;
    private readonly CommandItemHandler _commandItemHandler;

    private StreamDeckKeyInfo? _sdKeyInfo;
    private Coordinates? _coordinates;
    private Settings? _settings;
    private bool _isVisible;
    private bool _simHubConnected;
    private bool _dependsOnSimHubConnection;
    private readonly HashSet<string> _subscribedProperties = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _settingsGate = new(1, 1);
    private CancellationTokenSource _settingsChangedDebounceCts = new();

    public GenericButtonAction(
        SettingsConverter settingsConverter,
        ItemScaler itemScaler,
        ImageManager imageManager,
        ActionEditorManager actionEditorManager,
        ISimHubConnection simHubConnection,
        PropertyRouter propertyRouter,
        NCalcHandler ncalcHandler)
    {
        _settingsConverter = settingsConverter;
        _itemScaler = itemScaler;
        _imageManager = imageManager;
        _actionEditorManager = actionEditorManager;
        _propertySource = propertyRouter;
        _conditionEvaluator = new ConditionEvaluator(ncalcHandler, GetProperty, () => _coordinates?.ToString() ?? "(?)");
        _statePropertyChangedReceiver = new PropertyChangedDelegate(PropertyChanged);
        _connectedPropertyChangedReceiver = new PropertyChangedDelegate(ConnectedPropertyChanged);
        _buttonRenderer = new ButtonRendererImageSharp(GetProperty);
        _commandItemHandler = new CommandItemHandler(simHubConnection, new KeyboardUtils());
    }

    private void ReplaceSettings(Settings? settings)
    {
        if (_settings != null)
        {
            _settings.SettingsChanged -= OnSettingsChanged;
        }

        _settings = settings;
        if (settings != null)
        {
            settings.SettingsChanged += OnSettingsChanged;
        }
    }

    private async void OnSettingsChanged(object? sender, PropertyChangedEventArgs args)
    {
        var settings = _settings;
        if (settings == null) return;

        try
        {
            // Special handling for DisplayItemImage.RelativePath: When the property changes, we update the Image in this central location.
            if (sender is DisplayItemImage displayItemImage &&
                args.PropertyName == nameof(DisplayItemImage.RelativePath) &&
                _sdKeyInfo != null)
            {
                displayItemImage.Image = _imageManager.GetCustomImage(displayItemImage.RelativePath, _sdKeyInfo);
            }

            // Debounce the more expensive calls.
            await _settingsChangedDebounceCts.CancelAsync();
            _settingsChangedDebounceCts = new CancellationTokenSource();
            var token = _settingsChangedDebounceCts.Token;
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(800), token);
                    await _settingsGate.WaitAsync(token);
                    try
                    {
                        // A paste may have replaced this model while the editor save was waiting.
                        if (token.IsCancellationRequested || !ReferenceEquals(_settings, settings)) return;

                        Logger.LogDebug("({coords}) Settings changed: sender={sender}, property={prop}",
                            _coordinates, sender, args.PropertyName);
                        var settingsDto = _settingsConverter.SettingsToDto(settings);
                        await SetSettingsAsync(settingsDto, token);

                        // Settings.Name: no subscriptions change, no rendering needed.
                        if (sender is Settings && args.PropertyName == nameof(Settings.Name)) return;
                        // Item.Name: no subscriptions change, no rendering needed.
                        if (sender is Item && args.PropertyName == nameof(Item.Name)) return;

                        await SubscribeProperties();

                        // Element added/removed from CommandItems: No rendering needed.
                        if (args.PropertyName == nameof(Settings.CommandItems)) return;
                        // CommandItem modified: No rendering needed.
                        if (sender is CommandItem) return;

                        await Render();
                    }
                    finally
                    {
                        _settingsGate.Release();
                    }
                }
                catch (TaskCanceledException)
                {
                }
            }, token);
        }
        catch (Exception e)
        {
            Logger.LogError(e, "({coords}) Error while saving settings", _coordinates);
        }
    }

    #region Stream Deck event handlers

    protected override async Task OnWillAppear(ActionEventArgs<AppearancePayload> args)
    {
        Logger.LogInformation("({coords}) OnWillAppear", args.Payload.Coordinates);
        _isVisible = true;
        _coordinates = args.Payload.Coordinates;
        _buttonRenderer.SetCoordinates(_coordinates);

        _sdKeyInfo = StreamDeckKeyInfoBuilder.Build(StreamDeck.Info, args.Device, args.Payload.Controller);
        ReplaceSettings(await ConvertSettings(args.Payload.GetSettings<SettingsDto>(), _sdKeyInfo));
        _commandItemHandler.Context = Context;
        await _commandItemHandler.StartAsync();
        await _propertySource.Subscribe(BuiltInProperties.ConnectionConnected, _connectedPropertyChangedReceiver);
        await SubscribeProperties();
        await Render();

        PeriodicBackgroundService.Tick += OnTick;

        await base.OnWillAppear(args);
    }

    protected override async Task OnWillDisappear(ActionEventArgs<AppearancePayload> args)
    {
        Logger.LogInformation("({coords}) OnWillDisappear", args.Payload.Coordinates);
        _isVisible = false;

        PeriodicBackgroundService.Tick -= OnTick;

        await _settingsGate.WaitAsync();
        try
        {
            _actionEditorManager.RemoveGenericButtonEditor(Context);
            await _commandItemHandler.Stop();
            await _propertySource.Unsubscribe(BuiltInProperties.ConnectionConnected, _connectedPropertyChangedReceiver);
            await UnsubscribeProperties();
        }
        finally
        {
            _settingsGate.Release();
        }

        await base.OnWillDisappear(args);
    }

    protected override async Task OnDidReceiveSettings(ActionEventArgs<ActionPayload> args)
    {
        Logger.LogInformation("({coords}) OnDidReceiveSettings", args.Payload.Coordinates);

        await _settingsGate.WaitAsync();
        try
        {
            if (_isVisible && _sdKeyInfo != null)
            {
                _coordinates = args.Payload.Coordinates;
                ReplaceSettings(await ConvertSettings(args.Payload.GetSettings<SettingsDto>(), _sdKeyInfo));
                await SubscribeProperties();
                await Render();
            }
        }
        finally
        {
            _settingsGate.Release();
        }

        await base.OnDidReceiveSettings(args);
    }

    protected override async Task OnKeyDown(ActionEventArgs<KeyPayload> args)
    {
        if (_settings == null) return;
        Logger.LogInformation("({coords}) OnKeyDown", args.Payload.Coordinates);

        await _commandItemHandler.KeyDown(_settings.CommandItems[StreamDeckAction.KeyDown], _conditionEvaluator.IsItemActive);
    }

    protected override async Task OnKeyUp(ActionEventArgs<KeyPayload> args)
    {
        if (_settings == null) return;
        Logger.LogInformation("({coords}) OnKeyUp", args.Payload.Coordinates);

        await _commandItemHandler.KeyUp();
    }

    protected override async Task OnDialRotate(ActionEventArgs<DialRotatePayload> args)
    {
        if (_settings == null) return;
        Logger.LogInformation("({coords}) OnDialRotate (Ticks {ticks})", args.Payload.Coordinates, args.Payload.Ticks);

        var ticks = args.Payload.Ticks;
        await _commandItemHandler.DialRotate(
            ticks < 0 ? _settings.CommandItems[StreamDeckAction.DialLeft] : _settings.CommandItems[StreamDeckAction.DialRight],
            _conditionEvaluator.IsItemActive, ticks);
    }

    protected override async Task OnDialDown(ActionEventArgs<DialPayload> args)
    {
        if (_settings == null) return;
        Logger.LogInformation("({coords}) OnDialDown", args.Payload.Coordinates);

        await _commandItemHandler.DialDown(_settings.CommandItems[StreamDeckAction.DialDown], _conditionEvaluator.IsItemActive);
    }

    protected override async Task OnDialUp(ActionEventArgs<DialPayload> args)
    {
        if (_settings == null) return;
        Logger.LogInformation("({coords}) OnDialUp", args.Payload.Coordinates);

        await _commandItemHandler.DialUp();
    }

    protected override async Task OnTouchTap(ActionEventArgs<TouchTapPayload> args)
    {
        if (_settings == null) return;
        Logger.LogInformation("({coords}) OnTouchTap", args.Payload.Coordinates);

        await _commandItemHandler.TouchTap(_settings.CommandItems[StreamDeckAction.TouchTap], _conditionEvaluator.IsItemActive);
    }

    /// <summary>
    /// Called from the Property Inspector to open the editor for this action.
    /// </summary>
    [PropertyInspectorMethod("openEditor")]
    public void OpenEditor()
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            if (_isVisible && _settings != null)
            {
                Logger.LogInformation("Opening editor ({coords}) for {uuid}", _coordinates, Context);
                _actionEditorManager.ShowGenericButtonEditor(Context, _settings);
            }
        });
    }

    /// <summary>
    /// Copies the current Generic Button settings to the Windows clipboard.
    /// </summary>
    [PropertyInspectorMethod("copySettings")]
    public async Task CopySettings()
    {
        string status;
        await _settingsGate.WaitAsync();
        try
        {
            status = await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                if (!_isVisible || _settings == null) return "Generic Button is not available.";

                var settings = _settingsConverter.SettingsToDto(_settings);
                Clipboard.SetText(JsonConvert.SerializeObject(new ClipboardSettings(ActionId, settings)));
                return "Copied to clipboard.";
            });
        }
        catch (Exception e)
        {
            Logger.LogWarning(e, "({coords}) Could not copy Generic Button settings", _coordinates);
            status = "Could not copy settings to the clipboard.";
        }
        finally
        {
            _settingsGate.Release();
        }

        await SendToPropertyInspectorAsync(new { message = "clipboardResult", status });
    }

    /// <summary>
    /// Replaces the selected Generic Button settings with those from the Windows clipboard.
    /// </summary>
    [PropertyInspectorMethod("pasteSettings")]
    public async Task PasteSettings()
    {
        const string invalidClipboard = "Clipboard does not contain valid Generic Button settings.";
        string status;
        string? name = null;
        await _settingsGate.WaitAsync();
        try
        {
            if (!_isVisible || _sdKeyInfo == null || _settings == null)
            {
                status = "Generic Button is not available.";
            }
            else if (await ReadClipboardSettingsAsync() is not { } dto)
            {
                status = invalidClipboard;
            }
            else
            {
                var settings = await ConvertSettings(dto, _sdKeyInfo, isPaste: true);
                name = settings.Name;
                await Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    ReplaceSettings(settings);
                    _actionEditorManager.RemoveGenericButtonEditor(Context);
                });
                await SubscribeProperties();
                await Render();
                status = "Settings pasted.";
            }
        }
        catch (Exception e) when (e is JsonException or System.Text.Json.JsonException)
        {
            status = invalidClipboard;
        }
        catch (Exception e)
        {
            Logger.LogWarning(e, "({coords}) Could not paste Generic Button settings", _coordinates);
            status = name == null
                ? "Could not paste settings from the clipboard."
                : "Settings saved, but the button could not be refreshed.";
        }
        finally
        {
            _settingsGate.Release();
        }

        await SendToPropertyInspectorAsync(new { message = "clipboardResult", status, name });
    }

    #endregion

    private static async Task<SettingsDto?> ReadClipboardSettingsAsync()
    {
        var text = await Application.Current.Dispatcher.InvokeAsync(Clipboard.GetText);
        if (string.IsNullOrWhiteSpace(text)) return null;

        var clipboardSettings = JsonConvert.DeserializeObject<ClipboardSettings>(text);
        if (clipboardSettings?.Action != ActionId) return null;

        var dto = clipboardSettings.Settings;
        return dto is { Name: not null, KeySize: { Width: > 0, Height: > 0 }, BlinkOverride: not null }
            && !string.IsNullOrWhiteSpace(dto.DisplayItemsString) && !string.IsNullOrWhiteSpace(dto.CommandItemsString)
            ? dto
            : null;
    }

    private async Task<Settings> ConvertSettings(SettingsDto dto, StreamDeckKeyInfo sdKeyInfo, bool isPaste = false)
    {
        Logger.LogInformation("({coords}) Loading settings model", _coordinates);
        var settings = _settingsConverter.SettingsToModel(dto, sdKeyInfo, strict: isPaste);
        var settingsModified = isPaste || _settingsConverter.SettingsModified;

        if (settings.KeySize == Settings.NewActionKeySize)
        {
            // This is a completely new action, so we need to set the key size.
            settings.KeySize = sdKeyInfo.KeySize;
            // and persist these modified settings.
            settingsModified = true;
        }
        else if (settings.KeySize != sdKeyInfo.KeySize)
        {
            // GenericButton is used on a StreamDeck key/dial with different size. Scale it.
            Logger.LogWarning("({coords}) Action is being used on a key/dial with different size ({old} to {new})",
                _coordinates, settings.KeySize, sdKeyInfo.KeySize);

            var scaleFactorX = (float)sdKeyInfo.KeySize.Width / settings.KeySize.Width;
            var scaleFactorY = (float)sdKeyInfo.KeySize.Height / settings.KeySize.Height;
            await _itemScaler.ScaleDisplayItems(settings.DisplayItems, scaleFactorX, scaleFactorY);
            settings.KeySize = sdKeyInfo.KeySize;
            settingsModified = true;
            Logger.LogInformation("({coords}) Scaled action by factors x={fx:F2}, y={fy:F2}",
                _coordinates, scaleFactorX, scaleFactorY);
        }

        if (settingsModified)
        {
            var settingsDto = _settingsConverter.SettingsToDto(settings);
            await SetSettingsAsync(settingsDto);
        }

        return settings;
    }

    /// <summary>
    /// Determines which SimHub properties are used in the current settings and compares them to the previously subscribed
    /// SimHub properties. No longer used properties are unsubscribed, and new properties are subscribed.
    /// </summary>
    private async Task SubscribeProperties()
    {
        Logger.LogDebug("({coords}) SubscribeProperties", _coordinates);
        var newProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var displayItem in _settings?.DisplayItems ?? [])
        {
            // Conditions in DisplayItems can contain properties.
            foreach (var propName in displayItem.NCalcConditionHolder.UsedProperties)
            {
                Logger.LogDebug("({coords})   Found property \"{propName}\" in \"{name}\"", _coordinates, propName,
                    displayItem.DisplayName);
                newProperties.Add(propName);
            }

            // DisplayItemValue.PropertyHolder contains properties.
            if (displayItem is DisplayItemValue displayItemValue)
            {
                foreach (var propName in displayItemValue.NCalcPropertyHolder.UsedProperties)
                {
                    Logger.LogDebug("({coords})   Found property \"{propName}\" in \"{name}\"", _coordinates, propName,
                        displayItem.DisplayName);
                    newProperties.Add(propName);
                }
            }
            else if (displayItem is DisplayItemLinearGauge gauge)
            {
                newProperties.UnionWith(gauge.Minimum.UsedProperties);
                newProperties.UnionWith(gauge.Maximum.UsedProperties);
                newProperties.UnionWith(gauge.Value.UsedProperties);
            }

            // DisplayItem.Modifiers can contain properties.
            foreach (var modifier in displayItem.Modifiers)
            {
                foreach (var propName in modifier.NCalcConditionHolder.UsedProperties)
                {
                    Logger.LogDebug("({coords})   Found property \"{propName}\" in modifier \"{name}\" of \"{itemName}\"",
                        _coordinates, propName, modifier.DisplayName, displayItem.DisplayName);
                    newProperties.Add(propName);
                }
            }
        }

        if (_settings?.CommandItems != null)
        {
            foreach (var commandItemList in _settings.CommandItems.Values)
            {
                foreach (var commandItem in commandItemList)
                {
                    // Conditions in CommandItems can contain properties
                    foreach (var propName in commandItem.NCalcConditionHolder.UsedProperties)
                    {
                        Logger.LogDebug("({coords})   Found property \"{propName}\" in \"{name}\"", _coordinates, propName,
                            commandItem.DisplayName);
                        newProperties.Add(propName);
                    }
                }
            }
        }

        var danglingProps = _subscribedProperties.Except(newProperties).ToList();
        var newToSubProps = newProperties.Except(_subscribedProperties).ToList();

        _subscribedProperties.Clear();
        _subscribedProperties.UnionWith(newProperties);
        _dependsOnSimHubConnection = _subscribedProperties.Any(p => !p.StartsWith(BuiltInProperties.Prefix, StringComparison.OrdinalIgnoreCase));

        Logger.LogDebug("({coords})   danglingProps : {danglingProps}", _coordinates, danglingProps);
        Logger.LogDebug("({coords})   newToSubProps : {newToSubProps}", _coordinates, newToSubProps);
        Logger.LogDebug("({coords})   now subscribed: {subscribedProps}", _coordinates, _subscribedProperties);

        foreach (var prop in danglingProps)
        {
            await _propertySource.Unsubscribe(prop, _statePropertyChangedReceiver);
        }

        foreach (var prop in newToSubProps)
        {
            await _propertySource.Subscribe(prop, _statePropertyChangedReceiver);
        }
    }

    private async Task UnsubscribeProperties()
    {
        foreach (var prop in _subscribedProperties)
        {
            await _propertySource.Unsubscribe(prop, _statePropertyChangedReceiver);
        }

        _subscribedProperties.Clear();
        _dependsOnSimHubConnection = false;
    }

    private async Task PropertyChanged(PropertyChangedArgs arg)
    {
        // We do not know if the property belongs to a DisplayItem or a CommandItem. For a CommandItem we would not
        // need to update the display. This could be optimized.
        await Render();
    }

    private async Task ConnectedPropertyChanged(PropertyChangedArgs arg)
    {
        _simHubConnected = arg.PropertyValue is true;
        await Render();
    }

    private async Task Render()
    {
        if (!_isVisible || _settings == null || _sdKeyInfo == null) return;

        var simHubDisconnected = _dependsOnSimHubConnection && !_simHubConnected;
        var image = _buttonRenderer.Render(_sdKeyInfo, _settings.DisplayItems, _settings.BlinkOverride, simHubDisconnected);
        try
        {
            if (_sdKeyInfo.IsDial)
            {
                await SetFeedbackAsync(new DialLayout { Content = new Pixmap { Value = image.ToBase64String(PngFormat.Instance) } });

                if (_settings.DisplayItems.Count > 0)
                {
                    // Dial image for the Stream Deck app.
                    const int cropWidth = 100;
                    const int cropHeight = 100;
                    var x1 = image.Width / 2 - cropWidth / 2;
                    var y1 = image.Height / 2 - cropHeight / 2;
                    image.Mutate(x => x.Crop(new Rectangle(x1, y1, cropWidth, cropHeight)));
                    await SetImageAsync(image.ToBase64String(PngFormat.Instance));
                }
                else
                {
                    // Stream Deck app shall display the manifest icon.
                    await SetImageAsync(string.Empty);
                }
            }
            else
            {
                await SetImageAsync(image.ToBase64String(PngFormat.Instance));
            }
        }
        catch (NullReferenceException e)
        {
            Logger.LogWarning(e, "({coords}) Skipping render update because Stream Deck context is no longer available", _coordinates);
        }
    }

    private IComparable? GetProperty(string propertyName)
    {
        var propertyChangedArgs = _propertySource.GetProperty(propertyName);
        return propertyChangedArgs?.PropertyValue;
    }

    private async Task OnTick()
    {
        if (_settings == null) return;

        // Check blink override first
        var blinkOverrideActive = _settings.BlinkOverride.Tick();

        // If any blinking modifier transitioned (inactive->active or active->inactive), or if any active blinking modifier
        // changed state (on->off or off->on), we need to redraw the button.
        var needsRedraw = blinkOverrideActive;
        foreach (var displayItem in _settings.DisplayItems)
        {
            foreach (var modifier in displayItem.Modifiers)
            {
                if (modifier is ModifierBlink modifierBlink)
                {
                    var isActiveNow = _conditionEvaluator.IsModifierActive(modifier);

                    var transitioned = modifierBlink.DetermineTransition(isActiveNow);
                    if (transitioned) needsRedraw = true;

                    // Always tick individual modifiers so their independent clocks keep running.
                    // When the override is active it controls the rendered phase (see Renderer), but the
                    // individual clocks must still advance so they are at independent positions once the
                    // override is disabled again.  Only let individual phase-transitions trigger a redraw
                    // when the override is NOT active (while active, BlinkOverride.Tick() already drives redraws).
                    if (isActiveNow)
                    {
                        var transitionedOnOff = modifierBlink.Tick();
                        if (transitionedOnOff && !_settings.BlinkOverride.Enabled) needsRedraw = true;
                    }
                }
            }
        }

        if (needsRedraw)
        {
            Logger.LogTrace("({coords}) OnTick: Redrawing due to blinking modifier change", _coordinates);
            await Render();
        }
    }

    private sealed record ClipboardSettings(
        [property: JsonProperty("action", Required = Required.Always)]
        string Action,
        [property: JsonProperty("settings", Required = Required.Always)]
        SettingsDto Settings
    );

    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class DialLayout
    {
        public Pixmap Content { get; set; } = "";
    }
}
