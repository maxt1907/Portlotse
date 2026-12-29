namespace Portlotse.Core.Devices;

/// <summary>Looks up the product name a USB device reports itself (its product string).</summary>
public interface IReportedNameProvider
{
    /// <summary>Returns the name as reported, or <c>null</c> if there is none or Windows does not know the device.</summary>
    Task<string?> GetAsync(string instanceId, CancellationToken cancellationToken);
}
