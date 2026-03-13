using Microsoft.UI.Xaml;
using WindioEngine.Tray.Tray;
using System.Text;

namespace WindioEngine.Tray;

public sealed class App : Microsoft.UI.Xaml.Application
{
    private AppHost? _host;

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        base.OnLaunched(args);
        try
        {
            _host = new AppHost();
            await _host.StartAsync();
        }
        catch (Exception ex)
        {
            LogStartupException(ex);
            Current.Exit();
        }
    }

    private static void LogStartupException(Exception ex)
    {
        try
        {
            var logDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WindioEngine");
            Directory.CreateDirectory(logDirectory);
            var logPath = Path.Combine(logDirectory, "tray-startup-error.log");
            var content = new StringBuilder()
                .AppendLine($"Timestamp: {DateTimeOffset.Now:O}")
                .AppendLine($"Message: {ex.Message}")
                .AppendLine("Exception:")
                .AppendLine(ex.ToString())
                .AppendLine(new string('-', 80))
                .ToString();

            File.AppendAllText(logPath, content);
        }
        catch
        {
        }
    }
}

