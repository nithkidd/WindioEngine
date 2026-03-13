using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Markup;
using WinRT.Interop;
using WindioEngine.Tray.Hotkeys;
using WindioEngine.Tray.ViewModels;

namespace WindioEngine.Tray.Views;

public sealed class MixerWindow : Window
{
    private bool _allowClose;

    public MixerWindow(MixerViewModel viewModel)
    {
        Title = "Windio Mixer";
        var content = (FrameworkElement)XamlReader.Load("""
<ScrollViewer xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' VerticalScrollBarVisibility='Auto'>
  <Grid MinWidth='980'>
    <Grid.Background>
      <LinearGradientBrush StartPoint='0,0' EndPoint='1,1'>
        <GradientStop Color='#FF09131F' Offset='0' />
        <GradientStop Color='#FF13283C' Offset='0.55' />
        <GradientStop Color='#FF1D3B4D' Offset='1' />
      </LinearGradientBrush>
    </Grid.Background>
    <StackPanel Spacing='20' Padding='24'>
      <Border CornerRadius='24' Padding='24' Background='#CC07111C' BorderBrush='#33FFFFFF' BorderThickness='1'>
        <Grid ColumnSpacing='18' RowSpacing='14'>
          <Grid.ColumnDefinitions>
            <ColumnDefinition Width='*' />
            <ColumnDefinition Width='220' />
            <ColumnDefinition Width='220' />
          </Grid.ColumnDefinitions>
          <StackPanel Spacing='8'>
            <TextBlock Text='Windio Mixer' Foreground='White' FontSize='30' FontWeight='SemiBold' />
            <TextBlock Text='Route, balance, and monitor every app without losing the plot.' Foreground='#CCFFFFFF' TextWrapping='Wrap' />
            <TextBlock Text='{Binding OverviewText}' Foreground='#99FFFFFF' TextWrapping='Wrap' />
          </StackPanel>
          <Border Grid.Column='1' Background='#22FFFFFF' CornerRadius='18' Padding='16'>
            <StackPanel Spacing='6'>
              <TextBlock Text='Connection' Foreground='#AAFFFFFF' />
              <TextBlock Text='{Binding ConnectionStatus}' Foreground='White' FontSize='20' FontWeight='SemiBold' />
            </StackPanel>
          </Border>
          <Border Grid.Column='2' Background='#22FFFFFF' CornerRadius='18' Padding='16'>
            <StackPanel Spacing='6'>
              <TextBlock Text='Buckets / Sessions' Foreground='#AAFFFFFF' />
              <TextBlock Foreground='White' FontSize='20' FontWeight='SemiBold'>
                <Run Text='{Binding BucketCount}' />
                <Run Text=' / ' />
                <Run Text='{Binding SessionCount}' />
              </TextBlock>
            </StackPanel>
          </Border>
        </Grid>
      </Border>

      <ItemsControl ItemsSource='{Binding Buckets}'>
        <ItemsControl.ItemTemplate>
          <DataTemplate>
            <Border Margin='0,0,0,18' CornerRadius='22' Padding='20' Background='#F7FBFF' BorderBrush='#14000000' BorderThickness='1'>
              <StackPanel Spacing='18'>
                <Grid ColumnSpacing='16'>
                  <Grid.ColumnDefinitions>
                    <ColumnDefinition Width='Auto' />
                    <ColumnDefinition Width='*' />
                    <ColumnDefinition Width='Auto' />
                  </Grid.ColumnDefinitions>
                  <Border Width='52' Height='52' CornerRadius='16' Background='#173A5E'>
                    <Viewbox>
                      <FontIcon Glyph='{Binding IconGlyph}' Foreground='White' />
                    </Viewbox>
                  </Border>
                  <StackPanel Grid.Column='1' Spacing='4'>
                    <TextBlock Text='{Binding DisplayName}' FontSize='22' FontWeight='SemiBold' />
                    <TextBlock Text='{Binding AccentTitle}' Foreground='#6B7280' />
                  </StackPanel>
                  <Border Grid.Column='2' Background='#E7F1FA' CornerRadius='14' Padding='12,8'>
                    <TextBlock Text='{Binding SessionSummary}' Foreground='#173A5E' FontWeight='SemiBold' />
                  </Border>
                </Grid>

                <Grid ColumnSpacing='18' RowSpacing='18'>
                  <Grid.ColumnDefinitions>
                    <ColumnDefinition Width='2*' />
                    <ColumnDefinition Width='*' />
                    <ColumnDefinition Width='*' />
                  </Grid.ColumnDefinitions>
                  <Border Background='White' CornerRadius='18' Padding='16' BorderBrush='#14000000' BorderThickness='1'>
                    <StackPanel Spacing='8'>
                      <TextBlock Text='Main Volume' FontSize='16' FontWeight='SemiBold' />
                      <TextBlock Text='Dial in the bucket loudness before it reaches either output mix.' Foreground='#6B7280' TextWrapping='Wrap' />
                      <Slider Minimum='0' Maximum='4' Value='{Binding Volume, Mode=TwoWay}' SmallChange='0.05' LargeChange='0.25' />
                      <ToggleSwitch Header='Mute bucket' IsOn='{Binding Muted, Mode=TwoWay}' />
                    </StackPanel>
                  </Border>
                  <Border Grid.Column='1' Background='White' CornerRadius='18' Padding='16' BorderBrush='#14000000' BorderThickness='1'>
                    <StackPanel Spacing='8'>
                      <TextBlock Text='Monitor Send' FontSize='16' FontWeight='SemiBold' />
                      <TextBlock Text='What you hear locally.' Foreground='#6B7280' />
                      <Slider Minimum='0' Maximum='4' Value='{Binding MonitorSendLevel, Mode=TwoWay}' SmallChange='0.05' LargeChange='0.25' />
                      <ToggleSwitch Header='Enable monitor path' IsOn='{Binding MonitorEnabled, Mode=TwoWay}' />
                    </StackPanel>
                  </Border>
                  <Border Grid.Column='2' Background='White' CornerRadius='18' Padding='16' BorderBrush='#14000000' BorderThickness='1'>
                    <StackPanel Spacing='8'>
                      <TextBlock Text='Virtual Send' FontSize='16' FontWeight='SemiBold' />
                      <TextBlock Text='What gets passed to virtual routing.' Foreground='#6B7280' />
                      <Slider Minimum='0' Maximum='4' Value='{Binding VirtualSendLevel, Mode=TwoWay}' SmallChange='0.05' LargeChange='0.25' />
                      <ToggleSwitch Header='Enable virtual path' IsOn='{Binding VirtualEnabled, Mode=TwoWay}' />
                    </StackPanel>
                  </Border>
                </Grid>

                <Border Background='#F3F7FA' CornerRadius='18' Padding='16'>
                  <StackPanel Spacing='12'>
                    <TextBlock Text='Assigned Apps' FontSize='16' FontWeight='SemiBold' />
                    <ItemsControl ItemsSource='{Binding Sessions}'>
                      <ItemsControl.ItemTemplate>
                        <DataTemplate>
                          <Border Margin='0,0,0,10' Background='White' CornerRadius='14' Padding='12' BorderBrush='#12000000' BorderThickness='1'>
                            <Grid ColumnSpacing='12'>
                              <Grid.ColumnDefinitions>
                                <ColumnDefinition Width='*' />
                                <ColumnDefinition Width='220' />
                              </Grid.ColumnDefinitions>
                              <StackPanel Spacing='2'>
                                <TextBlock Text='{Binding DisplayName}' FontWeight='SemiBold' />
                                <TextBlock Text='{Binding ProcessName}' Foreground='#6B7280' FontSize='12' />
                              </StackPanel>
                              <ComboBox Grid.Column='1' ItemsSource='{Binding AvailableBuckets}' SelectedValuePath='BucketId' DisplayMemberPath='DisplayName' SelectedValue='{Binding SelectedBucketId, Mode=TwoWay}' PlaceholderText='Move to bucket' />
                            </Grid>
                          </Border>
                        </DataTemplate>
                      </ItemsControl.ItemTemplate>
                    </ItemsControl>
                  </StackPanel>
                </Border>
              </StackPanel>
            </Border>
          </DataTemplate>
        </ItemsControl.ItemTemplate>
      </ItemsControl>
    </StackPanel>
  </Grid>
</ScrollViewer>
""");
        content.DataContext = viewModel;
        Content = content;

        var hwnd = WindowNative.GetWindowHandle(this);
        NativeMethods.ShowWindow(hwnd, NativeMethods.SwHide);
        var appWindow = GetAppWindow(hwnd);
        appWindow.Resize(new Windows.Graphics.SizeInt32(1120, 860));
        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsAlwaysOnTop = true;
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

    public bool IsWindowVisible { get; private set; }

    public void ShowWindow()
    {
        Activate();
        NativeMethods.ShowWindow(WindowNative.GetWindowHandle(this), NativeMethods.SwShow);
        IsWindowVisible = true;
    }

    public void HideWindow()
    {
        NativeMethods.ShowWindow(WindowNative.GetWindowHandle(this), NativeMethods.SwHide);
        IsWindowVisible = false;
    }

    public void AllowClose() => _allowClose = true;

    private static AppWindow GetAppWindow(nint hwnd)
    {
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
        return AppWindow.GetFromWindowId(windowId);
    }
}
