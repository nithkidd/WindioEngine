using Microsoft.UI.Dispatching;
using WindioEngine.Contracts.Events;
using WindioEngine.Contracts.Snapshots;

namespace WindioEngine.Tray.Services;

public sealed class DispatcherStateStore(DispatcherQueue dispatcherQueue)
{
    public event EventHandler? Changed;

    public EngineStateSnapshot? Snapshot { get; private set; }

    public bool IsConnected { get; private set; }

    public string StatusText { get; private set; } = "Connecting...";

    public void ApplyConnectionChanged(EngineConnectionChanged args)
    {
        dispatcherQueue.TryEnqueue(() =>
        {
            IsConnected = args.IsConnected;
            StatusText = args.Message ?? (args.IsConnected ? "Connected" : "Disconnected");
            if (args.Snapshot is not null)
            {
                Snapshot = args.Snapshot;
            }

            Changed?.Invoke(this, EventArgs.Empty);
        });
    }

    public void ApplyStateChanged(EngineStateChanged args)
    {
        dispatcherQueue.TryEnqueue(() =>
        {
            Snapshot = args.Snapshot;
            IsConnected = true;
            StatusText = args.Reason;
            Changed?.Invoke(this, EventArgs.Empty);
        });
    }
}
