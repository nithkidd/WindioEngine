using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using WindioEngine.Contracts.Commands;
using WindioEngine.Contracts.Snapshots;
using WindioEngine.Tray.Services;

namespace WindioEngine.Tray.ViewModels;

public sealed partial class MixerViewModel : ObservableObject
{
    private readonly DispatcherStateStore _stateStore;
    private readonly EngineIpcClient _ipcClient;

    public MixerViewModel(DispatcherStateStore stateStore, EngineIpcClient ipcClient)
    {
        _stateStore = stateStore;
        _ipcClient = ipcClient;
        stateStore.Changed += (_, _) => RefreshFromStore();
    }

    public ObservableCollection<BucketViewModel> Buckets { get; } = [];

    [ObservableProperty]
    private bool isConnected;

    [ObservableProperty]
    private string connectionStatus = "Connecting...";

    public int BucketCount => Buckets.Count;

    public int SessionCount => Buckets.Sum(bucket => bucket.SessionCount);

    public string OverviewText => BucketCount == 0
        ? "Waiting for the audio engine to publish routing data."
        : $"{BucketCount} buckets and {SessionCount} routed sessions are ready.";

    private void RefreshFromStore()
    {
        IsConnected = _stateStore.IsConnected;
        ConnectionStatus = _stateStore.StatusText;

        var snapshot = _stateStore.Snapshot;
        if (snapshot is null)
        {
            Buckets.Clear();
            OnPropertyChanged(nameof(BucketCount));
            OnPropertyChanged(nameof(SessionCount));
            OnPropertyChanged(nameof(OverviewText));
            return;
        }

        var options = snapshot.Buckets
            .Select(bucket => new BucketOption(bucket.BucketId, bucket.DisplayName))
            .ToList();

        var updated = snapshot.Buckets
            .Select(bucket => new BucketViewModel(bucket, snapshot.Sessions, options, _ipcClient))
            .ToList();

        Buckets.Clear();
        foreach (var bucket in updated)
        {
            Buckets.Add(bucket);
        }

        OnPropertyChanged(nameof(BucketCount));
        OnPropertyChanged(nameof(SessionCount));
        OnPropertyChanged(nameof(OverviewText));
    }
}

public sealed record BucketOption(string BucketId, string DisplayName, ICommand? DeleteCommand = null)
{
    public override string ToString() => DisplayName;
}
