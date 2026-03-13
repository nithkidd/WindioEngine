using System.Drawing;
using System.Windows.Forms;
using WindioEngine.Tray.ViewModels;

namespace WindioEngine.Tray.Services;

public sealed class TrayIconService(
    Action toggleMixer,
    Action openSettings,
    Func<Task> restartService,
    Func<Task> exitApplication,
    TrayShellViewModel shellViewModel) : IDisposable
{
    private NotifyIcon? _notifyIcon;

    public void Initialize()
    {
        if (_notifyIcon is not null)
        {
            return;
        }

        var menu = new ContextMenuStrip();
        menu.Items.Add("Open Mixer", null, (_, _) => toggleMixer());
        menu.Items.Add("Settings", null, (_, _) => openSettings());
        menu.Items.Add("Restart Service", null, async (_, _) => await restartService());
        menu.Items.Add("Exit", null, async (_, _) => await exitApplication());

        _notifyIcon = new NotifyIcon
        {
            Text = "WindioEngine",
            Visible = true,
            ContextMenuStrip = menu,
            Icon = Icon.FromHandle(SystemIcons.Application.Handle),
        };

        _notifyIcon.MouseClick += (_, args) =>
        {
            if (args.Button == MouseButtons.Left)
            {
                toggleMixer();
            }
        };

        shellViewModel.PropertyChanged += (_, _) =>
        {
            if (_notifyIcon is not null)
            {
                _notifyIcon.Text = shellViewModel.TooltipText;
            }
        };
    }

    public void Dispose()
    {
        if (_notifyIcon is null)
        {
            return;
        }

        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _notifyIcon = null;
    }
}
