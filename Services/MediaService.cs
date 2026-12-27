using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Windows.Storage.Streams;
using WpfColor = System.Windows.Media.Color;

namespace TaskbarMediaWidget.Services;

public class MediaState
{
    public bool HasSession { get; init; }
    public bool IsPlaying { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Artist { get; init; } = string.Empty;
    public string SourceAppId { get; init; } = string.Empty;
    public BitmapImage? AlbumArt { get; init; }
    public WpfColor AccentColor { get; init; } = WpfColor.FromRgb(29, 185, 84);
    public TimeSpan Position { get; init; } = TimeSpan.Zero;
    public TimeSpan Duration { get; init; } = TimeSpan.Zero;
    public DateTimeOffset TimelineUpdatedAt { get; init; } = DateTimeOffset.UtcNow;

    public static MediaState Empty => new()
    {
        HasSession = false,
        IsPlaying = false,
        Title = "Sin reproducción",
        Artist = "Spotify / Media",
        SourceAppId = string.Empty,
        AlbumArt = null,
        AccentColor = WpfColor.FromRgb(29, 185, 84),
        Position = TimeSpan.Zero,
        Duration = TimeSpan.Zero,
        TimelineUpdatedAt = DateTimeOffset.UtcNow
    };
}

public sealed class MediaService : IDisposable
{
    private static readonly WpfColor DefaultAccent = WpfColor.FromRgb(29, 185, 84);

    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _activeSession;
    private bool _onlySpotify;
    private bool _disposed;
    private readonly SemaphoreSlim _updateLock = new(1, 1);
    private string _lastArtTrackKey = string.Empty;
    private BitmapImage? _cachedAlbumArt;
    private WpfColor _cachedAccentColor = DefaultAccent;

    public event Action<MediaState>? MediaStateChanged;
    public MediaState CurrentState { get; private set; } = MediaState.Empty;

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    private const int SW_RESTORE = 9;
    private const uint INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const ushort VK_SHIFT = 0x10;
    private const ushort VK_MENU = 0x12; // Alt
    private const ushort VK_B = 0x42;

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public INPUTUNION u;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct INPUTUNION
    {
        [FieldOffset(0)]
        public KEYBDINPUT ki;
        [FieldOffset(0)]
        public MOUSEINPUT mi;
        [FieldOffset(0)]
        public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    public async Task InitializeAsync(bool onlySpotify)
    {
        _onlySpotify = onlySpotify;
        _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        _manager.SessionsChanged += OnSessionsChanged;
        _manager.CurrentSessionChanged += OnCurrentSessionChanged;
        await RefreshSessionAsync();
    }

    public async Task SetOnlySpotifyAsync(bool onlySpotify)
    {
        _onlySpotify = onlySpotify;
        await RefreshSessionAsync();
    }

    private async void OnSessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, SessionsChangedEventArgs args)
    {
        await RefreshSessionAsync();
    }

    private async void OnCurrentSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args)
    {
        await RefreshSessionAsync();
    }

    private async void OnMediaPropertiesChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args)
    {
        await UpdateStateFromSessionAsync(sender);
    }

    private async void OnPlaybackInfoChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args)
    {
        await UpdateStateFromSessionAsync(sender);
    }

    private async void OnTimelinePropertiesChanged(GlobalSystemMediaTransportControlsSession sender, TimelinePropertiesChangedEventArgs args)
    {
        await UpdateStateFromSessionAsync(sender);
    }

    private async Task RefreshSessionAsync()
    {
        if (_disposed || _manager is null) return;

        GlobalSystemMediaTransportControlsSession? chosen = SelectBestSession(_manager);

        if (!ReferenceEquals(_activeSession, chosen))
        {
            if (_activeSession is not null)
            {
                _activeSession.MediaPropertiesChanged -= OnMediaPropertiesChanged;
                _activeSession.PlaybackInfoChanged -= OnPlaybackInfoChanged;
                _activeSession.TimelinePropertiesChanged -= OnTimelinePropertiesChanged;
            }

            _activeSession = chosen;

            if (_activeSession is not null)
            {
                _activeSession.MediaPropertiesChanged += OnMediaPropertiesChanged;
                _activeSession.PlaybackInfoChanged += OnPlaybackInfoChanged;
                _activeSession.TimelinePropertiesChanged += OnTimelinePropertiesChanged;
            }
        }

        await UpdateStateFromSessionAsync(_activeSession);
    }

    private GlobalSystemMediaTransportControlsSession? SelectBestSession(GlobalSystemMediaTransportControlsSessionManager manager)
    {
        var sessions = manager.GetSessions();
        if (sessions.Count == 0) return null;

        if (_onlySpotify)
        {
            return sessions.FirstOrDefault(s =>
                s.SourceAppUserModelId.Contains("spotify", StringComparison.OrdinalIgnoreCase));
        }

        // Prefer actively playing Spotify, then any actively playing session, then Spotify paused, then current session
        var playingSpotify = sessions.FirstOrDefault(s =>
            s.SourceAppUserModelId.Contains("spotify", StringComparison.OrdinalIgnoreCase) &&
            s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing);
        if (playingSpotify is not null) return playingSpotify;

        var anyPlaying = sessions.FirstOrDefault(s =>
            s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing);
        if (anyPlaying is not null) return anyPlaying;

        var current = manager.GetCurrentSession();
        if (current is not null) return current;

        var anySpotify = sessions.FirstOrDefault(s =>
            s.SourceAppUserModelId.Contains("spotify", StringComparison.OrdinalIgnoreCase));
        return anySpotify ?? sessions.FirstOrDefault();
    }

    private async Task UpdateStateFromSessionAsync(GlobalSystemMediaTransportControlsSession? session)
    {
        if (_disposed) return;

        await _updateLock.WaitAsync();
        try
        {
            if (session is null)
            {
                _lastArtTrackKey = string.Empty;
                _cachedAlbumArt = null;
                _cachedAccentColor = DefaultAccent;
                CurrentState = MediaState.Empty;
                MediaStateChanged?.Invoke(CurrentState);
                return;
            }

            var playbackInfo = session.GetPlaybackInfo();
            bool isPlaying = playbackInfo?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

            GlobalSystemMediaTransportControlsSessionMediaProperties? props = null;
            try
            {
                props = await session.TryGetMediaPropertiesAsync();
            }
            catch
            {
                // Some sessions throw briefly during track transitions
            }

            string title = string.IsNullOrWhiteSpace(props?.Title) ? "Sin título" : props.Title.Trim();
            string artist = string.IsNullOrWhiteSpace(props?.Artist) ? "" : props.Artist.Trim();
            string sourceAppId = session.SourceAppUserModelId ?? string.Empty;
            string trackKey = $"{sourceAppId}|{title}|{artist}";

            if (trackKey != _lastArtTrackKey || _cachedAlbumArt is null)
            {
                _lastArtTrackKey = trackKey;
                _cachedAlbumArt = await LoadThumbnailAsync(props?.Thumbnail);
                _cachedAccentColor = ExtractDominantColor(_cachedAlbumArt);
            }

            TimeSpan position = TimeSpan.Zero;
            TimeSpan duration = TimeSpan.Zero;
            DateTimeOffset updatedAt = DateTimeOffset.UtcNow;
            try
            {
                var timeline = session.GetTimelineProperties();
                if (timeline is not null)
                {
                    duration = timeline.EndTime > timeline.StartTime
                        ? timeline.EndTime - timeline.StartTime
                        : TimeSpan.Zero;
                    position = timeline.Position > timeline.StartTime
                        ? timeline.Position - timeline.StartTime
                        : TimeSpan.Zero;
                    if (timeline.LastUpdatedTime != DateTimeOffset.MinValue)
                        updatedAt = timeline.LastUpdatedTime;
                }
            }
            catch
            {
                // Ignore timeline errors from sessions that don't expose timeline info
            }

            CurrentState = new MediaState
            {
                HasSession = true,
                IsPlaying = isPlaying,
                Title = title,
                Artist = artist,
                SourceAppId = sourceAppId,
                AlbumArt = _cachedAlbumArt,
                AccentColor = _cachedAccentColor,
                Position = position,
                Duration = duration,
                TimelineUpdatedAt = updatedAt
            };

            MediaStateChanged?.Invoke(CurrentState);
        }
        finally
        {
            _updateLock.Release();
        }
    }

    private static async Task<BitmapImage?> LoadThumbnailAsync(IRandomAccessStreamReference? thumbnailRef)
    {
        if (thumbnailRef is null) return null;

        try
        {
            using IRandomAccessStreamWithContentType stream = await thumbnailRef.OpenReadAsync();
            using var netStream = stream.AsStreamForRead();
            using var ms = new MemoryStream();
            await netStream.CopyToAsync(ms);
            if (ms.Length == 0) return null;

            ms.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 96;
            bitmap.StreamSource = ms;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private static WpfColor ExtractDominantColor(BitmapImage? art)
    {
        if (art is null) return DefaultAccent;

        try
        {
            var converted = new FormatConvertedBitmap(art, PixelFormats.Bgra32, null, 0);
            int width = converted.PixelWidth;
            int height = converted.PixelHeight;
            int stride = width * 4;
            byte[] pixels = new byte[stride * height];
            converted.CopyPixels(pixels, stride, 0);

            double sumR = 0, sumG = 0, sumB = 0, sumW = 0;
            double avgR = 0, avgG = 0, avgB = 0;
            int count = 0;

            for (int y = 0; y < height; y += 2)
            {
                int rowOffset = y * stride;
                for (int x = 0; x < width; x += 2)
                {
                    int i = rowOffset + x * 4;
                    byte b = pixels[i];
                    byte g = pixels[i + 1];
                    byte r = pixels[i + 2];
                    byte a = pixels[i + 3];
                    if (a < 128) continue;

                    avgR += r;
                    avgG += g;
                    avgB += b;
                    count++;

                    double rf = r / 255.0;
                    double gf = g / 255.0;
                    double bf = b / 255.0;
                    double max = Math.Max(rf, Math.Max(gf, bf));
                    double min = Math.Min(rf, Math.Min(gf, bf));
                    double delta = max - min;
                    double lum = (max + min) / 2.0;
                    double sat = max == 0 ? 0 : delta / max;

                    if (sat < 0.18 || lum < 0.12 || lum > 0.90) continue;

                    double lumWeight = 1.0 - Math.Abs(lum - 0.50) * 1.6;
                    double w = sat * sat * Math.Max(0.15, lumWeight);
                    sumR += r * w;
                    sumG += g * w;
                    sumB += b * w;
                    sumW += w;
                }
            }

            double finalR, finalG, finalB;
            if (sumW > 0.5)
            {
                finalR = sumR / sumW;
                finalG = sumG / sumW;
                finalB = sumB / sumW;
            }
            else if (count > 0)
            {
                finalR = avgR / count;
                finalG = avgG / count;
                finalB = avgB / count;
            }
            else
            {
                return DefaultAccent;
            }

            // Gently boost saturation/luminance so the glow stays vibrant on a dark/translucent taskbar
            double maxC = Math.Max(finalR, Math.Max(finalG, finalB));
            double minC = Math.Min(finalR, Math.Min(finalG, finalB));
            double mid = (maxC + minC) / 2.0;
            double boost = 1.2;
            finalR = mid + (finalR - mid) * boost;
            finalG = mid + (finalG - mid) * boost;
            finalB = mid + (finalB - mid) * boost;

            double lumFinal = (0.299 * finalR + 0.587 * finalG + 0.114 * finalB) / 255.0;
            if (lumFinal < 0.25 && lumFinal > 0.01)
            {
                double scale = 0.35 / lumFinal;
                finalR *= scale;
                finalG *= scale;
                finalB *= scale;
            }

            return WpfColor.FromRgb(
                (byte)Math.Clamp(Math.Round(finalR), 0, 255),
                (byte)Math.Clamp(Math.Round(finalG), 0, 255),
                (byte)Math.Clamp(Math.Round(finalB), 0, 255));
        }
        catch
        {
            return DefaultAccent;
        }
    }

    public async Task ToggleLikeCurrentTrackAsync()
    {
        try
        {
            IntPtr prevFg = GetForegroundWindow();
            IntPtr spotifyHwnd = IntPtr.Zero;

            foreach (var proc in Process.GetProcessesByName("Spotify"))
            {
                if (proc.MainWindowHandle != IntPtr.Zero)
                {
                    spotifyHwnd = proc.MainWindowHandle;
                    break;
                }
            }

            if (spotifyHwnd == IntPtr.Zero)
                return;

            if (IsIconic(spotifyHwnd))
            {
                ShowWindow(spotifyHwnd, SW_RESTORE);
            }

            SetForegroundWindow(spotifyHwnd);
            await Task.Delay(70);

            INPUT[] inputs =
            [
                MakeKeyInput(VK_MENU, false),
                MakeKeyInput(VK_SHIFT, false),
                MakeKeyInput(VK_B, false),
                MakeKeyInput(VK_B, true),
                MakeKeyInput(VK_SHIFT, true),
                MakeKeyInput(VK_MENU, true)
            ];
            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());

            await Task.Delay(70);

            if (prevFg != IntPtr.Zero && prevFg != spotifyHwnd)
            {
                SetForegroundWindow(prevFg);
            }
        }
        catch
        {
            // Best-effort shortcut delivery
        }
    }

    private static INPUT MakeKeyInput(ushort vk, bool keyUp) => new()
    {
        type = INPUT_KEYBOARD,
        u = new INPUTUNION
        {
            ki = new KEYBDINPUT
            {
                wVk = vk,
                wScan = 0,
                dwFlags = keyUp ? KEYEVENTF_KEYUP : 0,
                time = 0,
                dwExtraInfo = IntPtr.Zero
            }
        }
    };

    public async Task TogglePlayPauseAsync()
    {
        if (_activeSession is null) return;
        try
        {
            await _activeSession.TryTogglePlayPauseAsync();
        }
        catch { }
    }

    public async Task NextAsync()
    {
        if (_activeSession is null) return;
        try
        {
            await _activeSession.TrySkipNextAsync();
        }
        catch { }
    }

    public async Task PreviousAsync()
    {
        if (_activeSession is null) return;
        try
        {
            await _activeSession.TrySkipPreviousAsync();
        }
        catch { }
    }

    public void FocusSourceApp()
    {
        string source = CurrentState.SourceAppId;
        if (string.IsNullOrWhiteSpace(source) || source.Contains("spotify", StringComparison.OrdinalIgnoreCase))
        {
            var spotifyProcs = Process.GetProcessesByName("Spotify");
            foreach (var proc in spotifyProcs)
            {
                if (proc.MainWindowHandle != IntPtr.Zero)
                {
                    ShowWindow(proc.MainWindowHandle, SW_RESTORE);
                    SetForegroundWindow(proc.MainWindowHandle);
                    return;
                }
            }

            try
            {
                Process.Start(new ProcessStartInfo("spotify:") { UseShellExecute = true });
            }
            catch { }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_manager is not null)
        {
            _manager.SessionsChanged -= OnSessionsChanged;
            _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
        }

        if (_activeSession is not null)
        {
            _activeSession.MediaPropertiesChanged -= OnMediaPropertiesChanged;
            _activeSession.PlaybackInfoChanged -= OnPlaybackInfoChanged;
            _activeSession.TimelinePropertiesChanged -= OnTimelinePropertiesChanged;
        }

        _updateLock.Dispose();
    }
}
