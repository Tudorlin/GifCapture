using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using GifCapture.Base;
using GifCapture.Controls;
using GifCapture.Images;
using GifCapture.Models;
using GifCapture.Screen;
using GifCapture.Services;
using Point = System.Windows.Point;
using Window = System.Windows.Window;

namespace GifCapture.Windows
{
    public partial class RegionPickerWindow : Window
    {
        private readonly IWindow[] _windows;
        private readonly IPlatformServices _platformServices;
        private byte[] _pixelBytes;
        private int _pixelStride;
        private int _pixelWidth, _pixelHeight;
        private Predicate<IWindow> Predicate { get; set; }

        public RegionPickerWindow()
        {
            InitializeComponent();
            _platformServices = ServiceProvider.IPlatformServices;
            _windows = _platformServices
                .EnumerateAllWindows()
                .ToArray();

            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth;
            Height = SystemParameters.VirtualScreenHeight;

            UpdateBackground();
        }


        void UpdateBackground()
        {
            using (IBitmapImage b = ScreenShot.Capture())
            using (var bitmap = ToBitmap(b))
            {
                // Cache raw pixels once for O(1) color sampling during mouse move.
                var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
                var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    _pixelStride = data.Stride;
                    _pixelWidth = bitmap.Width;
                    _pixelHeight = bitmap.Height;
                    _pixelBytes = new byte[_pixelStride * _pixelHeight];
                    Marshal.Copy(data.Scan0, _pixelBytes, 0, _pixelBytes.Length);
                }
                finally
                {
                    bitmap.UnlockBits(data);
                }

                var bright = ToBitmapSource(bitmap);
                HighlightImg.Source = bright;
                BgImg.Source = Darken(bright);
            }
        }

        private static BitmapSource ToBitmapSource(IBitmapImage source)
        {
            if (source is DrawingImage drawing && drawing.Image is Bitmap image)
            {
                return ToBitmapSource(image);
            }
            using (var stream = new MemoryStream())
            {
                source.Save(stream, ImageFormat.Png);
                stream.Position = 0;
                return ToBitmapSource(new Bitmap(stream));
            }
        }

        private static BitmapSource ToBitmapSource(Bitmap bitmap)
        {
            var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
            var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int stride = data.Stride;
                var buffer = new byte[stride * bitmap.Height];
                Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);
                var result = BitmapSource.Create(bitmap.Width, bitmap.Height, 96, 96,
                    System.Windows.Media.PixelFormats.Bgra32, null, buffer, stride);
                result.Freeze();
                return result;
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
        }

        /// <summary>
        /// Pre-darken the whole screenshot once so no semi-transparent WPF overlays are needed
        /// during selection (which would force the window into slow software rendering).
        /// </summary>
        private static BitmapSource Darken(BitmapSource source)
        {
            int w = source.PixelWidth;
            int h = source.PixelHeight;
            var buffer = new byte[w * h * 4];
            source.CopyPixels(buffer, w * 4, 0);
            for (int i = 0; i < buffer.Length; i += 4)
            {
                buffer[i] = (byte)(buffer[i] * 0.45);
                buffer[i + 1] = (byte)(buffer[i + 1] * 0.45);
                buffer[i + 2] = (byte)(buffer[i + 2] * 0.45);
            }
            var result = BitmapSource.Create(w, h, 96, 96,
                System.Windows.Media.PixelFormats.Bgra32, null, buffer, w * 4);
            result.Freeze();
            return result;
        }

        private static Bitmap ToBitmap(IBitmapImage source)
        {
            if (source is DrawingImage drawing && drawing.Image is Bitmap image)
            {
                return new Bitmap(image);
            }
            using (var stream = new MemoryStream())
            {
                source.Save(stream, ImageFormat.Png);
                stream.Position = 0;
                return new Bitmap(stream);
            }
        }

        void CloseClick(object sender, RoutedEventArgs e)
        {
            _start = _end = null;
            Close();
        }

        void UpdateSizeDisplay(Rect? rect)
        {
            if (rect == null)
            {
                SizeTextBlock.Visibility = Visibility.Collapsed;
            }
            else
            {
                Rect r = rect.Value;
                SizeTextBlock.Text = $"{(int) r.Width} x {(int) r.Height}";
                SizeTextBlock.Margin = new Thickness(
                    r.Left + r.Width / 2 - SizeTextBlock.ActualWidth / 2,
                    r.Top + r.Height / 2 - SizeTextBlock.ActualHeight / 2,
                    0,
                    0);
                SizeTextBlock.Visibility = Visibility.Visible;
            }
        }

        void WindowMouseMove(object sender, MouseEventArgs e)
        {
            Point pos = e.GetPosition(RootGrid);
            UpdateCursorInfo(pos);

            if (_isDragging)
            {
                _end = pos;
                Rect? r = GetRegion();
                UpdateSizeDisplay(r);
                if (r == null)
                {
                    Unhighlight();
                    return;
                }
                HighlightRegion(r.Value);
            }
            else
            {
                System.Drawing.Point point = _platformServices.CursorPosition;
                _selectedWindow = _windows
                    .Where(w => Predicate?.Invoke(w) ?? true)
                    .FirstOrDefault(w => w.Rectangle.Contains(point));

                if (_selectedWindow == null)
                {
                    UpdateSizeDisplay(null);
                    Unhighlight();
                }
                else
                {
                    Rect? rect = GetSelectedWindowRectangle();
                    Debug.Assert(rect != null, nameof(rect) + " != null");
                    Rect r = rect.Value;
                    UpdateSizeDisplay(r);
                    HighlightRegion(r);
                }
            }
        }

        /// <summary>
        /// Show a small cursor-following window with screen coordinates and the pixel color (HEX/RGB).
        /// </summary>
        void UpdateCursorInfo(Point pos)
        {
            var cursor = _platformServices.CursorPosition;
            CursorCoordText.Text = $"X:{cursor.X}  Y:{cursor.Y}";

            string hex = "-- ----";
            string rgb = "RGB(-,-,-)";
            if (_pixelBytes != null)
            {
                int imgX = (int)Math.Round(pos.X / Math.Max(1.0, RootGrid.ActualWidth) * _pixelWidth);
                int imgY = (int)Math.Round(pos.Y / Math.Max(1.0, RootGrid.ActualHeight) * _pixelHeight);
                imgX = Math.Max(0, Math.Min(_pixelWidth - 1, imgX));
                imgY = Math.Max(0, Math.Min(_pixelHeight - 1, imgY));

                int offset = imgY * _pixelStride + imgX * 4;
                byte b = _pixelBytes[offset];
                byte g = _pixelBytes[offset + 1];
                byte r = _pixelBytes[offset + 2];
                hex = $"#{r:X2}{g:X2}{b:X2}";
                rgb = $"RGB({r},{g},{b})";
                ColorSwatch.Background = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromArgb(255, r, g, b));
            }
            CursorColorText.Text = hex + "  " + rgb;

            CursorInfo.Visibility = Visibility.Visible;
            double left = pos.X + 18;
            double top = pos.Y + 18;
            if (left + CursorInfo.ActualWidth > Width)
            {
                left = pos.X - CursorInfo.ActualWidth - 18;
            }
            if (top + CursorInfo.ActualHeight > Height)
            {
                top = pos.Y - CursorInfo.ActualHeight - 18;
            }
            Canvas.SetLeft(CursorInfo, left);
            Canvas.SetTop(CursorInfo, top);
        }

        Rect? GetSelectedWindowRectangle()
        {
            if (_selectedWindow == null)
            {
                return null;
            }

            var rect = _selectedWindow.Rectangle;
            return new Rect(
                -Left + rect.X / Dpi.X,
                -Top + rect.Y / Dpi.Y,
                rect.Width / Dpi.X,
                rect.Height / Dpi.Y);
        }

        bool _isDragging;
        Point? _start, _end;
        IWindow _selectedWindow;

        void WindowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _isDragging = true;
            _start = e.GetPosition(RootGrid);
            _end = null;
        }

        void WindowMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDragging)
                return;

            var current = e.GetPosition(RootGrid);

            if (current != _start)
            {
                _end = e.GetPosition(RootGrid);
            }
            else if (GetSelectedWindowRectangle() is Rect rect)
            {
                _start = rect.Location;
                _end = new Point(rect.Right, rect.Bottom);
            }

            Close();
        }

        /// <summary>
        /// 计算鼠标框选的区域
        /// </summary>
        Rect? GetRegion()
        {
            if (_start == null || _end == null)
            {
                return null;
            }

            Point end = _end.Value;
            Point start = _start.Value;

            if (end.X < start.X)
            {
                (start.X, end.X) = (end.X, start.X);
            }

            if (end.Y < start.Y)
            {
                (start.Y, end.Y) = (end.Y, start.Y);
            }

            double width = end.X - start.X;
            double height = end.Y - start.Y;

            if (width < 0.01 || height < 0.01)
            {
                return null;
            }

            return new Rect(start.X, start.Y, width, height);
        }

        private Rectangle? GetRegionScaled()
        {
            var rect = GetRegion();
            if (rect == null)
            {
                return null;
            }

            Rect r = rect.Value;
            return new Rectangle(
                (int) ((this.Left + r.X) * Dpi.X),
                (int) ((this.Top + r.Y) * Dpi.Y),
                (int) (r.Width * Dpi.X),
                (int) (r.Height * Dpi.Y));
        }

        public static Rectangle? PickRegion()
        {
            var picker = new RegionPickerWindow();
            picker.ShowDialog();
            return picker.GetRegionScaled();
        }

        void Unhighlight()
        {
            StripedBorder.Visibility = Visibility.Collapsed;
            HighlightImg.Clip = null;
        }

        void HighlightRegion(Rect region)
        {
            StripedBorder.Margin = new Thickness(region.X, region.Y, 0, 0);
            StripedBorder.Width = region.Width;
            StripedBorder.Height = region.Height;
            // Clip is applied on the render thread — no layout pass per mouse move.
            HighlightImg.Clip = new System.Windows.Media.RectangleGeometry(region);
            StripedBorder.Visibility = Visibility.Visible;
        }
    }
}