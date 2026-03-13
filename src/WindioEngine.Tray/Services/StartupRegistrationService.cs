using Microsoft.Win32;

namespace WindioEngine.Tray.Services;

public sealed class StartupRegistrationService
{
    private const string RunKeyPath = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
    private const string ValueName = "WindioEngine.Tray";

    public Task<bool> GetEnabledAsync()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        return Task.FromResult(key?.GetValue(ValueName) is string);
    }

    public Task SetEnabledAsync(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
        if (enabled)
        {
            key.SetValue(ValueName, '"' + Environment.ProcessPath + '"');
        }
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }

        return Task.CompletedTask;
    }
}
