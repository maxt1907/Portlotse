using System.Collections.ObjectModel;
using System.Collections.Specialized;
using FluentAssertions;
using Portlotse.Core.Devices;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Devices;

public class DeviceGroupsTests
{
    [Fact]
    public void Splits_devices_by_connection()
    {
        var devices = UsbipdOutputParser.ParseState(Fixture.Read("state-mixed.json"));

        var groups = DeviceGroups.Create(devices, _ => null);

        groups.Attached.Select(d => d.BusId).Should().Equal("1-4");
        groups.Connected.Select(d => d.BusId).Should().Equal("IncompatibleHub", "1-3", "1-5", "1-2", "1-4");
        groups.Saved.Select(s => s.Device.Description).Should().Equal("Arduino Uno (COM4)");
    }

    [Fact]
    public void Saved_devices_are_sorted_by_last_seen_with_never_seen_ones_at_the_end()
    {
        var now = DateTimeOffset.UnixEpoch;
        var times = new Dictionary<string, DateTimeOffset> { ["old"] = now, ["new"] = now.AddDays(1) };
        UsbDevice Device(string id, string name = "") => new() { InstanceId = id, Description = name };

        var groups = DeviceGroups.Create(
            [Device("never 1", "b"), Device("old"), Device("never 2", "a"), Device("new")],
            id => times.TryGetValue(id, out var time) ? time : null);

        groups.Saved.Select(s => s.Device.InstanceId).Should().Equal("new", "old", "never 2", "never 1");
        groups.Saved.Select(s => s.LastSeen).Should().Equal(now.AddDays(1), now, null, null);
    }

    [Theory]
    [InlineData("", "abc")]
    [InlineData("abc", "")]
    [InlineData("abc", "abc")]
    [InlineData("abc", "cab")]
    [InlineData("abcd", "xbda")]
    public void Sync_produces_the_target(string before, string after)
    {
        var items = "abcdx".ToDictionary(c => c, c => c.ToString());
        var collection = new ObservableCollection<string>(before.Select(c => items[c]));

        CollectionSync.Apply(collection, after.Select(c => items[c]).ToList());

        string.Concat(collection).Should().Be(after);
    }

    [Fact]
    public void Sync_does_not_touch_items_that_stay()
    {
        var collection = new ObservableCollection<string> { "a", "b", "d" };
        var target = new List<string> { collection[0], "c", collection[2] };
        var actions = new List<NotifyCollectionChangedAction>();
        collection.CollectionChanged += (_, e) => actions.Add(e.Action);

        CollectionSync.Apply(collection, target);

        actions.Should().Equal(NotifyCollectionChangedAction.Remove, NotifyCollectionChangedAction.Add);
    }
}
