using System.Collections.Frozen;
using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Portlotse.Core.Devices;

/// <summary>
/// Vendor names by VID from the USB ID Repository (<c>usb.ids</c>). The file is parsed once, in the background, when
/// the first name is needed.
/// </summary>
public sealed partial class UsbVendors
{
    private readonly Lazy<Task<IReadOnlyDictionary<ushort, string>>> _names;
    private readonly ILogger<UsbVendors> _logger;

    /// <param name="open">Opens <c>usb.ids</c>.</param>
    /// <param name="logger">Logger.</param>
    public UsbVendors(Func<TextReader> open, ILogger<UsbVendors>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(open);
        _logger = logger ?? NullLogger<UsbVendors>.Instance;
        _names = new(() => Task.Run(() => Load(open)));
    }

    /// <summary>The names by VID; empty if the file cannot be read. Never throws.</summary>
    public Task<IReadOnlyDictionary<ushort, string>> GetAsync() => _names.Value;

    /// <summary>
    /// Reads the vendors: lines with four hex digits, two spaces and the name. Products and interfaces are indented; the
    /// lists behind the vendors (device classes, languages, …) start with a letter code, e.g. <c>C 03</c>.
    /// </summary>
    internal static IReadOnlyDictionary<ushort, string> Parse(TextReader reader)
    {
        var names = new Dictionary<ushort, string>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 6
                && line[4] == ' '
                && line[5] == ' '
                && ushort.TryParse(line.AsSpan(0, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var vid))
            {
                var name = line[6..].Trim();

                // A few entries are called "Unknown" or "Unknown manufacturer".
                if (name.Length > 0 && !name.StartsWith("Unknown", StringComparison.OrdinalIgnoreCase))
                {
                    names.TryAdd(vid, name);
                }
            }
        }

        return names.ToFrozenDictionary();
    }

    private IReadOnlyDictionary<ushort, string> Load(Func<TextReader> open)
    {
        try
        {
            using var reader = open();
            var names = Parse(reader);
            LogLoaded(names.Count);
            return names;
        }
        catch (Exception ex)
        {
            // Only the vendors are missing then.
            LogLoadFailed(ex);
            return FrozenDictionary<ushort, string>.Empty;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Count} USB vendor names loaded")]
    private partial void LogLoaded(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The USB vendor names cannot be read")]
    private partial void LogLoadFailed(Exception exception);
}
