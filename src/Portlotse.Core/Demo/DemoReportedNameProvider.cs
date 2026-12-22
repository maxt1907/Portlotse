using Portlotse.Core.Devices;

namespace Portlotse.Core.Demo;

/// <summary>Reported names of the sample devices (<c>--demo</c>). Those without one show the name from usbipd.</summary>
public sealed class DemoReportedNameProvider : IReportedNameProvider
{
    private static readonly Dictionary<string, string> Names = new(DeviceDiff.KeyComparer)
    {
        [@"USB\VID_2341&PID_0043\DEMO0000000000000001"] = "Arduino Uno",
        [@"USB\VID_1A86&PID_7523\5&DEMO0000&0&5"] = "USB Serial",
        [@"USB\VID_046D&PID_C52B\6&DEMO0000&0&1"] = "USB Receiver",
        [FakeUsbipdClient.NeverSeenInstanceId] = "CP2102 USB to UART Bridge Controller",
    };

    /// <inheritdoc />
    public Task<string?> GetAsync(string instanceId, CancellationToken cancellationToken) =>
        Task.FromResult(Names.GetValueOrDefault(instanceId));
}
