using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using AnimatedGif;
using GifCapture.Base;
using GifCapture.Gif;
using GifCapture.Images;
using GifCapture.Screen;
using GifCapture.Services;
using GifCapture.Utils;
using GifCapture.ViewModels;
using Rectangle = System.Drawing.Rectangle;
using Window = System.Windows.Window;

namespace GifCapture.Windows
{
    public partial class MainWindow : Window
    {
        public static MainWindow Instance { get; private set; }

        private readonly AppSettings _settings;
        private readonly HotkeyManager _hotkeyManager;
        private readonly Dictionary<string, Action> _hotkeyHandlers;

        public MainWindow()
        {
            Instance = this;
            InitializeComponent();

            _settings = AppSettings.Load();
            _settings.AutoStart = AutoStartService.IsEnabled();
            ApplySettingsToViewModel();
            UpdateAutoStartChecks(_settings.AutoStart);

            _hotkeyHandlers = new Dictionary<string, Action>
            {
                { AppSettings.CaptureWindow, () => CaptureWindow_OnClick(this, null) },
                { AppSettings.CaptureRegion, () => CaptureRegion_OnClick(this, null) },
                { AppSettings.CaptureScreen, () => CaptureScreen_OnClick(this, null) },
                { AppSettings.RecordWindow, () => GifWindow_OnClick(this, null) },
                { AppSettings.RecordRegion, () => GifRegion_OnClick(this, null) },
                { AppSettings.RecordScreen, () => GifScreen_OnClick(this, null) },
                { AppSettings.StopRecording, () => StopRecord_OnClick(this, null) }
            };

            _hotkeyManager = new HotkeyManager(this);
            SourceInitialized += MainWindow_SourceInitialized;
        }

        private void MainWindow_SourceInitialized(object sender, EventArgs e)
        {
            _hotkeyManager.Initialize(_settings, _hotkeyHandlers);
            ShowConflictsIfAny();
        }

        private void ApplyHotkeys()
        {
            _hotkeyManager.Apply(_settings, _hotkeyHandlers);
            ShowConflictsIfAny();
        }

        private void ShowConflictsIfAny()
        {
            if (_hotkeyManager.Conflicts.Count == 0)
            {
                return;
            }
            var lines = new List<string>();
            foreach (var action in _hotkeyManager.Conflicts)
            {
                lines.Add("• " + action + ": " +
                          (_settings.Hotkeys.TryGetValue(action, out var hk) ? hk : string.Empty));
            }
            MessageBox.Show(
                Properties.Resources.HotkeyConflictMessage + Environment.NewLine + Environment.NewLine +
                string.Join(Environment.NewLine, lines),
                Properties.Resources.HotkeyConflictTitle,
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private void ApplySettingsToViewModel()
        {
            if (DataContext is MainViewModel vm)
            {
                vm.DelayIndex = _settings.DelayIndex;
                vm.IncludeCursor = _settings.IncludeCursor;
                vm.Quality = _settings.Quality;
                vm.Fps = _settings.Fps;
            }
        }

        private void CaptureSettingsFromViewModel()
        {
            if (DataContext is MainViewModel vm)
            {
                _settings.DelayIndex = vm.DelayIndex;
                _settings.IncludeCursor = vm.IncludeCursor;
                _settings.Quality = vm.Quality;
                _settings.Fps = vm.Fps;
            }
        }

        private string SaveDirectory
        {
            get
            {
                var directory = string.IsNullOrWhiteSpace(_settings.SaveDirectory)
                    ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
                    : _settings.SaveDirectory;
                try
                {
                    Directory.CreateDirectory(directory);
                }
                catch
                {
                    // Fall back to Desktop if the configured folder is unusable.
                    directory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                }
                return directory;
            }
        }


        private async Task DelayAsync(int delayIndex)
        {
            switch (delayIndex)
            {
                case 0:
                    return;
                case 1:
                    await Task.Delay(2 * 1000);
                    break;
                case 2:
                    await Task.Delay(4 * 1000);
                    break;
                case 3:
                    await Task.Delay(6 * 1000);
                    break;
                case 4:
                    await Task.Delay(8 * 1000);
                    break;
            }
        }

        #region 截图

        private async void CaptureWindow_OnClick(object sender, RoutedEventArgs e)
        {
            if (DataContext is MainViewModel mainViewModel)
            {
                await DelayAsync(mainViewModel.DelayIndex);
                IWindow window = VideoSourcePickerWindow.PickWindow();
                if (window != null)
                {
                    var platformServices = ServiceProvider.IPlatformServices;
                    IBitmapImage bitmapImage = window.Handle == platformServices.DesktopWindow.Handle
                        ? ScreenShot.Capture(false)
                        : ScreenShot.Capture(window.Rectangle, mainViewModel.IncludeCursor);

                    if (bitmapImage != null)
                    {
                        Rectangle sourceRect = window.Handle == platformServices.DesktopWindow.Handle
                            ? platformServices.DesktopRectangle
                            : window.Rectangle;
                        await HandleCapturedImageAsync(bitmapImage, sourceRect);
                    }
                }
            }
        }

        private async void CaptureRegion_OnClick(object sender, RoutedEventArgs e)
        {
            if (DataContext is MainViewModel mainViewModel)
            {
                await DelayAsync(mainViewModel.DelayIndex);
                Rectangle? region = RegionPickerWindow.PickRegion();
                if (region != null)
                {
                    await HandleCapturedImageAsync(
                        ScreenShot.Capture(region.Value, mainViewModel.IncludeCursor), region.Value);
                }
            }
        }

        private async void CaptureScreen_OnClick(object sender, RoutedEventArgs e)
        {
            if (DataContext is MainViewModel mainViewModel)
            {
                await DelayAsync(mainViewModel.DelayIndex);
                IScreen screen = ScreenPickerWindow.PickScreen();
                if (screen != null)
                {
                    IBitmapImage img = ScreenShot.Capture(screen.Rectangle, mainViewModel.IncludeCursor);
                    await HandleCapturedImageAsync(img, screen.Rectangle);
                }
            }
        }

        /// <summary>
        /// Optionally opens the annotation editor, then applies the save/clipboard setting.
        /// Ownership of bmp is transferred to this method.
        /// </summary>
        private async Task HandleCapturedImageAsync(IBitmapImage bmp, Rectangle sourceRect)
        {
            if (bmp == null)
            {
                return;
            }

            if (_settings.EnableEditor)
            {
                var editor = new ScreenshotEditorWindow(bmp, sourceRect);
                if (editor.ShowDialog() == true && editor.Result != null)
                {
                    if (editor.Action == ScreenshotEditorWindow.EditorAction.SaveToFile)
                    {
                        await SaveScreenShotToFileAsync(editor.Result);
                    }
                    else
                    {
                        CopyToClipboard(editor.Result);
                    }
                }
                // ScreenshotEditorWindow disposes the source bitmap in its constructor.
                return;
            }

            // Editor disabled: always copy to the clipboard, silently.
            CopyToClipboard(bmp);
        }

        /// <summary>
        /// Copy the screenshot to the clipboard without showing a notification.
        /// Falls back to saving a file if the clipboard is unavailable.
        /// </summary>
        private void CopyToClipboard(IBitmapImage bmp)
        {
            if (bmp == null)
            {
                return;
            }
            if (!TryCopyToClipboard(bmp))
            {
                // Best effort: save to file so the capture is not lost.
                _ = SaveScreenShotToFileAsync(bmp, Properties.Resources.ClipboardFailed);
                return;
            }
            bmp.Dispose();
        }

        private async Task SaveScreenShotToFileAsync(IBitmapImage bmp, string prefix = null)
        {
            if (bmp == null)
            {
                return;
            }
            await Task.Run(() =>
            {
                string directory = SaveDirectory;
                string date = DateTime.Now.ToString("yyyy-MM-dd-HH-mm-ss");
                string file = Path.Combine(directory, $"{date}.png");
                try
                {
                    bmp.Save(file, ImageFormat.Png);
                }
                finally
                {
                    bmp.Dispose();
                }
                var args = new Dictionary<string, string> { { "imagePath", file } };
                var message = (prefix != null ? prefix + Environment.NewLine : string.Empty)
                              + Properties.Resources.SavedPath + file;
                NotificationsService.Notice(Properties.Resources.ScreenshotSaved, message, file, args);
            });
        }

        private bool TryCopyToClipboard(IBitmapImage bmp)
        {
            try
            {
                using (var stream = new MemoryStream())
                {
                    bmp.Save(stream, ImageFormat.Png);
                    stream.Position = 0;
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.StreamSource = stream;
                    image.EndInit();
                    image.Freeze();
                    Clipboard.SetImage(image);
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        #endregion

        #region 录屏

        private RecordBarWindow _barWindow = null;
        private CancellationTokenSource _cts = null;

        public async void GifWindow_OnClick(object sender, RoutedEventArgs e)
        {
            if (DataContext is MainViewModel mainViewModel)
            {
                if (!mainViewModel.Recoding)
                {
                    if (_cts != null)
                    {
                        _cts.Cancel();
                        _cts.Dispose();
                    }

                    await DelayAsync(mainViewModel.DelayIndex);
                    IWindow target = VideoSourcePickerWindow.PickWindow();
                    if (target == null)
                    {
                        return;
                    }

                    Rectangle rectangle = target.Rectangle;
                    string desktop = SaveDirectory;
                    string date = DateTime.Now.ToString("yyyy-MM-dd-HH-mm-ss");
                    string file = Path.Combine(desktop, $"{date}.gif");
                    _cts = new CancellationTokenSource();
                    mainViewModel.Recoding = true;
                    mainViewModel.ElapsedSeconds = 0;
                    _barWindow?.Close();
                    _barWindow = new RecordBarWindow(mainViewModel, rectangle);
                    _barWindow.Show();
                    await Task.Run(() => { ToRecordFaster(rectangle, file, 1000 / mainViewModel.Fps, _cts.Token, mainViewModel); });
                }
            }
        }

        public async void GifRegion_OnClick(object sender, RoutedEventArgs e)
        {
            if (DataContext is MainViewModel mainViewModel)
            {
                if (!mainViewModel.Recoding)
                {
                    if (_cts != null)
                    {
                        _cts.Cancel();
                        _cts.Dispose();
                    }

                    await DelayAsync(mainViewModel.DelayIndex);
                    Rectangle? rectangle = RegionPickerWindow.PickRegion();
                    if (rectangle == null)
                        return;
                    string desktop = SaveDirectory;
                    string date = DateTime.Now.ToString("yyyy-MM-dd-HH-mm-ss");
                    string file = Path.Combine(desktop, $"{date}.gif");
                    _cts = new CancellationTokenSource();
                    mainViewModel.Recoding = true;
                    mainViewModel.ElapsedSeconds = 0;
                    _barWindow?.Close();
                    _barWindow = new RecordBarWindow(mainViewModel, rectangle.Value);
                    _barWindow.Show();
                    await Task.Run(() => ToRecordFaster(rectangle.Value, file, 1000 / mainViewModel.Fps, _cts.Token, mainViewModel));
                }
            }
        }

        public async void GifScreen_OnClick(object sender, RoutedEventArgs e)
        {
            if (DataContext is MainViewModel mainViewModel)
            {
                if (!mainViewModel.Recoding)
                {
                    if (_cts != null)
                    {
                        _cts.Cancel();
                        _cts.Dispose();
                    }

                    await DelayAsync(mainViewModel.DelayIndex);
                    IScreen target = ScreenPickerWindow.PickScreen();
                    if (target == null)
                    {
                        return;
                    }

                    Rectangle rectangle = target.Rectangle;
                    string desktop = SaveDirectory;
                    string date = DateTime.Now.ToString("yyyy-MM-dd-HH-mm-ss");
                    string file = Path.Combine(desktop, $"{date}.gif");
                    _cts = new CancellationTokenSource();
                    mainViewModel.Recoding = true;
                    mainViewModel.ElapsedSeconds = 0;
                    _barWindow?.Close();
                    _barWindow = new RecordBarWindow(mainViewModel, rectangle);
                    _barWindow.Show();
                    await Task.Run(() => ToRecordFaster(rectangle, file, 1000 / mainViewModel.Fps, _cts.Token, mainViewModel));
                }
            }
        }

        static void Sleep(int ms)
        {
            var sw = Stopwatch.StartNew();
            var sleepMs = ms - 16;
            if (sleepMs > 0)
            {
                Thread.Sleep(sleepMs);
            }

            while (sw.ElapsedMilliseconds < ms)
            {
                Thread.SpinWait(1);
            }
        }

        /// <summary>
        /// 占用大内存，帧率保证
        /// </summary>
        /// <param name="rectangle"></param>
        /// <param name="gifPath"></param>
        /// <param name="DELAY"></param>
        /// <param name="ct"></param>
        /// <param name="mainViewModel"></param>
        void ToRecordSlower(Rectangle rectangle, string gifPath, int DELAY, CancellationToken ct, MainViewModel mainViewModel)
        {
            IBitmapImage bitmapImage = ScreenShot.Capture(rectangle);
            string tempPath = System.IO.Path.GetTempPath();
            string date = DateTime.Now.ToString("yyyy-MM-dd-HH-mm-ss");
            string imagePath = Path.Combine(tempPath, $"{date}.png");
            bitmapImage.Save(imagePath, ImageFormat.Png);
            bitmapImage.Dispose();

            BlockingCollection<GifFrame> bitmaps = new BlockingCollection<GifFrame>(1000);
            Task task1 = Task.Run(() =>
            {
                int delay = DELAY;
                Stopwatch sw = new Stopwatch();
                sw.Start();
                using (RectangleProvider provider = new RectangleProvider(rectangle, mainViewModel.IncludeCursor))
                {
                    TimeSpan prev = sw.Elapsed;
                    while (!ct.IsCancellationRequested)
                    {
                        delay = DELAY;
                        var curr = sw.Elapsed;
                        int usedt = (int) (curr - prev).TotalMilliseconds;
                        if (usedt < delay)
                        {
                            int a = delay - usedt;
                            Sleep(a);
                        }
                        else
                        {
                            delay = usedt;
                        }

                        prev = curr;
                        Bitmap img = provider.Capture();

                        bitmaps.Add(new GifFrame()
                        {
                            Bitmap = img, Delay = delay
                        });

                        Dispatcher.Invoke(() => { mainViewModel.ElapsedSeconds = (int) sw.Elapsed.TotalSeconds; });
                    }

                    // Let consumer know we are done.
                    bitmaps.CompleteAdding();
                }

                sw.Stop();
            }, ct);

            Task task2 = Task.Run(() =>
            {
                using (var gifCreator = AnimatedGif.AnimatedGif.Create(gifPath, DELAY))
                {
                    while (!bitmaps.IsCompleted)
                    {
                        GifFrame frame = null;
                        try
                        {
                            frame = bitmaps.Take();
                        }
                        catch (InvalidOperationException)
                        {
                            //ignore
                        }

                        if (frame != null)
                        {
                            Debug.WriteLine($"DELAY={DELAY},delay={frame.Delay}ms");
                            gifCreator.AddFrame(frame.Bitmap, delay: frame.Delay, quality: mainViewModel.Quality == 0 ? GifQuality.Bit8 : GifQuality.Bit4);
                            // gifCreator.AddFrame(frame.Bitmap, delay: frame.Delay);
                            frame.Bitmap.Dispose();
                        }
                    }
                }

                mainViewModel.Recoding = false;
                Dictionary<string, string> args = new Dictionary<string, string>();
                args.Add("imagePath", gifPath);
                NotificationsService.Notice(Properties.Resources.RecordingSaved, $"{Properties.Resources.SavedPath}{gifPath}", imagePath, args);
            }, ct);

            Task.WaitAll(task1, task2);
        }

        /// <summary>
        /// 不占用内存，但是帧率无法保证
        /// </summary>
        /// <param name="rectangle"></param>
        /// <param name="gifPath"></param>
        /// <param name="DELAY"></param>
        /// <param name="ct"></param>
        /// <param name="mainViewModel"></param>
        void ToRecordFaster(Rectangle rectangle, string gifPath, int DELAY, CancellationToken ct, MainViewModel mainViewModel)
        {
            IBitmapImage bitmapImage = ScreenShot.Capture(rectangle);
            string tempPath = System.IO.Path.GetTempPath();
            string date = DateTime.Now.ToString("yyyy-MM-dd-HH-mm-ss");
            string imagePath = Path.Combine(tempPath, $"{date}.png");
            bitmapImage.Save(imagePath, ImageFormat.Png);
            bitmapImage.Dispose();


            Task task1 = Task.Run(() =>
            {
                int delay = DELAY;
                Stopwatch sw = new Stopwatch();
                sw.Start();
                using (var gifCreator = AnimatedGif.AnimatedGif.Create(gifPath, DELAY))
                {
                    using (var provider = new RectangleProvider(rectangle, mainViewModel.IncludeCursor))
                    {
                        TimeSpan prev = sw.Elapsed;
                        while (!ct.IsCancellationRequested)
                        {
                            delay = DELAY;
                            var curr = sw.Elapsed;
                            int usedt = (int) (curr - prev).TotalMilliseconds;
                            if (usedt < delay)
                            {
                                int a = delay - usedt;
                                Sleep(a);
                            }
                            else
                            {
                                delay = usedt;
                            }

                            prev = curr;
                            Bitmap img = provider.Capture();
                            Debug.WriteLine($"DELAY={DELAY},delay={delay}ms");
                            gifCreator.AddFrame(img, delay: delay, quality: mainViewModel.Quality == 0 ? GifQuality.Bit8 : GifQuality.Bit4);
                            img.Dispose();
                            Dispatcher.Invoke(() => { mainViewModel.ElapsedSeconds = (int) sw.Elapsed.TotalSeconds; });
                        }
                    }
                }

                sw.Stop();
                mainViewModel.Recoding = false;
                Dictionary<string, string> args = new Dictionary<string, string>();
                args.Add("imagePath", gifPath);
                NotificationsService.Notice("录屏已保存", $"保存位置：{gifPath}", imagePath, args);
            }, ct);


            Task.WaitAll(task1);
        }


        public void StopRecord_OnClick(object sender, RoutedEventArgs e)
        {
            if (DataContext is MainViewModel mainViewModel)
            {
                if (mainViewModel.Recoding && _cts != null)
                {
                    _cts.Cancel();
                    _cts.Dispose();
                    _cts = null;
                    _barWindow?.Close();
                    _barWindow = null;
                }
            }
        }

        #endregion

        void SystemTray_TrayMouseDoubleClick(object sender, RoutedEventArgs args)
        {
            if (Visibility == Visibility.Visible)
            {
                Hide();
            }
            else
            {
                this.ShowAndFocus();
            }
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (!_toExit)
            {
                e.Cancel = true;
                Hide();
            }
        }

        private bool _toExit = false;

        public void MenuExit_Click(object sender, RoutedEventArgs e)
        {
            CaptureSettingsFromViewModel();
            _settings.Save();
            _hotkeyManager.Dispose();
            _toExit = true;
            Close();
        }

        private void MenuSettings_OnClick(object sender, RoutedEventArgs e)
        {
            CaptureSettingsFromViewModel();
            var working = _settings.Clone();
            var window = new SettingsWindow(working)
            {
                Owner = this
            };
            if (window.ShowDialog() == true)
            {
                var previousAutoStart = _settings.AutoStart;
                _settings.AutoStart = working.AutoStart;
                _settings.EnableEditor = working.EnableEditor;
                _settings.SaveDirectory = working.SaveDirectory;
                foreach (var action in AppSettings.HotkeyActions)
                {
                    _settings.Hotkeys[action] = working.Hotkeys[action];
                }
                _settings.Save();
                UpdateAutoStartChecks(_settings.AutoStart);

                if (previousAutoStart != _settings.AutoStart)
                {
                    TryApplyAutoStart(_settings.AutoStart);
                }
                ApplyHotkeys();
            }
        }

        private void MenuAutoStart_OnClick(object sender, RoutedEventArgs e)
        {
            var enabled = sender is MenuItem item && item.IsChecked;
            TryApplyAutoStart(enabled);
            _settings.AutoStart = AutoStartService.IsEnabled();
            _settings.Save();
            UpdateAutoStartChecks(_settings.AutoStart);
        }

        private void TryApplyAutoStart(bool enabled)
        {
            try
            {
                AutoStartService.SetEnabled(enabled);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, Properties.Resources.AutoStart,
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void UpdateAutoStartChecks(bool enabled)
        {
            AutoStartMenuItem.IsChecked = enabled;
            TrayAutoStartMenuItem.IsChecked = enabled;
        }

        private void MenuOpenSaveFolder_OnClick(object sender, RoutedEventArgs e)
        {
            var directory = SaveDirectory;
            Process.Start(new ProcessStartInfo
            {
                FileName = directory,
                UseShellExecute = true
            });
        }

        private void MenuAbout_OnClick(object sender, RoutedEventArgs e)
        {
            MessageBox.Show(this, Properties.Resources.AboutMessage,
                Properties.Resources.AboutTitle, MessageBoxButton.OK, MessageBoxImage.Information);
        }

        protected override void OnClosed(EventArgs e)
        {
            _hotkeyManager.Dispose();
            base.OnClosed(e);
        }

        private void GitHubHyperlink_OnClick(object sender, RoutedEventArgs e)
        {
            Process process = new Process();
            process.StartInfo = new ProcessStartInfo(@"https://github.com/chenjing1294/GifCapture")
            {
                UseShellExecute = true
            };
            process.Start();
        }

        private void WebSiteHyperlink_OnClick(object sender, RoutedEventArgs e)
        {
            Process process = new Process();
            process.StartInfo = new ProcessStartInfo(Properties.Resources.WebSite)
            {
                UseShellExecute = true
            };
            process.Start();
        }

        private void TudorlinHyperlink_OnClick(object sender, RoutedEventArgs e)
        {
            Process process = new Process();
            process.StartInfo = new ProcessStartInfo(@"https://github.com/Tudorlin")
            {
                UseShellExecute = true
            };
            process.Start();
        }
    }
}