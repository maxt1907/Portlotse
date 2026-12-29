namespace Portlotse.Core.Threading;

/// <summary>
/// Runs a refresh right after <see cref="Start"/>, then periodically and on demand; never two at a time.
/// </summary>
public sealed class RefreshLoop : IDisposable
{
    private readonly Func<CancellationToken, Task> _refresh;
    private readonly TimeProvider _timeProvider;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Lock _lock = new();

    // One pending request is enough: a refresh reads the complete state.
    private readonly AsyncSignal _requests;

    private volatile bool _isPaused;
    private long _intervalTicks;
    private bool _started;
    private bool _disposed;

    /// <param name="refresh">The work. Must handle its own errors; an exception ends the loop.</param>
    /// <param name="timeProvider">Clock.</param>
    public RefreshLoop(Func<CancellationToken, Task> refresh, TimeProvider timeProvider)
    {
        _refresh = refresh ?? throw new ArgumentNullException(nameof(refresh));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _requests = new AsyncSignal(timeProvider);
    }

    /// <summary>Time between the end of a refresh and the next periodic one. A change requests a refresh.</summary>
    public required TimeSpan Interval
    {
        get => TimeSpan.FromTicks(Interlocked.Read(ref _intervalTicks));
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
            var previous = Interlocked.Exchange(ref _intervalTicks, value.Ticks);
            if (previous != 0 && previous != value.Ticks)
            {
                Request();
            }
        }
    }

    /// <summary>How long requests must stay quiet before they lead to a refresh.</summary>
    public TimeSpan Debounce { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>Upper limit for the debounce delay while requests keep coming in.</summary>
    public TimeSpan MaximumDebounce { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Suspends the periodic refresh; requests are still served. Resuming requests a refresh.</summary>
    public bool IsPaused
    {
        get => _isPaused;
        set
        {
            var resumed = _isPaused && !value;
            _isPaused = value;
            if (resumed)
            {
                Request();
            }
        }
    }

    /// <summary>Starts the loop on the thread pool. Idempotent.</summary>
    public void Start()
    {
        lock (_lock)
        {
            if (_started || _disposed)
            {
                return;
            }

            _started = true;
        }

        var token = _shutdown.Token;
        _ = Task.Run(() => RunAsync(token), token);
    }

    /// <summary>Requests a refresh; several requests in quick succession lead to a single one.</summary>
    public void Request() => _requests.Set();

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        _shutdown.Cancel();
        _shutdown.Dispose();
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await _refresh(cancellationToken).ConfigureAwait(false);

                bool requested;
                do
                {
                    requested = await _requests.WaitAsync(Interval, cancellationToken).ConfigureAwait(false);
                }
                while (!requested && _isPaused);

                if (requested)
                {
                    await DebounceAsync(cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Disposed.
        }
    }

    private async Task DebounceAsync(CancellationToken cancellationToken)
    {
        var start = _timeProvider.GetTimestamp();
        while (_timeProvider.GetElapsedTime(start) < MaximumDebounce
            && await _requests.WaitAsync(Debounce, cancellationToken).ConfigureAwait(false))
        {
            // Still busy.
        }
    }
}
