namespace TedToolkit.Hexa.UI;

/// <summary>One reusable command per owner. Start and cancel on the rendering thread.</summary>
public sealed class AsyncAction
{
    private readonly Delegate _handler;
    private readonly object _gate = new();
    private bool _canceling;
    private volatile CancellationTokenSource? _running;
    private volatile Exception? _error;
    private volatile bool _canceled;

    /// <summary>Cache a task handler.</summary>
    public AsyncAction(Func<Task> handler) : this((Delegate)handler) { }

    /// <summary>Cache a cancellable task handler.</summary>
    public AsyncAction(Func<CancellationToken, Task> handler) : this((Delegate)handler) { }

    /// <summary>Cache a value task handler.</summary>
    public static AsyncAction FromValueTask(Func<ValueTask> handler) => new((Delegate)handler);

    /// <summary>Cache a cancellable value task handler.</summary>
    public static AsyncAction FromValueTask(Func<CancellationToken, ValueTask> handler) => new((Delegate)handler);

    private AsyncAction(Delegate handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _handler = handler;
        CancelAction = Cancel;
    }

    /// <summary>True until the handler has finished, including cancellation cleanup.</summary>
    public bool IsRunning => _running is not null;

    /// <summary>Whether this operation still accepts a cancellation request.</summary>
    public bool CanCancel => _handler is Func<CancellationToken, Task> or Func<CancellationToken, ValueTask>
        && _running is { IsCancellationRequested: false };

    /// <summary>The most recent failure. Cleared on the next accepted invocation.</summary>
    public Exception? Error => _error;

    /// <summary>True when the last operation ended through cancellation.</summary>
    public bool IsCanceled => _canceled;

    /// <summary>Cached handler for a separate cancel button.</summary>
    public Action CancelAction { get; }

    /// <summary>Completes after publishing the outcome. Inspect Error and IsCanceled for the result.</summary>
    public Task Completion { get; private set; } = Task.CompletedTask;

    /// <summary>Start once. Repeated activations are ignored while the operation is running.</summary>
    public bool Execute()
    {
        if (IsRunning || _canceling) return false;
        _error = null;
        _canceled = false;
        var source = new CancellationTokenSource();
        _running = source;
        Completion = RunAsync(source, UiActionHost.Current);
        return true;
    }

    /// <summary>Request cooperative cancellation without enabling another invocation prematurely.</summary>
    public void Cancel()
    {
        CancellationTokenSource source;
        lock (_gate)
        {
            if (!CanCancel || _canceling) return;
            source = _running!;
            _canceling = true;
        }
        // A cancellation callback can complete the task inline. Never run it under a lock.
        try { source.Cancel(); }
        catch (AggregateException error) { _error = error; }
        finally
        {
            lock (_gate)
            {
                _canceling = false;
                if (_running is null) source.Dispose();
            }
        }
    }

    private async Task RunAsync(CancellationTokenSource source, UiActionHost? host)
    {
        var shutdown = host is not null && CanCancel ? host.Shutdown.Register(CancelAction) : default;
        try
        {
            var operation = _handler switch
            {
                Func<Task> run => new ValueTask(run()),
                Func<CancellationToken, Task> run => new ValueTask(run(source.Token)),
                Func<ValueTask> run => run(),
                Func<CancellationToken, ValueTask> run => run(source.Token),
                _ => throw new InvalidOperationException(),
            };
            await operation.ConfigureAwait(false);
        }
        catch (OperationCanceledException) { _canceled = true; }
        catch (Exception error) { _error = error; }
        finally
        {
            shutdown.Unregister();
            lock (_gate)
            {
                if (!_canceling) source.Dispose();
                _running = null;
            }
            host?.Wake();
        }
    }
}

/// <summary>Attach a thread-safe wake signal for a rendering session. Dispose on the creating thread.</summary>
public sealed class UiActionHost : IDisposable
{
    [ThreadStatic] private static UiActionHost? _current;
    private readonly UiActionHost? _parent = _current;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly object _gate = new();
    private Action? _wake;

    /// <summary>Install once around the event loop. The signal can run on a worker thread.</summary>
    public UiActionHost(Action requestFrame)
    {
        ArgumentNullException.ThrowIfNull(requestFrame);
        _wake = requestFrame;
        _current = this;
    }

    internal static UiActionHost? Current => _current;
    internal CancellationToken Shutdown => _shutdown.Token;

    internal void Wake()
    {
        lock (_gate) _wake?.Invoke();
    }

    /// <summary>Disconnect wakeups and request cancellation of outstanding operations.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_wake is null) return;
            if (_current != this) throw new InvalidOperationException("Close action hosts in reverse order on their rendering thread.");
            _current = _parent;
            _wake = null;
        }
        _shutdown.Cancel();
        _shutdown.Dispose();
    }
}
