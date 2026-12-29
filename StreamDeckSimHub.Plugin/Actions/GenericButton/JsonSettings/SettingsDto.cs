// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using Newtonsoft.Json;
using StreamDeckSimHub.Plugin.Actions.GenericButton.JsonSettings.Modifiers;
using StreamDeckSimHub.Plugin.Actions.JsonSettings;
using JsonSerializer = System.Text.Json.JsonSerializer;

namespace StreamDeckSimHub.Plugin.Actions.GenericButton.JsonSettings;

public class SettingsDto
{
    public required string Name { get; set; } = string.Empty;

    public required SizeDto KeySize { get; set; } = new();

    [JsonIgnore]
    public List<DisplayItemDto> DisplayItems { get; set; } = [];

    public BlinkOverrideDto BlinkOverride  { get; set; } = new();

    [JsonIgnore]
    public Dictionary<string, List<CommandItemDto>> CommandItems { get; set; } = [];

    // ReSharper disable once MemberCanBePrivate.Global (needed for System.Text.Json serialization)
    public string DisplayItemsString { get; set; } = string.Empty;
    // ReSharper disable once MemberCanBePrivate.Global (needed for System.Text.Json serialization)
    public string CommandItemsString { get; set; } = string.Empty;

    /// <summary>
    /// Newtonsoft.Json cannot deserialize object hierarchies with polymorphic types just by using annotations. Instead,
    /// the serializer needs to be configured accordingly, which is not possible, because the serializer is configured
    /// by SharpDeck.
    /// <p/>
    /// We therefore serialize the items to strings and deserialize them System.Text.Json.
    /// </summary>
    public void SerializeItemsToStrings()
    {
        DisplayItemsString = JsonSerializer.Serialize(DisplayItems);
        CommandItemsString = JsonSerializer.Serialize(CommandItems);
    }

    /// <summary>
    /// see <see cref="SerializeItemsToStrings"/> for details.
    /// </summary>
    /// <param name="strict">
    /// If "true", the method will throw an exception if any null items are found.
    /// This can be used for deserializing from copy and paste.
    /// </param>
    public void DeserializeItemsFromStrings(bool strict = false)
    {
        if (!string.IsNullOrEmpty(DisplayItemsString))
        {
            var displayItems = JsonSerializer.Deserialize<List<DisplayItemDto>>(DisplayItemsString);
            if (strict && HasNullItems(displayItems))
            {
                throw new System.Text.Json.JsonException("Invalid Generic Button display items.");
            }
            DisplayItems = displayItems ?? [];
        }

        if (!string.IsNullOrEmpty(CommandItemsString))
        {
            var commandItems = JsonSerializer.Deserialize<Dictionary<string, List<CommandItemDto>>>(CommandItemsString);
            if (strict && (commandItems == null || commandItems.Values.Any(HasNullItems<CommandItemDto>)))
            {
                throw new System.Text.Json.JsonException("Invalid Generic Button command items.");
            }
            CommandItems = commandItems ?? [];
        }
    }

    // JSON can supply null entries even when the DTO declares non-nullable items.
    private static bool HasNullItems<T>(IEnumerable<T?>? items) where T : class
    {
        return items == null || items.Any(item => item == null);
    }
}
