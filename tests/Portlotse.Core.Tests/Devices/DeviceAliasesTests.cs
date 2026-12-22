using FluentAssertions;
using Portlotse.Core.AutoAttach;
using Portlotse.Core.Devices;
using Portlotse.Core.Settings;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Devices;

public sealed class DeviceAliasesTests : IDisposable
{
    private static readonly UsbDevice Device = new() { Description = "USB Serial Converter", InstanceId = @"USB\VID_0403&PID_6001\SERIAL01" };

    private readonly TemporaryDirectory _directory = new();

    private string SettingsPath => _directory.File("settings.json");

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Alias_replaces_the_name_and_survives_a_restart()
    {
        using (var settings = new SettingsService(SettingsPath))
        {
            var aliases = new DeviceAliases(settings);
            aliases.NameOf(Device).Should().Be("USB Serial Converter");
            aliases.NameOf(Device with { ReportedName = "FT232R USB UART" }).Should().Be("FT232R USB UART");
            aliases.Set(Device.InstanceId, "  Switch console ");
        }

        using var reloaded = new SettingsService(SettingsPath);
        var names = new DeviceAliases(reloaded);
        names.NameOf(Device with { ReportedName = "FT232R USB UART" }).Should().Be("Switch console");
        names.NameOf(AutoAttachRule.CreateFor(Device)).Should().Be("Switch console");
        names.Get(Device.InstanceId.ToLowerInvariant()).Should().Be("Switch console");
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(null)]
    public void Empty_name_removes_the_alias(string? name)
    {
        using var settings = new SettingsService(SettingsPath);
        var aliases = new DeviceAliases(settings);
        aliases.Set(Device.InstanceId, "A");
        aliases.Set(Device.InstanceId, "B");
        settings.Current.DeviceAliases.Should().ContainSingle();

        aliases.Set(Device.InstanceId, name);

        aliases.Get(Device.InstanceId).Should().BeNull();
        settings.Current.DeviceAliases.Should().BeEmpty();
    }

    [Fact]
    public void Rule_of_an_unplugged_device_has_a_name()
    {
        using var settings = new SettingsService(SettingsPath);
        var aliases = new DeviceAliases(settings);

        aliases.NameOf(AutoAttachRule.CreateFor(Device)).Should().Be("USB Serial Converter");
        aliases.NameOf(new AutoAttachRule { VidPid = "0403:6001", Serial = "X" }).Should().Be("0403:6001");
        aliases.Get(null).Should().BeNull();
    }
}
