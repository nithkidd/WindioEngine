using System.Text.Json;
using System.Windows.Forms;
using WindioEngine.Contracts.Snapshots;
using WindioEngine.Tray.Services;

namespace WindioEngine.Tray.Hotkeys;

public sealed class HotkeyService(EngineIpcClient ipcClient) : IAsyncDisposable
{
    private readonly string _configPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WindioEngine", "tray.hotkeys.json");
    private readonly HotkeyMessageWindow _window = new();
    private readonly Dictionary<int, TrayHotkeyBinding> _bindings = [];

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        _window.HotkeyPressed += OnHotkeyPressed;
        var bindings = await LoadBindingsAsync();
        RegisterBindings(bindings);
    }

    public async Task SaveBindingsAsync(IReadOnlyList<TrayHotkeyBinding> bindings)
    {
        await using var stream = File.Create(_configPath);
        await JsonSerializer.SerializeAsync(stream, bindings, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });
        RegisterBindings(bindings);
    }

    public async Task<IReadOnlyList<TrayHotkeyBinding>> LoadBindingsAsync()
    {
        if (!File.Exists(_configPath))
        {
            return [];
        }

        await using var stream = File.OpenRead(_configPath);
        var bindings = await JsonSerializer.DeserializeAsync<List<TrayHotkeyBinding>>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        return bindings ?? [];
    }

    public ValueTask DisposeAsync()
    {
        _window.HotkeyPressed -= OnHotkeyPressed;
        foreach (var id in _bindings.Keys.ToArray())
        {
            NativeMethods.UnregisterHotKey(_window.Handle, id);
        }

        _bindings.Clear();
        _window.DestroyHandle();
        return ValueTask.CompletedTask;
    }

    private void RegisterBindings(IReadOnlyList<TrayHotkeyBinding> bindings)
    {
        foreach (var id in _bindings.Keys.ToArray())
        {
            NativeMethods.UnregisterHotKey(_window.Handle, id);
        }

        _bindings.Clear();
        foreach (var binding in bindings)
        {
            if (NativeMethods.RegisterHotKey(_window.Handle, binding.Id, binding.Modifiers, binding.VirtualKey))
            {
                _bindings[binding.Id] = binding;
            }
        }
    }

    private async void OnHotkeyPressed(object? sender, int id)
    {
        if (!_bindings.TryGetValue(id, out var binding))
        {
            return;
        }

        try
        {
            switch (binding.Action)
            {
                case TrayHotkeyAction.VolumeUp:
                    await ipcClient.SetBucketVolumeAsync(binding.BucketId, binding.ReferenceLevel + binding.Delta);
                    break;
                case TrayHotkeyAction.VolumeDown:
                    await ipcClient.SetBucketVolumeAsync(binding.BucketId, Math.Max(0f, binding.ReferenceLevel - binding.Delta));
                    break;
                case TrayHotkeyAction.ToggleMute:
                    await ipcClient.SetBucketMuteAsync(binding.BucketId, !binding.ReferenceMuted);
                    break;
            }
        }
        catch
        {
        }
    }

    public sealed record TrayHotkeyBinding(
        int Id,
        string BucketId,
        TrayHotkeyAction Action,
        uint Modifiers,
        uint VirtualKey,
        float Delta = 0.05f,
        float ReferenceLevel = 1f,
        bool ReferenceMuted = false);

    public enum TrayHotkeyAction
    {
        VolumeUp = 0,
        VolumeDown = 1,
        ToggleMute = 2,
    }

    private sealed class HotkeyMessageWindow : NativeWindow
    {
        public HotkeyMessageWindow()
        {
            CreateHandle(new CreateParams());
        }

        public event EventHandler<int>? HotkeyPressed;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WmHotKey)
            {
                HotkeyPressed?.Invoke(this, m.WParam.ToInt32());
            }

            base.WndProc(ref m);
        }
    }
}
