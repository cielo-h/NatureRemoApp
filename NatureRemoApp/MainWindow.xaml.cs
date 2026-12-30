using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using NatureRemoApp.Services;
using NatureRemoApp.ViewModels;
using Windows.Graphics;
using Color = Windows.UI.Color;

namespace NatureRemoApp;

public sealed partial class MainWindow : Window
{
    public MainViewModel ViewModel { get; } = new();

    // Window placement tracking. Bounds are only recorded while the window is in its normal state,
    // so that un-maximizing (and the next launch) returns to the size the user chose.
    private RectInt32 _normalBounds;
    private bool _isMaximized;
    private bool _restoreMaximized;

    // Window size used on the very first launch, in device-independent pixels (100% scale = 1 px).
    private const int DefaultWidthDip = 1000;
    private const int DefaultHeightDip = 700;

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    public MainWindow()
    {
        InitializeComponent();
        Title = "Nature Remo"; // still used for the taskbar and Alt+Tab

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        // Keep the caption buttons in step with the theme, including live system theme changes.
        RootGrid.ActualThemeChanged += (_, _) => UpdateCaptionButtons();
        UpdateCaptionButtons();

        RestoreWindowPlacement();
        AppWindow.Changed += AppWindow_Changed;
        Closed += (_, _) => AppSettings.SaveWindowPlacement(new WindowPlacement(
            _normalBounds.X, _normalBounds.Y, _normalBounds.Width, _normalBounds.Height, _isMaximized));
    }

    private void RestoreWindowPlacement()
    {
        if (AppSettings.LoadWindowPlacement() is { } p)
        {
            AppWindow.Resize(new SizeInt32(p.Width, p.Height));

            // Only restore the position if the title bar would still be on a connected display
            // (a monitor may have been unplugged or the resolution changed since last time).
            var titleStrip = new RectInt32(p.X, p.Y, p.Width, 32);
            if (DisplayArea.GetFromRect(titleStrip, DisplayAreaFallback.None) is not null)
                AppWindow.Move(new PointInt32(p.X, p.Y));

            _restoreMaximized = p.Maximized;
        }
        else
        {
            // First launch: open at the default size, centered on the display the window appeared on.
            var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
            var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;

            var width = Math.Min((int)(DefaultWidthDip * scale), area.Width);
            var height = Math.Min((int)(DefaultHeightDip * scale), area.Height);

            AppWindow.Resize(new SizeInt32(width, height));
            AppWindow.Move(new PointInt32(
                area.X + (area.Width - width) / 2,
                area.Y + (area.Height - height) / 2));
        }

        _normalBounds = CurrentBounds();
        _isMaximized = false;
    }

    private RectInt32 CurrentBounds() =>
        new(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height);

    private void AppWindow_Changed(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (sender.Presenter is not OverlappedPresenter presenter) return;

        switch (presenter.State)
        {
            case OverlappedPresenterState.Restored:
                _isMaximized = false;
                _normalBounds = CurrentBounds();
                break;
            case OverlappedPresenterState.Maximized:
                _isMaximized = true;
                break;
            // Minimized: keep the previous values. The position is meaningless while minimized.
        }
    }

    private void UpdateCaptionButtons()
    {
        if (!AppWindowTitleBar.IsCustomizationSupported()) return;

        var dark = RootGrid.ActualTheme == ElementTheme.Dark;
        var foreground = dark ? Colors.White : Colors.Black;
        var bar = AppWindow.TitleBar;

        bar.ButtonBackgroundColor = Colors.Transparent;
        bar.ButtonInactiveBackgroundColor = Colors.Transparent;
        bar.ButtonForegroundColor = foreground;
        bar.ButtonHoverForegroundColor = foreground;
        bar.ButtonPressedForegroundColor = foreground;
        bar.ButtonInactiveForegroundColor = Color.FromArgb(0xFF, 0x8A, 0x8A, 0x8A);
        bar.ButtonHoverBackgroundColor = dark
            ? Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)
            : Color.FromArgb(0x1A, 0x00, 0x00, 0x00);
        bar.ButtonPressedBackgroundColor = dark
            ? Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)
            : Color.FromArgb(0x33, 0x00, 0x00, 0x00);
    }

    private async void NavView_Loaded(object sender, RoutedEventArgs e)
    {
        UpdateCaptionButtons(); // ActualTheme is final once the content is loaded

        // Maximizing is done after the window is shown; the normal bounds were restored in the constructor.
        if (_restoreMaximized && AppWindow.Presenter is OverlappedPresenter presenter)
            presenter.Maximize();

        await ViewModel.InitializeAsync();
        SelectFirst();
    }

    // The built-in settings item at the bottom of the pane raises IsSettingsSelected.
    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.IsSettingsSelected)
        {
            ViewModel.ShowSettings = true;
            return;
        }

        ViewModel.ShowSettings = false;
        ViewModel.SelectedAppliance = args.SelectedItem as ApplianceViewModel;
    }

    private async void Connect_Click(object sender, RoutedEventArgs e) => await ConnectAsync();

    private async void Token_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        e.Handled = true;
        await ConnectAsync();
    }

    // Reloading keeps the user on the settings page, so it does not select an appliance.
    private async void Reload_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.ConnectCommand.ExecuteAsync(null);

    private async Task ConnectAsync()
    {
        await ViewModel.ConnectCommand.ExecuteAsync(null);
        SelectFirst();
    }

    private void SelectFirst()
    {
        if (!ViewModel.IsConnected || ViewModel.Appliances.Count == 0) return;

        var first = ViewModel.Appliances[0];

        // Set the view model directly as well, in case the selection event is not raised
        // before the menu items have been realized.
        ViewModel.ShowSettings = false;
        ViewModel.SelectedAppliance = first;
        NavView.SelectedItem = first;
    }
}
