using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using WinForms = System.Windows.Forms;

namespace TaskbarMediaWidget;

public partial class TrayMenuWindow : Window
{
    public event Action<bool>? AutoPositionChanged;
    public event Action<bool>? OnlySpotifyChanged;
    public event Action<bool>? HideWhenIdleChanged;
    public event Action<bool>? ProgressiveBlurChanged;
    public event Action<bool>? AutoStartChanged;
    public event Action? ExitRequested;

    private bool _suppressEvents;
    private bool _isClosing;

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    public TrayMenuWindow()
    {
        InitializeComponent();
        Closing += (_, _) => _isClosing = true;
    }

    public void SyncStates(bool autoPos, bool onlySpotify, bool hideIdle, bool progressiveBlur, bool autoStart)
    {
        _suppressEvents = true;
        AutoPosToggle.IsChecked = autoPos;
        OnlySpotifyToggle.IsChecked = onlySpotify;
        HideIdleToggle.IsChecked = hideIdle;
        ProgressiveBlurToggle.IsChecked = progressiveBlur;
        AutoStartToggle.IsChecked = autoStart;
        _suppressEvents = false;
    }

    public void SyncAutoPosition(bool autoPos)
    {
        _suppressEvents = true;
        AutoPosToggle.IsChecked = autoPos;
        _suppressEvents = false;
    }

    public void ShowAtCursor()
    {
        if (IsVisible)
        {
            Hide();
            return;
        }

        // Ensure window has measured dimensions before positioning
        UpdateLayout();
        if (ActualWidth <= 0 || ActualHeight <= 0)
        {
            Left = -10000;
            Top = -10000;
            Show();
            UpdateLayout();
        }

        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        uint dpi = GetDpiForWindow(hwnd);
        if (dpi == 0) dpi = 96;
        double scale = 96.0 / dpi;

        var cursor = WinForms.Cursor.Position;
        var workArea = WinForms.Screen.FromPoint(cursor).WorkingArea;

        double menuW = ActualWidth > 0 ? ActualWidth : 264;
        double menuH = ActualHeight > 0 ? ActualHeight : 265;

        double workLeft = workArea.Left * scale;
        double workTop = workArea.Top * scale;
        double workRight = workArea.Right * scale;
        double workBottom = workArea.Bottom * scale;

        double targetLeft = cursor.X * scale - menuW / 2.0;
        double targetTop = cursor.Y * scale - menuH - 6;

        // If near top of screen, show below cursor
        if (targetTop < workTop)
            targetTop = workTop + 6;

        Left = Math.Clamp(targetLeft, workLeft, Math.Max(workLeft, workRight - menuW));
        Top = Math.Clamp(targetTop, workTop, Math.Max(workTop, workBottom - menuH));

        if (!IsVisible)
            Show();

        SetForegroundWindow(hwnd);
        Activate();
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        if (!_isClosing && IsVisible)
        {
            Hide();
        }
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Hide();
            e.Handled = true;
        }
    }

    private void AutoPosToggle_Click(object sender, RoutedEventArgs e)
    {
        if (!_suppressEvents)
            AutoPositionChanged?.Invoke(AutoPosToggle.IsChecked == true);
    }

    private void OnlySpotifyToggle_Click(object sender, RoutedEventArgs e)
    {
        if (!_suppressEvents)
            OnlySpotifyChanged?.Invoke(OnlySpotifyToggle.IsChecked == true);
    }

    private void HideIdleToggle_Click(object sender, RoutedEventArgs e)
    {
        if (!_suppressEvents)
            HideWhenIdleChanged?.Invoke(HideIdleToggle.IsChecked == true);
    }

    private void ProgressiveBlurToggle_Click(object sender, RoutedEventArgs e)
    {
        if (!_suppressEvents)
            ProgressiveBlurChanged?.Invoke(ProgressiveBlurToggle.IsChecked == true);
    }

    private void AutoStartToggle_Click(object sender, RoutedEventArgs e)
    {
        if (!_suppressEvents)
            AutoStartChanged?.Invoke(AutoStartToggle.IsChecked == true);
    }

    private void ExitBtn_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        ExitRequested?.Invoke();
    }
}
