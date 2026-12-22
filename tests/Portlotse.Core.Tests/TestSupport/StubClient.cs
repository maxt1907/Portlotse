using Portlotse.Core.Usbipd;

namespace Portlotse.Core.Tests.TestSupport;

/// <summary>Only reads the state, from a delegate.</summary>
internal sealed class StubClient : IUsbipdClient
{
    public Func<IReadOnlyList<UsbDevice>> State { get; set; } = () => [];

    public Task<IReadOnlyList<UsbDevice>> GetStateAsync(CancellationToken cancellationToken) => Task.FromResult(State());

    public Task<Version> GetVersionAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task AttachAsync(string busId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task DetachAsync(string busId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task BindAsync(string busId, bool force, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task UnbindAsync(string busId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task UnbindByGuidAsync(Guid persistedGuid, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task UnbindByGuidsAsync(IReadOnlyList<Guid> persistedGuids, CancellationToken cancellationToken) => throw new NotSupportedException();
}
