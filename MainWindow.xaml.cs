using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using TaskbarMediaWidget.Services;
using MediaState = TaskbarMediaWidget.Services.MediaState;
using WpfColor = System.Windows.Media.Color;
using WpfGeometry = System.Windows.Media.Geometry;
using WpfPoint = System.Windows.Point;
using WpfSolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace TaskbarMediaWidget;

public partial class MainWindow : Window
{
    private static readonly WpfGeometry PlayGeometry = WpfGeometry.Parse("M8,5.14V19.14L19,12.14L8,5.14Z");
    private static readonly WpfGeometry PauseGeometry = WpfGeometry.Parse("M14,19H18V5H14M6,19H10V5H6V19Z");
    private static readonly WpfGeometry HeartOutlineGeometry = WpfGeometry.Parse(
        "M12.1,18.55L12,18.65L11.89,18.55C7.14,14.24 4,11.39 4,8.5C4,6.5 5.5,5 7.5,5C9.04,5 10.54,6 11.07,7.36H12.93C13.46,6 14.96,5 16.5,5C18.5,5 20,6.5 20,8.5C20,11.39 16.86,14.24 12.1,18.55M16.5,3C14.76,3 13.09,3.81 12,5.08C10.91,3.81 9.24,3 7.5,3C4.42,3 2,5.41 2,8.5C2,12.27 5.4,15.36 10.55,20.03L12,21.35L13.45,20.03C18.6,15.36 22,12.27 22,8.5C22,5.41 19.58,3 16.5,3Z");
    private static readonly WpfGeometry HeartFilledGeometry = WpfGeometry.Parse(
        "M12,21.35L10.55,20.03C5.4,15.36 2,12.27 2,8.5C2,5.41 4.42,3 7.5,3C9.24,3 10.91,3.81 12,5.08C13.09,3.81 14.76,3 16.5,3C19.58,3 22,5.41 22,8.5C22,12.27 18.6,15.36 13.45,20.03L12,21.35Z");
    private static readonly WpfSolidColorBrush LikedBrush = CreateFrozenBrush(0xFF, 0x1D, 0xB9, 0x54);
    private static readonly WpfSolidColorBrush UnlikedBrush = CreateFrozenBrush(0xCC, 0xFF, 0xFF, 0xFF);

    private readonly AppSettings _settings;
    private readonly MediaService _mediaService = new();
    private readonly DispatcherTimer _positionTimer;
    private readonly DispatcherTimer _progressTimer;

    private IntPtr _hwnd;
    private IntPtr _lastTaskbarHwnd;
    private bool _isDragging;
    private bool _dragMoved;
    private WpfPoint _dragStartScreen;
    private double _dragStartTop;
    private double _dragStartLeft;
    private bool? _isHorizontalLayout;
    private bool _isLiked;
    private WpfColor? _lastAccentColor;
    private TaskbarBounds? _lastBounds;
    private MediaState _latestState = MediaState.Empty;
    private string _lastTitle = string.Empty;
    private string _lastArtist = string.Empty;

    private static WpfSolidColorBrush CreateFrozenBrush(byte a, byte r, byte g, byte b)
    {
        var brush = new WpfSolidColorBrush(WpfColor.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    public MainWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();

        _positionTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(400)
        };
        _positionTimer.Tick += (_, _) => UpdateWindowPositionAndVisibility();

        _progressTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };
        _progressTimer.Tick += (_, _) => UpdateProgressBar();

        Loaded += MainWindow_Loaded;
        Closed += MainWindow_Closed;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        TaskbarHelper.ApplyNoActivateStyle(_hwnd);
        TaskbarHelper.SetOwnerToTaskbar(_hwnd);
        _lastTaskbarHwnd = TaskbarHelper.GetTaskbarHandle();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _mediaService.MediaStateChanged += OnMediaStateChanged;
        await _mediaService.InitializeAsync(_settings.OnlySpotify);

        ApplyProgressiveBlur();
        UpdateWindowPositionAndVisibility();
        UpdateProgressBar();
        _positionTimer.Start();
        _progressTimer.Start();
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        _positionTimer.Stop();
        _progressTimer.Stop();
        _mediaService.MediaStateChanged -= OnMediaStateChanged;
        _mediaService.Dispose();
    }

    public async Task UpdateOnlySpotifyAsync(bool onlySpotify)
    {
        await _mediaService.SetOnlySpotifyAsync(onlySpotify);
    }

    public void ApplySettingsAndReposition()
    {
        ApplyProgressiveBlur();
        UpdateWindowPositionAndVisibility();
    }

    private void ApplyProgressiveBlur()
    {
        AmbientGlowLayer.Visibility = _settings.ProgressiveBlur
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void OnMediaStateChanged(MediaState state)
    {
        Dispatcher.Invoke(() =>
        {
            _latestState = state;

            string newArtist = string.IsNullOrWhiteSpace(state.Artist) ? " " : state.Artist;
            bool titleChanged = _lastTitle != state.Title;
            bool artistChanged = _lastArtist != newArtist;

            if (titleChanged || artistChanged)
            {
                _isLiked = false;
                UpdateLikeIcon();
            }

            TitleText.Text = state.Title;
            ArtistText.Text = newArtist;
            PlayPauseIcon.Data = state.IsPlaying ? PauseGeometry : PlayGeometry;

            if (state.AlbumArt is not null)
            {
                if (!ReferenceEquals(AlbumArtBrush.ImageSource, state.AlbumArt))
                    AlbumArtBrush.ImageSource = state.AlbumArt;
                if (AlbumArtImageContainer.Visibility != Visibility.Visible)
                    AlbumArtImageContainer.Visibility = Visibility.Visible;
                if (FallbackIcon.Visibility != Visibility.Collapsed)
                    FallbackIcon.Visibility = Visibility.Collapsed;
            }
            else
            {
                AlbumArtBrush.ImageSource = null;
                AlbumArtImageContainer.Visibility = Visibility.Collapsed;
                FallbackIcon.Visibility = Visibility.Visible;
            }

            if (_lastAccentColor != state.AccentColor)
            {
                _lastAccentColor = state.AccentColor;
                AnimateAmbientColor(state.AccentColor);
            }

            string tooltipText = string.IsNullOrWhiteSpace(state.Artist)
                ? state.Title
                : $"{state.Title} — {state.Artist}";
            RootBorder.ToolTip = tooltipText;

            if (titleChanged)
            {
                _lastTitle = state.Title;
                UpdateMarquee(TitleCanvas, TitleText);
            }
            if (artistChanged)
            {
                _lastArtist = newArtist;
                UpdateMarquee(ArtistCanvas, ArtistText);
            }
            UpdateProgressBar();
            UpdateWindowPositionAndVisibility();
        });
    }

    private void UpdateWindowPositionAndVisibility()
    {
        var bounds = TaskbarHelper.GetTaskbarBounds();
        _lastBounds = bounds;

        bool shouldHide = bounds is null
            || bounds.IsCoveredByFullscreen
            || (_settings.HideWhenIdle && !_latestState.HasSession);

        if (shouldHide)
        {
            if (Visibility != Visibility.Collapsed)
                Visibility = Visibility.Collapsed;
            return;
        }

        bool justShown = Visibility != Visibility.Visible;
        if (justShown)
            Visibility = Visibility.Visible;

        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;

        if (_isDragging || bounds is null)
            return;

        if (_hwnd != IntPtr.Zero)
        {
            IntPtr currentTaskbar = TaskbarHelper.GetTaskbarHandle();
            if (currentTaskbar != IntPtr.Zero && (currentTaskbar != _lastTaskbarHwnd || justShown))
            {
                _lastTaskbarHwnd = currentTaskbar;
                TaskbarHelper.ApplyNoActivateStyle(_hwnd);
                TaskbarHelper.SetOwnerToTaskbar(_hwnd);
            }
        }

        ApplyLayoutMode(!bounds.IsVertical, bounds);

        double widgetHeight = ActualHeight > 0 ? ActualHeight : 140;

        if (bounds.IsVertical)
        {
            double targetWidth = Math.Clamp(bounds.WidthDip - 6, 38, 96);
            if (double.IsNaN(Width) || Math.Abs(Width - targetWidth) > 0.5)
            {
                Width = targetWidth;
                double artSize = Math.Clamp(targetWidth - 12, 28, 56);
                AlbumArtBorder.Width = artSize;
                AlbumArtBorder.Height = artSize;
                UpdateMarquee(TitleCanvas, TitleText);
                UpdateMarquee(ArtistCanvas, ArtistText);
            }

            double targetLeft = bounds.LeftDip + (bounds.WidthDip - Width) / 2.0;
            if (double.IsNaN(Left) || Math.Abs(Left - targetLeft) > 0.5)
                Left = targetLeft;

            double minTop = bounds.TopDip + 8;
            double maxTop = Math.Max(minTop, bounds.TopDip + bounds.HeightDip - widgetHeight - 8);

            double targetTop;
            if (_settings.AutoPosition)
            {
                targetTop = bounds.TrayTopDip.HasValue
                    ? bounds.TrayTopDip.Value - widgetHeight - 10
                    : bounds.TopDip + bounds.HeightDip - _settings.AutoBottomMargin - widgetHeight;
            }
            else
            {
                targetTop = bounds.TopDip + _settings.CustomOffsetY;
            }

            double clampedTop = Math.Clamp(targetTop, minTop, maxTop);
            if (double.IsNaN(Top) || Math.Abs(Top - clampedTop) > 0.5)
                Top = clampedTop;
        }
        else
        {
            double targetHeight = bounds.HeightDip;
            double targetWidth = 294;

            if (double.IsNaN(Width) || Math.Abs(Width - targetWidth) > 0.5)
                Width = targetWidth;
            if (double.IsNaN(Height) || Math.Abs(Height - targetHeight) > 0.5)
                Height = targetHeight;

            double artSize = Math.Clamp(targetHeight - 16, 26, 36);
            if (double.IsNaN(AlbumArtBorder.Width) || Math.Abs(AlbumArtBorder.Width - artSize) > 0.5)
            {
                AlbumArtBorder.Width = artSize;
                AlbumArtBorder.Height = artSize;
            }

            double targetTop = bounds.TopDip;
            double minLeft = bounds.LeftDip;
            double maxLeft = Math.Max(minLeft, bounds.LeftDip + bounds.WidthDip - targetWidth);
            double targetLeft = _settings.AutoPosition
                ? bounds.LeftDip + _settings.HorizontalLeftMargin
                : bounds.LeftDip + _settings.CustomOffsetX;

            double clampedLeft = Math.Clamp(targetLeft, minLeft, maxLeft);
            if (double.IsNaN(Left) || Math.Abs(Left - clampedLeft) > 0.5)
                Left = clampedLeft;
            if (double.IsNaN(Top) || Math.Abs(Top - targetTop) > 0.5)
                Top = targetTop;
        }

        if (_hwnd != IntPtr.Zero && (justShown || TaskbarHelper.IsTaskbarAboveWindow(_hwnd)))
        {
            TaskbarHelper.EnsureTopMostNoActivate(_hwnd);
        }
    }

    private void ApplyLayoutMode(bool horizontal, TaskbarBounds bounds)
    {
        if (_isHorizontalLayout == horizontal)
            return;

        _isHorizontalLayout = horizontal;

        LayoutGrid.RowDefinitions.Clear();
        LayoutGrid.ColumnDefinitions.Clear();
        ControlsGrid.RowDefinitions.Clear();
        ControlsGrid.ColumnDefinitions.Clear();

        if (horizontal)
        {
            SizeToContent = SizeToContent.Manual;
            RootBorder.Padding = new Thickness(0);
            LayoutGrid.Margin = new Thickness(10, 0, 36, 4);
            ProgressBarContainer.Margin = new Thickness(10, 0, 36, 2);
            ArtGlowEllipse.Visibility = Visibility.Visible;

            LayoutGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            LayoutGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            LayoutGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            LayoutGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            LayoutGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            LayoutGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid.SetRow(AlbumArtBorder, 0);
            Grid.SetColumn(AlbumArtBorder, 0);
            AlbumArtBorder.VerticalAlignment = VerticalAlignment.Center;
            AlbumArtBorder.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
            AlbumArtBorder.Width = 32;
            AlbumArtBorder.Height = 32;
            AlbumArtBorder.CornerRadius = new CornerRadius(5);
            AlbumArtImageContainer.CornerRadius = new CornerRadius(5);

            Grid.SetRow(TextPanel, 0);
            Grid.SetColumn(TextPanel, 2);
            TextPanel.VerticalAlignment = VerticalAlignment.Center;
            TitleCanvas.Height = 16;
            TitleText.FontSize = 11;
            ArtistCanvas.Height = 14;
            ArtistCanvas.Margin = new Thickness(0);
            ArtistText.FontSize = 9.5;

            Grid.SetRow(ControlsGrid, 0);
            Grid.SetColumn(ControlsGrid, 4);
            ControlsGrid.VerticalAlignment = VerticalAlignment.Center;
            ControlsGrid.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;

            ControlsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ControlsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ControlsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2) });
            ControlsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ControlsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2) });
            ControlsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ControlsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2) });
            ControlsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid.SetRow(LikeBtn, 0);
            Grid.SetColumn(LikeBtn, 0);
            Grid.SetColumnSpan(LikeBtn, 1);
            LikeBtn.Width = 20;
            LikeBtn.Height = 20;

            Grid.SetRow(PrevBtn, 0);
            Grid.SetColumn(PrevBtn, 2);
            Grid.SetColumnSpan(PrevBtn, 1);
            PrevBtn.Width = 20;
            PrevBtn.Height = 20;

            Grid.SetRow(PlayPauseBtn, 0);
            Grid.SetColumn(PlayPauseBtn, 4);
            Grid.SetColumnSpan(PlayPauseBtn, 1);
            PlayPauseBtn.Width = 26;
            PlayPauseBtn.Height = 26;

            Grid.SetRow(NextBtn, 0);
            Grid.SetColumn(NextBtn, 6);
            Grid.SetColumnSpan(NextBtn, 1);
            NextBtn.Width = 20;
            NextBtn.Height = 20;
        }
        else
        {
            SizeToContent = SizeToContent.Height;
            Height = double.NaN;
            RootBorder.Padding = new Thickness(0);
            LayoutGrid.Margin = new Thickness(4, 6, 4, 8);
            ProgressBarContainer.Margin = new Thickness(6, 0, 6, 2);
            ArtGlowEllipse.Visibility = Visibility.Collapsed;

            LayoutGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            LayoutGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            LayoutGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            LayoutGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            LayoutGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            LayoutGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid.SetRow(AlbumArtBorder, 0);
            Grid.SetColumn(AlbumArtBorder, 0);
            AlbumArtBorder.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
            AlbumArtBorder.VerticalAlignment = VerticalAlignment.Center;
            AlbumArtBorder.CornerRadius = new CornerRadius(6);
            AlbumArtImageContainer.CornerRadius = new CornerRadius(6);

            Grid.SetRow(TextPanel, 2);
            Grid.SetColumn(TextPanel, 0);
            TextPanel.VerticalAlignment = VerticalAlignment.Top;
            TitleCanvas.Height = 15;
            TitleText.FontSize = 10.5;
            ArtistCanvas.Height = 14;
            ArtistCanvas.Margin = new Thickness(0, 2, 0, 0);
            ArtistText.FontSize = 9.5;

            Grid.SetRow(ControlsGrid, 4);
            Grid.SetColumn(ControlsGrid, 0);
            ControlsGrid.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
            ControlsGrid.VerticalAlignment = VerticalAlignment.Top;

            ControlsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ControlsGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(4) });
            ControlsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ControlsGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(4) });
            ControlsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ControlsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ControlsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            ControlsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid.SetRow(PlayPauseBtn, 0);
            Grid.SetColumn(PlayPauseBtn, 0);
            Grid.SetColumnSpan(PlayPauseBtn, 3);
            PlayPauseBtn.Width = 28;
            PlayPauseBtn.Height = 28;
            PlayPauseBtn.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;

            Grid.SetRow(PrevBtn, 2);
            Grid.SetColumn(PrevBtn, 0);
            Grid.SetColumnSpan(PrevBtn, 1);
            PrevBtn.Width = 18;
            PrevBtn.Height = 18;

            Grid.SetRow(NextBtn, 2);
            Grid.SetColumn(NextBtn, 2);
            Grid.SetColumnSpan(NextBtn, 1);
            NextBtn.Width = 18;
            NextBtn.Height = 18;

            Grid.SetRow(LikeBtn, 4);
            Grid.SetColumn(LikeBtn, 0);
            Grid.SetColumnSpan(LikeBtn, 3);
            LikeBtn.Width = 20;
            LikeBtn.Height = 20;
            LikeBtn.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            UpdateMarquee(TitleCanvas, TitleText);
            UpdateMarquee(ArtistCanvas, ArtistText);
            UpdateProgressBar();
        });
    }

    private void AnimateAmbientColor(WpfColor accent)
    {
        var duration = TimeSpan.FromMilliseconds(400);
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };

        static ColorAnimation MakeAnim(WpfColor to, TimeSpan dur, IEasingFunction easing) =>
            new(to, new Duration(dur)) { EasingFunction = easing };

        GradStop0.BeginAnimation(GradientStop.ColorProperty, MakeAnim(WpfColor.FromArgb(0x85, accent.R, accent.G, accent.B), duration, ease));
        GradStop1.BeginAnimation(GradientStop.ColorProperty, MakeAnim(WpfColor.FromArgb(0x58, accent.R, accent.G, accent.B), duration, ease));
        GradStop2.BeginAnimation(GradientStop.ColorProperty, MakeAnim(WpfColor.FromArgb(0x24, accent.R, accent.G, accent.B), duration, ease));
        GradStop3.BeginAnimation(GradientStop.ColorProperty, MakeAnim(WpfColor.FromArgb(0x08, accent.R, accent.G, accent.B), duration, ease));
        RadialStop0.BeginAnimation(GradientStop.ColorProperty, MakeAnim(WpfColor.FromArgb(0x66, accent.R, accent.G, accent.B), duration, ease));
        RadialStop1.BeginAnimation(GradientStop.ColorProperty, MakeAnim(WpfColor.FromArgb(0x00, accent.R, accent.G, accent.B), duration, ease));

        // Subtle bright accent on progress fill
        byte pr = (byte)Math.Min(255, accent.R + 90);
        byte pg = (byte)Math.Min(255, accent.G + 90);
        byte pb = (byte)Math.Min(255, accent.B + 90);
        ProgressFillBrush.BeginAnimation(WpfSolidColorBrush.ColorProperty, MakeAnim(WpfColor.FromArgb(0xE6, pr, pg, pb), duration, ease));
    }

    private void UpdateProgressBar()
    {
        if (!_latestState.HasSession || _latestState.Duration <= TimeSpan.Zero)
        {
            if (ProgressBarContainer.Visibility != Visibility.Collapsed)
                ProgressBarContainer.Visibility = Visibility.Collapsed;
            return;
        }

        if (ProgressBarContainer.Visibility != Visibility.Visible)
            ProgressBarContainer.Visibility = Visibility.Visible;

        double trackWidth = ProgressBarContainer.ActualWidth;
        if (trackWidth <= 0)
            return;

        TimeSpan elapsed = _latestState.Position;
        if (_latestState.IsPlaying)
        {
            TimeSpan delta = DateTimeOffset.UtcNow - _latestState.TimelineUpdatedAt;
            if (delta > TimeSpan.Zero)
                elapsed += delta;
        }

        double ratio = Math.Clamp(elapsed.TotalSeconds / _latestState.Duration.TotalSeconds, 0.0, 1.0);
        ProgressFill.Width = trackWidth * ratio;
    }

    private void UpdateLikeIcon()
    {
        LikeIcon.Data = _isLiked ? HeartFilledGeometry : HeartOutlineGeometry;
        LikeIcon.Fill = _isLiked ? LikedBrush : UnlikedBrush;
        LikeBtn.ToolTip = _isLiked ? "Quitar de Tus me gusta" : "Agregar a Tus me gusta";
    }

    private void UpdateMarquee(Canvas canvas, TextBlock textBlock)
    {
        textBlock.BeginAnimation(Canvas.LeftProperty, null);

        textBlock.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        double textWidth = textBlock.DesiredSize.Width;
        double fallbackWidth = _isHorizontalLayout == true ? 96 : 38;
        double canvasWidth = canvas.ActualWidth > 0 ? canvas.ActualWidth : fallbackWidth;

        if (textWidth <= canvasWidth)
        {
            double targetLeft = _isHorizontalLayout == true ? 0 : Math.Max(0, (canvasWidth - textWidth) / 2.0);
            Canvas.SetLeft(textBlock, targetLeft);
            return;
        }

        Canvas.SetLeft(textBlock, 0);
        double overflow = textWidth - canvasWidth + 4;
        double durationSeconds = Math.Clamp(overflow / 14.0, 2.5, 12.0);

        var anim = new DoubleAnimation
        {
            From = 0,
            To = -overflow,
            Duration = TimeSpan.FromSeconds(durationSeconds),
            BeginTime = TimeSpan.FromSeconds(1.5),
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };

        textBlock.BeginAnimation(Canvas.LeftProperty, anim);
    }

    private async void LikeBtn_Click(object sender, RoutedEventArgs e)
    {
        _isLiked = !_isLiked;
        UpdateLikeIcon();
        await _mediaService.ToggleLikeCurrentTrackAsync();
    }

    private async void PlayPauseBtn_Click(object sender, RoutedEventArgs e)
    {
        await _mediaService.TogglePlayPauseAsync();
    }

    private async void PrevBtn_Click(object sender, RoutedEventArgs e)
    {
        await _mediaService.PreviousAsync();
    }

    private async void NextBtn_Click(object sender, RoutedEventArgs e)
    {
        await _mediaService.NextAsync();
    }

    private void AlbumArt_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragMoved)
        {
            _mediaService.FocusSourceApp();
        }
    }

    private void RootBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject dep && IsInsideButton(dep))
            return;

        _isDragging = true;
        _dragMoved = false;
        _dragStartScreen = PointToScreen(e.GetPosition(this));
        _dragStartTop = Top;
        _dragStartLeft = Left;
        RootBorder.CaptureMouse();
    }

    private void RootBorder_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isDragging) return;

        var currentScreen = PointToScreen(e.GetPosition(this));
        var source = PresentationSource.FromVisual(this);

        if (_lastBounds is { IsVertical: false } hb)
        {
            double deltaX = currentScreen.X - _dragStartScreen.X;
            if (!_dragMoved && Math.Abs(deltaX) < 4)
                return;

            _dragMoved = true;
            double scaleX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
            double newLeft = _dragStartLeft + (deltaX * scaleX);
            double minLeft = hb.LeftDip;
            double maxLeft = Math.Max(minLeft, hb.LeftDip + hb.WidthDip - Width);
            Left = Math.Clamp(newLeft, minLeft, maxLeft);
            return;
        }

        double deltaY = currentScreen.Y - _dragStartScreen.Y;

        if (!_dragMoved && Math.Abs(deltaY) < 4)
            return;

        _dragMoved = true;

        double scaleY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;
        double newTop = _dragStartTop + (deltaY * scaleY);

        if (_lastBounds is { IsVertical: true } b)
        {
            double widgetHeight = ActualHeight > 0 ? ActualHeight : 140;
            double minTop = b.TopDip + 8;
            double maxTop = Math.Max(minTop, b.TopDip + b.HeightDip - widgetHeight - 8);
            newTop = Math.Clamp(newTop, minTop, maxTop);
        }

        Top = newTop;
    }

    private void RootBorder_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;

        _isDragging = false;
        RootBorder.ReleaseMouseCapture();

        if (_dragMoved && _lastBounds is { } b)
        {
            _settings.AutoPosition = false;
            if (b.IsVertical)
                _settings.CustomOffsetY = Top - b.TopDip;
            else
                _settings.CustomOffsetX = Left - b.LeftDip;
            SettingsService.Save(_settings);

            if (System.Windows.Application.Current is App app)
            {
                app.SyncAutoPosMenu(false);
            }
        }
    }

    private static bool IsInsideButton(DependencyObject obj)
    {
        while (obj is not null)
        {
            if (obj is System.Windows.Controls.Button)
                return true;
            obj = VisualTreeHelper.GetParent(obj);
        }
        return false;
    }
}
