using System.Text.Json.Serialization;

namespace Portlotse.Core.Usbipd;

// Raw JSON shape of `usbipd state` (usbipd-win v5.3.0, Usbipd.Automation/State.cs and Device.cs).
// Kept separate from the domain model so format quirks stay in the parser.

internal sealed class UsbipdStateJson
{
    public List<UsbipdDeviceJson?>? Devices { get; set; }
}

internal sealed class UsbipdDeviceJson
{
    public string? BusId { get; set; }

    public string? ClientIPAddress { get; set; }

    public string? Description { get; set; }

    public string? InstanceId { get; set; }

    public bool? IsForced { get; set; }

    public string? PersistedGuid { get; set; }

    public string? StubInstanceId { get; set; }
}

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip)]
[JsonSerializable(typeof(UsbipdStateJson))]
internal sealed partial class UsbipdJsonContext : JsonSerializerContext
{
}
