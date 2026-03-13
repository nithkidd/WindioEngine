using System.Diagnostics;
using Microsoft.UI.Dispatching;
using WindioEngine.Tray.Hotkeys;
using WindioEngine.Tray.Services;
using WindioEngine.Tray.ViewModels;
using WindioEngine.Tray.Views;

namespace WindioEngine.Tray.Tray;

internal sealed class AppHost : IAsyncDisposable
{
    private readonly DispatcherStateStore _stateStore;
    private readonly EngineIpcClient _ipcClient;
    private readonly StartupRegistrationService _startupRegistrationService;
    private readonly HotkeyService _hotkeyService;
    private readonly MixerViewModel _mixerViewModel;
    private readonly SettingsViewModel _settingsViewModel;
    private readonly TrayShellViewModel _trayShellViewModel;
    private MixerWindow? _mixerWindow;
    private SettingsWindow? _settingsWindow;
    private readonly TrayIconService _trayIconService;

    public AppHost()
    {
        var dispatcherQueue = DispatcherQueue.GetForCurrentThread() ?? throw new InvalidOperationException("A UI dispatcher queue is required.");
        _ipcClient = new EngineIpcClient();
        _stateStore = new DispatcherStateStore(dispatcherQueue);
        _startupRegistrationService = new StartupRegistrationService();
        _hotkeyService = new HotkeyService(_ipcClient);
        _mixerViewModel = new MixerViewModel(_stateStore, _ipcClient);
        _settingsViewModel = new SettingsViewModel(_stateStore, _ipcClient, _startupRegistrationService, _hotkeyService);
        _trayShellViewModel = new TrayShellViewModel(_stateStore);
        _trayIconService = new TrayIconService(
            ToggleMixer,
            OpenSettings,
            RestartServiceAsync,
            ExitAsync,
            _trayShellViewModel);

        _ipcClient.ConnectionChanged += (_, args) => _stateStore.ApplyConnectionChanged(args);
        _ipcClient.StateChanged += (_, args) => _stateStore.ApplyStateChanged(args);
    }

    public async Task StartAsync()
    {
        _trayIconService.Initialize();
        await _settingsViewModel.InitializeAsync();
        await _ipcClient.StartAsync();
        await _hotkeyService.InitializeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        _trayIconService.Dispose();
        await _hotkeyService.DisposeAsync();
        await _ipcClient.DisposeAsync();
    }

    private void ToggleMixer()
    {
        _mixerWindow ??= new MixerWindow(_mixerViewModel);

        if (_mixerWindow.IsWindowVisible)
        {
            _mixerWindow.HideWindow();
            return;
        }

        _mixerWindow.ShowWindow();
    }

    private void OpenSettings()
    {
        _settingsWindow ??= new SettingsWindow(_settingsViewModel);
        _settingsWindow.ShowWindow();
    }

    private async Task RestartServiceAsync()
    {
        var processes = Process.GetProcessesByName("WindioEngine.Service");
        foreach (var process in processes)
        {
            try
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }
            catch
            {
            }
        }

        var servicePath = Path.Combine(AppContext.BaseDirectory, "WindioEngine.Service.exe");
        if (File.Exists(servicePath))
        {
            Process.Start(new ProcessStartInfo(servicePath)
            {
                UseShellExecute = true,
                WorkingDirectory = AppContext.BaseDirectory,
            });
        }
    }

    private async Task ExitAsync()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.AllowClose();
            _settingsWindow.Close();
        }

        if (_mixerWindow is not null)
        {
            _mixerWindow.AllowClose();
            _mixerWindow.Close();
        }

        await DisposeAsync();
        Microsoft.UI.Xaml.Application.Current.Exit();
    }
}

