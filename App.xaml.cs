using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows;
using TaskbarMediaWidget.Services;
using WinForms = System.Windows.Forms;

namespace TaskbarMediaWidget;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private WinForms.NotifyIcon? _trayIcon;
    private MainWindow? _mainWindow;
    private TrayMenuWindow? _trayMenu;
    private AppSettings _settings = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "TaskbarMediaWidget_SingleInstance_Mutex", out bool createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        _settings = SettingsService.Load();
        _mainWindow = new MainWindow(_settings);
        _mainWindow.Show();

        SetupTrayIcon();
    }

    private void SetupTrayIcon()
    {
        _trayMenu = new TrayMenuWindow();

        _trayMenu.AutoPositionChanged += isChecked =>
        {
            _settings.AutoPosition = isChecked;
            SettingsService.Save(_settings);
            _mainWindow?.ApplySettingsAndReposition();
        };

        _trayMenu.OnlySpotifyChanged += async isChecked =>
        {
            _settings.OnlySpotify = isChecked;
            SettingsService.Save(_settings);
            if (_mainWindow is not null)
                await _mainWindow.UpdateOnlySpotifyAsync(_settings.OnlySpotify);
        };

        _trayMenu.HideWhenIdleChanged += isChecked =>
        {
            _settings.HideWhenIdle = isChecked;
            SettingsService.Save(_settings);
            _mainWindow?.ApplySettingsAndReposition();
        };

        _trayMenu.ProgressiveBlurChanged += isChecked =>
        {
            _settings.ProgressiveBlur = isChecked;
            SettingsService.Save(_settings);
            _mainWindow?.ApplySettingsAndReposition();
        };

        _trayMenu.AutoStartChanged += isChecked =>
        {
            SettingsService.SetAutoStart(isChecked);
        };

        _trayMenu.ExitRequested += () =>
        {
            _trayIcon?.Dispose();
            _trayMenu?.Close();
            _mainWindow?.Close();
            Shutdown();
        };

        _trayIcon = new WinForms.NotifyIcon
        {
            Icon = CreateMusicNoteIcon(),
            Text = "Spotify Taskbar Widget",
            Visible = true
        };

        _trayIcon.MouseUp += (_, args) =>
        {
            if (args.Button is WinForms.MouseButtons.Right or WinForms.MouseButtons.Left)
            {
                Dispatcher.Invoke(() =>
                {
                    if (_trayMenu is null) return;
                    _trayMenu.SyncStates(
                        _settings.AutoPosition,
                        _settings.OnlySpotify,
                        _settings.HideWhenIdle,
                        _settings.ProgressiveBlur,
                        SettingsService.IsAutoStartEnabled());
                    _trayMenu.ShowAtCursor();
                });
            }
        };
    }

    public void SyncAutoPosMenu(bool autoPosition)
    {
        _trayMenu?.SyncAutoPosition(autoPosition);
    }

    private static Icon CreateMusicNoteIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bgBrush = new SolidBrush(Color.FromArgb(29, 185, 84));
        g.FillEllipse(bgBrush, 2, 2, 28, 28);

        using var pen = new Pen(Color.White, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(pen, 8, 10, 16, 8, 200, 140);
        g.DrawArc(pen, 10, 15, 12, 6, 200, 140);
        g.DrawArc(pen, 12, 20, 8, 4, 200, 140);

        return Icon.FromHandle(bmp.GetHicon());
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _trayIcon?.Dispose();
        _trayMenu?.Close();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
