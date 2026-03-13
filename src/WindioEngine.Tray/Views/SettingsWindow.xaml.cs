using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Markup;
using WinRT.Interop;
using WindioEngine.Tray.Hotkeys;
using WindioEngine.Tray.ViewModels;

namespace WindioEngine.Tray.Views;

public sealed class SettingsWindow : Window
{
    private bool _allowClose;

    public SettingsWindow(SettingsViewModel viewModel)
    {
        Title = "Windio Settings";

        var content = BuildContent();
        content.DataContext = viewModel;
        Content = content;

        var hwnd = WindowNative.GetWindowHandle(this);
        NativeMethods.ShowWindow(hwnd, NativeMethods.SwHide);
        var appWindow = GetAppWindow(hwnd);
        appWindow.Resize(new Windows.Graphics.SizeInt32(960, 720));
        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsMinimizable = false;
            presenter.IsMaximizable = false;
        }

        appWindow.Closing += (_, args) =>
        {
            if (!_allowClose)
            {
                args.Cancel = true;
                HideWindow();
            }
        };
    }

    public void ShowWindow()
    {
        Activate();
        NativeMethods.ShowWindow(WindowNative.GetWindowHandle(this), NativeMethods.SwShow);
    }

    public void HideWindow()
    {
        NativeMethods.ShowWindow(WindowNative.GetWindowHandle(this), NativeMethods.SwHide);
    }

    public void AllowClose() => _allowClose = true;

    private static FrameworkElement BuildContent()
    {
        return (FrameworkElement)XamlReader.Load("""
<ScrollViewer xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' VerticalScrollBarVisibility='Auto'>
  <Grid MinWidth='860'>
    <Grid.Background>
      <LinearGradientBrush StartPoint='0,0' EndPoint='1,1'>
        <GradientStop Color='#FFF6EFE5' Offset='0' />
        <GradientStop Color='#FFF9F7F2' Offset='0.5' />
        <GradientStop Color='#FFE8F0F4' Offset='1' />
      </LinearGradientBrush>
    </Grid.Background>
    <StackPanel Padding='24' Spacing='20'>
      <Border CornerRadius='24' Padding='24' Background='#CCFFFFFF' BorderBrush='#14000000' BorderThickness='1'>
        <Grid ColumnSpacing='18'>
          <Grid.ColumnDefinitions>
            <ColumnDefinition Width='*' />
            <ColumnDefinition Width='180' />
            <ColumnDefinition Width='180' />
          </Grid.ColumnDefinitions>
          <StackPanel Spacing='8'>
            <TextBlock Text='Settings' FontSize='30' FontWeight='SemiBold' />
            <TextBlock Text='Keep startup, bucket setup, and shortcuts in one place.' Foreground='#6B7280' TextWrapping='Wrap' />
            <TextBlock Text='{Binding SetupSummary}' Foreground='#4B5563' TextWrapping='Wrap' />
          </StackPanel>
          <Border Grid.Column='1' Background='#FFF7E8' CornerRadius='18' Padding='16'>
            <StackPanel Spacing='6'>
              <TextBlock Text='Connection' Foreground='#7C5A28' />
              <TextBlock Text='{Binding ConnectionStatus}' FontSize='18' FontWeight='SemiBold' Foreground='#5B3E0F' />
            </StackPanel>
          </Border>
          <Border Grid.Column='2' Background='#EAF4F8' CornerRadius='18' Padding='16'>
            <StackPanel Spacing='6'>
              <TextBlock Text='Startup' Foreground='#38556A' />
              <ToggleSwitch Header='Launch with Windows' IsOn='{Binding StartWithWindows, Mode=TwoWay}' />
            </StackPanel>
          </Border>
        </Grid>
      </Border>

      <Grid ColumnSpacing='20'>
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width='1.25*' />
          <ColumnDefinition Width='*' />
        </Grid.ColumnDefinitions>

        <Border Background='#CCFFFFFF' CornerRadius='22' Padding='20' BorderBrush='#14000000' BorderThickness='1'>
          <StackPanel Spacing='16'>
            <StackPanel Spacing='4'>
              <TextBlock Text='Custom Buckets' FontSize='22' FontWeight='SemiBold' />
              <TextBlock Text='Create focused routing lanes for streams, calls, tools, or whatever your setup needs next.' Foreground='#6B7280' TextWrapping='Wrap' />
            </StackPanel>

            <Border Background='#F7F7F5' CornerRadius='16' Padding='14'>
              <StackPanel Spacing='10'>
                <TextBlock Text='Add a bucket' FontWeight='SemiBold' />
                <Grid ColumnSpacing='10'>
                  <Grid.ColumnDefinitions>
                    <ColumnDefinition Width='*' />
                    <ColumnDefinition Width='Auto' />
                  </Grid.ColumnDefinitions>
                  <TextBox Grid.Column='0' PlaceholderText='New bucket name' Text='{Binding NewBucketName, Mode=TwoWay}' />
                  <Button Grid.Column='1' Content='Create' MinWidth='110' Command='{Binding CreateBucketCommand}' />
                </Grid>
              </StackPanel>
            </Border>

            <ItemsControl ItemsSource='{Binding AvailableBuckets}'>
              <ItemsControl.ItemTemplate>
                <DataTemplate>
                  <Border Margin='0,0,0,10' Background='#FFFDFC' CornerRadius='16' Padding='14' BorderBrush='#12000000' BorderThickness='1'>
                    <Grid ColumnSpacing='10'>
                      <Grid.ColumnDefinitions>
                        <ColumnDefinition Width='*' />
                        <ColumnDefinition Width='Auto' />
                      </Grid.ColumnDefinitions>
                      <StackPanel Spacing='2'>
                        <TextBlock Text='{Binding DisplayName}' FontWeight='SemiBold' />
                        <TextBlock Text='User-created routing bucket' Foreground='#6B7280' FontSize='12' />
                      </StackPanel>
                      <Button Grid.Column='1' Content='Delete' Command='{Binding DeleteCommand}' CommandParameter='{Binding}' />
                    </Grid>
                  </Border>
                </DataTemplate>
              </ItemsControl.ItemTemplate>
            </ItemsControl>
          </StackPanel>
        </Border>

        <Border Grid.Column='1' Background='#CCFFFFFF' CornerRadius='22' Padding='20' BorderBrush='#14000000' BorderThickness='1'>
          <StackPanel Spacing='16'>
            <StackPanel Spacing='4'>
              <TextBlock Text='Registered Hotkeys' FontSize='22' FontWeight='SemiBold' />
              <TextBlock Text='Current tray shortcuts loaded from your local bindings.' Foreground='#6B7280' TextWrapping='Wrap' />
            </StackPanel>

            <ItemsControl ItemsSource='{Binding Hotkeys}'>
              <ItemsControl.ItemTemplate>
                <DataTemplate>
                  <Border Margin='0,0,0,10' Background='#F4F8FB' CornerRadius='16' Padding='14' BorderBrush='#12000000' BorderThickness='1'>
                    <StackPanel Spacing='4'>
                      <TextBlock Text='{Binding BucketId}' FontWeight='SemiBold' />
                      <TextBlock Text='Bucket quick-toggle binding' Foreground='#6B7280' FontSize='12' />
                    </StackPanel>
                  </Border>
                </DataTemplate>
              </ItemsControl.ItemTemplate>
            </ItemsControl>
          </StackPanel>
        </Border>
      </Grid>
    </StackPanel>
  </Grid>
</ScrollViewer>
""");
    }

    private static AppWindow GetAppWindow(nint hwnd)
    {
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
        return AppWindow.GetFromWindowId(windowId);
    }
}
