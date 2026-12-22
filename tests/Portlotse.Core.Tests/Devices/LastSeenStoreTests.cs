using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Portlotse.Core.Devices;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Devices;

public sealed class LastSeenStoreTests : IDisposable
{
    private static readonly UsbDevice Plugged = new()
    {
        InstanceId = @"USB\VID_0001&PID_0001\A",
        BusId = "1-1",
        PersistedGuid = new Guid("00000000-0000-4000-8000-000000000001"),
    };

    private static readonly UsbDevice Unplugged = Plugged with { BusId = null };

    private readonly string _directory = Directory.CreateTempSubdirectory("portlotse-").FullName;
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));

    private string FilePath => Path.Combine(_directory, "sub", "last-seen.json");

    private LastSeenStore Open() => new(FilePath, _time);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void Devices_that_were_never_connected_have_no_time()
    {
        using var store = Open();

        store.Observe([Unplugged]);

        store.Get(Unplugged.InstanceId).Should().BeNull();
    }

    [Fact]
    public void Unplugging_counts_as_seen_even_if_the_previous_snapshot_is_old()
    {
        using var store = Open();
        store.Observe([Plugged]);
        _time.Advance(TimeSpan.FromDays(3));
        var unplugged = _time.GetUtcNow();

        store.Observe([Unplugged]);
        _time.Advance(TimeSpan.FromHours(1));
        store.Observe([Unplugged]);

        store.Get(Plugged.InstanceId.ToLowerInvariant()).Should().Be(unplugged);
    }

    [Fact]
    public void Times_survive_a_restart_and_shutdown_counts_as_seen()
    {
        var store = Open();
        store.Observe([Plugged]);
        _time.Advance(TimeSpan.FromMinutes(1));
        store.Dispose();
        var closed = _time.GetUtcNow();
        _time.Advance(TimeSpan.FromDays(1));

        using var reopened = Open();
        reopened.Observe([Unplugged]);

        reopened.Get(Plugged.InstanceId).Should().Be(closed);
    }

    [Fact]
    public void File_is_not_written_on_every_poll()
    {
        using var store = Open();
        store.Observe([Plugged]);
        File.Delete(FilePath);

        _time.Advance(TimeSpan.FromSeconds(5));
        store.Observe([Plugged]);
        File.Exists(FilePath).Should().BeFalse();

        _time.Advance(LastSeenStore.SaveInterval);
        store.Observe([Plugged]);
        File.Exists(FilePath).Should().BeTrue();
    }

    [Fact]
    public void Only_devices_usbipd_no_longer_lists_are_forgotten()
    {
        var other = Plugged with { InstanceId = @"USB\VID_0001&PID_0001\B" };
        using var store = Open();
        store.Observe([Plugged, other]);
        store.Observe([Unplugged]);
        _time.Advance(LastSeenStore.Retention + TimeSpan.FromDays(1));

        store.Observe([Unplugged]);

        store.Get(Plugged.InstanceId).Should().NotBeNull();
        store.Get(other.InstanceId).Should().BeNull();
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("")]
    public void A_damaged_file_is_replaced(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, content);
        using (var store = Open())
        {
            store.Observe([Plugged]);
        }

        using var reopened = Open();
        reopened.Get(Plugged.InstanceId).Should().Be(_time.GetUtcNow());
    }

    [Fact]
    public void Unwritable_location_is_not_an_error()
    {
        var blocker = Path.Combine(_directory, "file");
        File.WriteAllText(blocker, "");
        using var store = new LastSeenStore(Path.Combine(blocker, "last-seen.json"), _time);

        store.Observe([Plugged]);

        store.Get(Plugged.InstanceId).Should().NotBeNull();
    }

    [Fact]
    public async Task State_service_records_before_it_reports_the_change()
    {
        IReadOnlyList<UsbDevice> devices = [Plugged];
        using var store = Open();
        using var service = new DeviceStateService(new StubClient { State = () => devices }, store);
        await service.RefreshAsync(TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromHours(1));
        DateTimeOffset? seen = null;
        service.DevicesChanged += (_, _) => seen = store.Get(Plugged.InstanceId);

        devices = [Unplugged];
        await service.RefreshAsync(TestContext.Current.CancellationToken);

        seen.Should().Be(_time.GetUtcNow());
    }
}
