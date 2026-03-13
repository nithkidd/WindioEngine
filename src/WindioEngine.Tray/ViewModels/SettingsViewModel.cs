using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WindioEngine.Contracts.Commands;
using WindioEngine.Tray.Hotkeys;
using WindioEngine.Tray.Services;

namespace WindioEngine.Tray.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly DispatcherStateStore _stateStore;
    private readonly EngineIpcClient _ipcClient;
    private readonly StartupRegistrationService _startupRegistrationService;
    private readonly HotkeyService _hotkeyService;

    public SettingsViewModel(
        DispatcherStateStore stateStore,
        EngineIpcClient ipcClient,
        StartupRegistrationService startupRegistrationService,
        HotkeyService hotkeyService)
    {
        _stateStore = stateStore;
        _ipcClient = ipcClient;
        _startupRegistrationService = startupRegistrationService;
        _hotkeyService = hotkeyService;

        stateStore.Changed += (_, _) => RefreshFromStore();
    }

    public ObservableCollection<BucketOption> AvailableBuckets { get; } = [];

    public ObservableCollection<HotkeyService.TrayHotkeyBinding> Hotkeys { get; } = [];

    public int CustomBucketCount => AvailableBuckets.Count;

    public int HotkeyCount => Hotkeys.Count;

    public string SetupSummary => $"{CustomBucketCount} custom buckets, {HotkeyCount} hotkey binding{(HotkeyCount == 1 ? string.Empty : "s")}.";

    [ObservableProperty]
    private bool startWithWindows;

    partial void OnStartWithWindowsChanged(bool value)
    {
        _ = _startupRegistrationService.SetEnabledAsync(value);
    }

    [ObservableProperty]
    private string newBucketName = string.Empty;

    [ObservableProperty]
    private string connectionStatus = "Connecting...";

    public async Task InitializeAsync()
    {
        StartWithWindows = await _startupRegistrationService.GetEnabledAsync();
        var hotkeys = await _hotkeyService.LoadBindingsAsync();
        Hotkeys.Clear();
        foreach (var hotkey in hotkeys)
        {
            Hotkeys.Add(hotkey);
        }

        OnPropertyChanged(nameof(HotkeyCount));
        OnPropertyChanged(nameof(SetupSummary));
    }

    [RelayCommand]
    private async Task CreateBucketAsync()
    {
        if (string.IsNullOrWhiteSpace(NewBucketName))
        {
            return;
        }

        await _ipcClient.CreateBucketAsync(new CreateBucketRequest(NewBucketName.Trim()));
        NewBucketName = string.Empty;
    }

    [RelayCommand]
    private Task DeleteBucketAsync(BucketOption? bucket)
    {
        return bucket is null
            ? Task.CompletedTask
            : _ipcClient.DeleteCustomBucketAsync(bucket.BucketId);
    }

    private void RefreshFromStore()
    {
        ConnectionStatus = _stateStore.StatusText;
        AvailableBuckets.Clear();
        var snapshot = _stateStore.Snapshot;
        if (snapshot is null)
        {
            OnPropertyChanged(nameof(CustomBucketCount));
            OnPropertyChanged(nameof(SetupSummary));
            return;
        }

        foreach (var bucket in snapshot.Buckets.Where(item => !item.IsBuiltIn))
        {
            AvailableBuckets.Add(new BucketOption(bucket.BucketId, bucket.DisplayName, DeleteBucketCommand));
        }

        OnPropertyChanged(nameof(CustomBucketCount));
        OnPropertyChanged(nameof(SetupSummary));
    }
}
