using CommunityToolkit.Mvvm.ComponentModel;
using WindioEngine.Tray.Services;

namespace WindioEngine.Tray.ViewModels;

public sealed partial class TrayShellViewModel : ObservableObject
{
    public TrayShellViewModel(DispatcherStateStore stateStore)
    {
        stateStore.Changed += (_, _) =>
        {
            TooltipText = stateStore.IsConnected
                ? $"WindioEngine - {stateStore.StatusText}"
                : "WindioEngine - Disconnected";
        };
    }

    [ObservableProperty]
    private string tooltipText = "WindioEngine";
}
