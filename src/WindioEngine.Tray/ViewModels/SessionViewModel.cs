using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WindioEngine.Contracts.Snapshots;
using WindioEngine.Tray.Services;

namespace WindioEngine.Tray.ViewModels;

public sealed partial class SessionViewModel : ObservableObject
{
    private readonly EngineIpcClient _ipcClient;
    private readonly string _currentBucketId;

    public SessionViewModel(AudioSessionSnapshot snapshot, IReadOnlyList<BucketOption> availableBuckets, EngineIpcClient ipcClient)
    {
        _ipcClient = ipcClient;
        SessionId = snapshot.SessionId;
        DisplayName = snapshot.DisplayName;
        ProcessName = snapshot.ProcessName;
        _currentBucketId = snapshot.BucketId;
        foreach (var option in availableBuckets)
        {
            AvailableBuckets.Add(option);
        }

        selectedBucketId = snapshot.BucketId;
    }

    public string SessionId { get; }

    public string DisplayName { get; }

    public string ProcessName { get; }

    public ObservableCollection<BucketOption> AvailableBuckets { get; } = [];

    [ObservableProperty]
    private string selectedBucketId = string.Empty;

    partial void OnSelectedBucketIdChanged(string value)
    {
        if (!string.IsNullOrWhiteSpace(value) && !string.Equals(value, _currentBucketId, StringComparison.OrdinalIgnoreCase))
        {
            _ = _ipcClient.AssignSessionToBucketAsync(SessionId, value);
        }
    }
}
