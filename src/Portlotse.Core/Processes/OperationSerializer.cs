namespace Portlotse.Core.Processes;

/// <summary>
/// Runs asynchronous operations strictly one after another (a queue for mutating calls; mutual exclusion is guaranteed, FIFO order is not).
/// </summary>
public sealed class OperationSerializer : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Waits for the queue, then runs <paramref name="operation"/>.</summary>
    /// <exception cref="OperationCanceledException">Canceled while waiting or while running.</exception>
    public async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await operation(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc cref="RunAsync{T}"/>
    public Task RunAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return RunAsync(
            async ct =>
            {
                await operation(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);
    }

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();
}
