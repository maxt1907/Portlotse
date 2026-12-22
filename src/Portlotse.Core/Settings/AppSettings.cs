using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Portlotse.Core.AutoAttach;
using Portlotse.Core.Devices;

namespace Portlotse.Core.Settings;

/// <summary>User settings, stored as JSON. Treat instances as immutable: change them with <c>with</c>.</summary>
public sealed record AppSettings
{
    public const int CurrentSchemaVersion = 1;
    public const int DefaultPollingInterval = 5;
    public const int MinimumPollingInterval = 1;
    public const int MaximumPollingInterval = 300;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    [JsonConverter(typeof(TolerantEnumConverter<AppLanguage>))]
    public AppLanguage Language { get; set; }

    [JsonConverter(typeof(TolerantEnumConverter<AppTheme>))]
    public AppTheme Theme { get; set; }

    /// <summary>Fallback polling of the device list.</summary>
    public int PollingIntervalSeconds { get; set; } = DefaultPollingInterval;

    /// <summary>Closing the window keeps the app running in the tray.</summary>
    public bool MinimizeToTray { get; set; } = true;

    /// <summary>The autostart entry starts the app in the tray. Whether it exists is only stored in the registry.</summary>
    public bool StartMinimized { get; set; } = true;

    /// <summary>Attaching a device starts the default WSL distribution if none is running.</summary>
    public bool StartWslAutomatically { get; set; }

    /// <summary>Tell the user when a device is attached automatically or a rule is paused.</summary>
    public bool ShowNotifications { get; set; } = true;

    /// <summary>Look for a new version when the app starts with a window, at most once a day.</summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>When GitHub last answered an update check.</summary>
    public DateTimeOffset? LastUpdateCheck { get; set; }

    /// <summary>No rule attaches anything until the user turns auto-attach on again.</summary>
    public bool AutoAttachPaused { get; set; }

    [JsonConverter(typeof(TolerantListConverter<AutoAttachRule>))]
    public IReadOnlyList<AutoAttachRule> AutoAttachRules { get; set; } = [];

    [JsonConverter(typeof(TolerantListConverter<DeviceAlias>))]
    public IReadOnlyList<DeviceAlias> DeviceAliases { get; set; } = [];

    /// <summary>Last size and position of the main window.</summary>
    public WindowPlacement? Window { get; set; }

    /// <summary>Fields written by a newer version; kept when saving.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownFields { get; set; }

    /// <summary>Brings hand-edited values into the valid range.</summary>
    internal AppSettings Normalize() => this with
    {
        PollingIntervalSeconds = Math.Clamp(PollingIntervalSeconds, MinimumPollingInterval, MaximumPollingInterval),
        Window = Window is { IsValid: true } ? Window : null,
        AutoAttachRules = Keep(AutoAttachRules, r => r.IsValid, r => r.Id),
        DeviceAliases = Keep(
            DeviceAliases, a => !string.IsNullOrWhiteSpace(a.InstanceId) && !string.IsNullOrWhiteSpace(a.Name), a => a.InstanceId.ToUpperInvariant()),
    };

    /// <summary>
    /// Drops invalid and duplicate entries. Unchanged and empty lists keep their identity, because records compare lists
    /// by reference.
    /// </summary>
    private static IReadOnlyList<T> Keep<T, TKey>(IReadOnlyList<T>? list, Func<T, bool> isValid, Func<T, TKey> key)
    {
        var kept = (list ?? []).Where(isValid).DistinctBy(key).ToArray();
        return kept.Length == 0 ? [] : kept.Length == list!.Count ? list : kept;
    }
}

/// <summary>Writes names; an unknown name or a wrong type reads as the default instead of invalidating the whole file.</summary>
internal sealed class TolerantEnumConverter<T> : JsonConverter<T>
    where T : struct, Enum
{
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return Enum.TryParse<T>(reader.GetString(), ignoreCase: true, out var value) && Enum.IsDefined(value) ? value : default;
        }

        reader.Skip();
        return default;
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.ToString());
    }
}

/// <summary>Skips elements that cannot be read instead of invalidating the whole file.</summary>
internal sealed class TolerantListConverter<T> : JsonConverter<IReadOnlyList<T>>
    where T : class
{
    public override IReadOnlyList<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var result = new List<T>();
        foreach (var element in document.RootElement.EnumerateArray())
        {
            try
            {
                if (element.Deserialize(TypeInfo(options)) is { } item)
                {
                    result.Add(item);
                }
            }
            catch (JsonException)
            {
                // Edited by hand.
            }
        }

        return result;
    }

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<T> value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        writer.WriteStartArray();
        foreach (var item in value)
        {
            JsonSerializer.Serialize(writer, item, TypeInfo(options));
        }

        writer.WriteEndArray();
    }

    private static JsonTypeInfo<T> TypeInfo(JsonSerializerOptions options) => (JsonTypeInfo<T>)options.GetTypeInfo(typeof(T));
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(AutoAttachRule))]
[JsonSerializable(typeof(DeviceAlias))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext
{
}
