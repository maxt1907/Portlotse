using FluentAssertions;
using Portlotse.Windows.Devices;
using Xunit;

namespace Portlotse.Windows.Tests;

public class DeviceInteropTests
{
    [Fact]
    public void Watcher_registers_and_unregisters()
    {
        var watcher = new DeviceChangeWatcher();

        watcher.Start();
        watcher.Start();
        watcher.IsListening.Should().BeTrue();

        watcher.Dispose();
        watcher.IsListening.Should().BeFalse();
    }

    [Fact]
    public async Task Class_provider_reads_the_device_tree()
    {
        // The root of the device tree exists on every computer and has children of many classes.
        var info = await new DeviceClassProvider().GetAsync(@"HTREE\ROOT\0", TestContext.Current.CancellationToken);

        info.Should().NotBeNull();
        info!.Classes.Should().Contain("System");
    }

    [Fact]
    public async Task Unknown_device_has_no_class()
    {
        var info = await new DeviceClassProvider().GetAsync(@"USB\VID_0000&PID_0000\NONE", TestContext.Current.CancellationToken);

        info.Should().BeNull();
    }

    [Theory]
    [InlineData(@"HTREE\ROOT\0")]
    [InlineData(@"USB\VID_0000&PID_0000\NONE")]
    public async Task Device_without_a_reported_name(string instanceId)
    {
        var name = await new ReportedNameProvider().GetAsync(instanceId, TestContext.Current.CancellationToken);

        name.Should().BeNull();
    }
}
