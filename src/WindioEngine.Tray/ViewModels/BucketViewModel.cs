using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WindioEngine.Contracts.Commands;
using WindioEngine.Contracts.Snapshots;
using WindioEngine.Tray.Services;

namespace WindioEngine.Tray.ViewModels;

public sealed partial class BucketViewModel : ObservableObject
{
    private readonly EngineIpcClient _ipcClient;
    private bool _suppressOutboundUpdates;

    public BucketViewModel(
        MixerBucketSnapshot snapshot,
        IReadOnlyList<AudioSessionSnapshot> sessions,
        IReadOnlyList<BucketOption> availableBuckets,
        EngineIpcClient ipcClient)
    {
        _ipcClient = ipcClient;
        BucketId = snapshot.BucketId;
        IsBuiltIn = snapshot.IsBuiltIn;
        BuiltInKind = snapshot.BuiltInKind;
        _suppressOutboundUpdates = true;
        DisplayName = snapshot.DisplayName;
        Volume = snapshot.Volume;
        Muted = snapshot.Muted;
        MonitorSendLevel = snapshot.MonitorSendLevel;
        VirtualSendLevel = snapshot.VirtualSendLevel;
        MonitorEnabled = snapshot.MonitorEnabled;
        VirtualEnabled = snapshot.VirtualEnabled;
        _suppressOutboundUpdates = false;

        foreach (var session in sessions.Where(item => string.Equals(item.BucketId, snapshot.BucketId, StringComparison.OrdinalIgnoreCase)))
        {
            Sessions.Add(new SessionViewModel(session, availableBuckets, ipcClient));
        }
    }

    public string BucketId { get; }

    public bool IsBuiltIn { get; }

    public BuiltInBucketKind BuiltInKind { get; }

    public ObservableCollection<SessionViewModel> Sessions { get; } = [];

    public int SessionCount => Sessions.Count;

    public string SessionSummary => SessionCount == 0
        ? "No apps routed here yet."
        : $"{SessionCount} app{(SessionCount == 1 ? string.Empty : "s")} assigned";

    public string AccentTitle => IsBuiltIn ? "Built-in bucket" : "Custom bucket";

    public string IconGlyph => BuiltInKind switch
    {
        BuiltInBucketKind.Gaming => "\uE7FC",
        BuiltInBucketKind.Music => "\uEC4F",
        BuiltInBucketKind.Chat => "\uE8BD",
        BuiltInBucketKind.System => "\uE770",
        _ => "\uE8FD",
    };

    [ObservableProperty]
    private string displayName = string.Empty;

    [ObservableProperty]
    private float volume;

    partial void OnVolumeChanged(float value)
    {
        if (!_suppressOutboundUpdates)
        {
            _ = _ipcClient.SetBucketVolumeAsync(BucketId, value);
        }
    }

    [ObservableProperty]
    private bool muted;

    partial void OnMutedChanged(bool value)
    {
        if (!_suppressOutboundUpdates)
        {
            _ = _ipcClient.SetBucketMuteAsync(BucketId, value);
        }
    }

    [ObservableProperty]
    private float monitorSendLevel;

    partial void OnMonitorSendLevelChanged(float value)
    {
        if (!_suppressOutboundUpdates)
        {
            _ = SendRoutingUpdateAsync();
        }
    }

    [ObservableProperty]
    private float virtualSendLevel;

    partial void OnVirtualSendLevelChanged(float value)
    {
        if (!_suppressOutboundUpdates)
        {
            _ = SendRoutingUpdateAsync();
        }
    }

    [ObservableProperty]
    private bool monitorEnabled;

    partial void OnMonitorEnabledChanged(bool value)
    {
        if (!_suppressOutboundUpdates)
        {
            _ = SendRoutingUpdateAsync();
        }
    }

    [ObservableProperty]
    private bool virtualEnabled;

    partial void OnVirtualEnabledChanged(bool value)
    {
        if (!_suppressOutboundUpdates)
        {
            _ = SendRoutingUpdateAsync();
        }
    }

    [RelayCommand]
    private Task RenameAsync()
    {
        return _ipcClient.UpdateBucketAsync(new BucketUpdateRequest(BucketId) { DisplayName = DisplayName });
    }

    [RelayCommand]
    private Task DeleteAsync()
    {
        return _ipcClient.DeleteCustomBucketAsync(BucketId);
    }

    private Task SendRoutingUpdateAsync()
    {
        return _ipcClient.SetBucketRoutingAsync(BucketId, MonitorSendLevel, VirtualSendLevel, MonitorEnabled, VirtualEnabled);
    }
}
