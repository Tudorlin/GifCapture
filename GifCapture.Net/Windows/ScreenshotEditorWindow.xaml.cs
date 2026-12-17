using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Shapes;
using GifCapture.Images;
using GifCapture.Models;
using GifCapture.Screen;
using GifCapture.Services;
using Brush = System.Windows.Media.Brush;
using Pen = System.Drawing.Pen;
using Point = System.Windows.Point;
using Rectangle = System.Drawing.Rectangle;
using WpfRectangle = System.Windows.Shapes.Rectangle;
using Window = System.Windows.Window;
using WpfCanvas = System.Windows.Controls.Canvas;
using WpfPixelFormat = System.Windows.Media.PixelFormat;
using WpfBrushes = System.Windows.Media.Brushes;
using ImgPixelFormat = System.Drawing.Imaging.PixelFormat;
using GifDrawingImage = GifCapture.Images.DrawingImage;

namespace GifCapture.Windows
{
    /// <summary>
    /// Screenshot editor with the capture kept at its original screen position.
    /// Drawing uses lightweight vector previews; bitmap changes are committed once per stroke.
    /// </summary>
    public partial class ScreenshotEditorWindow : Window
    {
        private enum Tool { Rect, Ellipse, Arrow, Pen, Mosaic }

        private readonly Rectangle _sourceRect;      // physical screen pixels
        private Bitmap _bitmap;                       // working bitmap (physical pixels)
        private WriteableBitmap _display;
        private readonly List<Bitmap> _undo = new List<Bitmap>();
        private readonly List<Point> _points = new List<Point>();
        private readonly List<Shape> _preview = new List<Shape>();
        private Tool _tool = Tool.Rect;
        private System.Drawing.Color _drawColor = System.Drawing.Color.FromArgb(255, 229, 57, 53);
        private Point? _start;
        private bool _drawing;

        // Image placement in window (DIP) and its pixel size.
        private double _imgLeft, _imgTop, _imgWidth, _imgHeight;

        private const int MaxUndo = 30;
        private const int MosaicBlock = 12;

        public enum EditorAction { Cancel, SaveToClipboard, SaveToFile }

        public IBitmapImage Result { get; private set; }
        public EditorAction Action { get; private set; } = EditorAction.Cancel;

        public ScreenshotEditorWindow(IBitmapImage source, Rectangle sourceRect)
        {
            InitializeComponent();
            _sourceRect = sourceRect;
            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth;
            Height = SystemParameters.VirtualScreenHeight;

            _bitmap = ToArgbBitmap(source);
            source.Dispose();

            SetupImagePosition();
            SetupPalette();
            SetupDisplay();
            RefreshDisplay(_bitmap);
            Loaded += (_, __) => PositionToolbar();
        }

        /// <summary>
        /// Place the toolbar just below and right-aligned to the captured region.
        /// Falls back above the region when there isn't room below (e.g. near screen bottom).
        /// </summary>
        private void PositionToolbar()
        {
            Toolbar.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = Toolbar.DesiredSize.Width;
            double h = Toolbar.DesiredSize.Height;

            double left = _imgLeft + _imgWidth - w;
            double top = _imgTop + _imgHeight + 8;
            if (top + h > Height)
            {
                top = _imgTop - h - 8;
            }

            left = Math.Max(4, Math.Min(left, Width - w - 4));
            top = Math.Max(4, Math.Min(top, Height - h - 4));
            Toolbar.Margin = new Thickness(left, top, 0, 0);
        }

        private static Bitmap ToArgbBitmap(IBitmapImage source)
        {
            // Fast path: all screenshots in this app are DrawingImage wrapping a System.Drawing.Image.
            if (source is GifCapture.Images.DrawingImage drawing && drawing.Image is System.Drawing.Image image)
            {
                var copy = new Bitmap(image.Width, image.Height, ImgPixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(copy))
                {
                    g.DrawImage(image, 0, 0, image.Width, image.Height);
                }
                return copy;
            }

            // Fallback for other IBitmapImage implementations.
            using (var stream = new MemoryStream())
            {
                source.Save(stream, ImageFormat.Png);
                stream.Position = 0;
                using (var loaded = new Bitmap(stream))
                {
                    var copy = new Bitmap(loaded.Width, loaded.Height, ImgPixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(copy))
                    {
                        g.DrawImage(loaded, 0, 0, loaded.Width, loaded.Height);
                    }
                    return copy;
                }
            }
        }

        private void SetupImagePosition()
        {
            // sourceRect is in physical pixels; window coordinates are DIP.
            _imgLeft = _sourceRect.X / Dpi.X - Left;
            _imgTop = _sourceRect.Y / Dpi.Y - Top;
            _imgWidth = _bitmap.Width / Dpi.X;
            _imgHeight = _bitmap.Height / Dpi.Y;

            WpfCanvas.SetLeft(EditorImage, _imgLeft);
            WpfCanvas.SetTop(EditorImage, _imgTop);
            EditorImage.Width = _imgWidth;
            EditorImage.Height = _imgHeight;
        }

        private static readonly string[] PaletteColors =
        {
            "#E53935", "#D81B60", "#8E24AA", "#5E35B1", "#3949AB", "#1E88E5",
            "#039BE5", "#00ACC1", "#00897B", "#43A047", "#C0CA33", "#FDD835",
            "#FFB300", "#FB8C00", "#F4511E", "#795548", "#9E9E9E", "#616161",
            "#FFFFFF", "#000000"
        };

        private void SetupPalette()
        {
            foreach (var hex in PaletteColors)
            {
                var swatch = new Border
                {
                    Width = 20, Height = 20, CornerRadius = new CornerRadius(3),
                    Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex)),
                    BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 170, 170, 170)),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(2),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    ToolTip = hex
                };
                swatch.MouseLeftButtonUp += (_, __) => SelectColor(hex);
                Palette.Items.Add(swatch);
            }
        }

        private void SelectColor(string hex)
        {
            try
            {
                var media = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
                _drawColor = System.Drawing.Color.FromArgb(media.A, media.R, media.G, media.B);
                HexTextBox.Text = hex;
                var swatch = ColorToggle.Template.FindName("Swatch", ColorToggle) as Border;
                if (swatch != null)
                {
                    swatch.Background = new SolidColorBrush(media);
                }
                ColorPopup.IsOpen = false;
                ColorToggle.IsChecked = false;
            }
            catch
            {
                // Ignore invalid color strings.
            }
        }

        private void ColorToggle_Checked(object sender, RoutedEventArgs e)
        {
            ColorPopup.IsOpen = true;
        }

        private void ColorToggle_Unchecked(object sender, RoutedEventArgs e)
        {
            ColorPopup.IsOpen = false;
        }

        private void HexOk_Click(object sender, RoutedEventArgs e)
        {
            SelectColor(HexTextBox.Text.Trim());
        }

        private void SetupDisplay()
        {
            _display = new WriteableBitmap(_bitmap.Width, _bitmap.Height, 96, 96,
                PixelFormats.Bgra32, null);
            EditorImage.Source = _display;
        }

        private void RefreshDisplay(Bitmap bitmap)
        {
            if (_display == null)
            {
                return;
            }
            var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
            var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, ImgPixelFormat.Format32bppArgb);
            try
            {
                int stride = data.Stride;
                var buffer = new byte[stride * bitmap.Height];
                Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);
                _display.WritePixels(new Int32Rect(0, 0, bitmap.Width, bitmap.Height),
                    buffer, stride, 0, 0);
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
        }

        // Convert a canvas point (DIP) to a bitmap pixel.
        private Point ToBitmapPoint(Point canvasPoint)
        {
            double x = (canvasPoint.X - _imgLeft) / Math.Max(1.0, _imgWidth) * _bitmap.Width;
            double y = (canvasPoint.Y - _imgTop) / Math.Max(1.0, _imgHeight) * _bitmap.Height;
            return new Point(
                Math.Max(0, Math.Min(_bitmap.Width, x)),
                Math.Max(0, Math.Min(_bitmap.Height, y)));
        }

        private bool IsOnImage(Point canvasPoint)
        {
            return canvasPoint.X >= _imgLeft && canvasPoint.X <= _imgLeft + _imgWidth &&
                   canvasPoint.Y >= _imgTop && canvasPoint.Y <= _imgTop + _imgHeight;
        }

        private void Tool_Changed(object sender, RoutedEventArgs e)
        {
            if (RectTool.IsChecked == true) _tool = Tool.Rect;
            else if (EllipseTool.IsChecked == true) _tool = Tool.Ellipse;
            else if (ArrowTool.IsChecked == true) _tool = Tool.Arrow;
            else if (PenTool.IsChecked == true) _tool = Tool.Pen;
            else if (MosaicTool.IsChecked == true) _tool = Tool.Mosaic;
        }

        private System.Windows.Media.Color CurrentMediaColor()
        {
            return System.Windows.Media.Color.FromArgb(_drawColor.A, _drawColor.R, _drawColor.G, _drawColor.B);
        }

        private void Canvas_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left)
            {
                return;
            }
            var canvasPoint = e.GetPosition(OverlayCanvas);
            if (!IsOnImage(canvasPoint))
            {
                Cancel_OnClick(sender, e);
                return;
            }

            _drawing = true;
            _start = canvasPoint;
            _points.Clear();
            _points.Add(ToBitmapPoint(canvasPoint));
            OverlayCanvas.CaptureMouse();
            CreatePreview();
            UpdatePreview(canvasPoint);
        }

        private void Canvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_drawing || _start == null)
            {
                return;
            }
            var canvasPoint = e.GetPosition(OverlayCanvas);
            if (_tool == Tool.Pen)
            {
                _points.Add(ToBitmapPoint(canvasPoint));
            }
            UpdatePreview(canvasPoint);
        }

        private void Canvas_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_drawing || _start == null)
            {
                return;
            }
            _drawing = false;
            OverlayCanvas.ReleaseMouseCapture();
            var canvasPoint = e.GetPosition(OverlayCanvas);
            var endPixel = ToBitmapPoint(canvasPoint);
            var startPixel = ToBitmapPoint(_start.Value);

            RemovePreview();

            // A plain click (or a drag of only a few pixels) must not leave a stray mark.
            double dx = endPixel.X - startPixel.X;
            double dy = endPixel.Y - startPixel.Y;
            double distance = Math.Sqrt(dx * dx + dy * dy);
            bool meaningful = _tool == Tool.Pen
                ? _points.Count >= 3
                : distance >= 6;

            if (meaningful)
            {
                SaveUndo();
                CommitStroke(startPixel, endPixel);
                RefreshDisplay(_bitmap);
            }

            _points.Clear();
            _start = null;
        }

        private void CreatePreview()
        {
            var brush = new SolidColorBrush(CurrentMediaColor());
            var thickness = 3;
            switch (_tool)
            {
                case Tool.Rect:
                case Tool.Ellipse:
                case Tool.Mosaic:
                    Shape shape = _tool == Tool.Ellipse
                        ? (Shape)new Ellipse()
                        : new WpfRectangle();
                    shape.Stroke = _tool == Tool.Mosaic ? WpfBrushes.Gray : brush;
                    shape.StrokeThickness = thickness;
                    shape.StrokeDashArray = _tool == Tool.Mosaic ? new DoubleCollection { 4, 2 } : null;
                    shape.Fill = WpfBrushes.Transparent;
                    shape.IsHitTestVisible = false;
                    _preview.Add(shape);
                    OverlayCanvas.Children.Add(shape);
                    break;
                case Tool.Arrow:
                    var line = new Line
                    {
                        Stroke = brush, StrokeThickness = thickness, IsHitTestVisible = false
                    };
                    _preview.Add(line);
                    OverlayCanvas.Children.Add(line);
                    break;
                case Tool.Pen:
                    var poly = new Polyline
                    {
                        Stroke = brush, StrokeThickness = thickness,
                        StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false
                    };
                    _preview.Add(poly);
                    OverlayCanvas.Children.Add(poly);
                    break;
            }
        }

        private void UpdatePreview(Point canvasPoint)
        {
            if (_start == null || _preview.Count == 0)
            {
                return;
            }
            var a = _start.Value;
            var b = canvasPoint;
            double x = Math.Min(a.X, b.X);
            double y = Math.Min(a.Y, b.Y);
            double w = Math.Abs(a.X - b.X);
            double h = Math.Abs(a.Y - b.Y);

            switch (_tool)
            {
                case Tool.Rect:
                case Tool.Ellipse:
                case Tool.Mosaic:
                    var shape = _preview[0];
                    WpfCanvas.SetLeft(shape, x);
                    WpfCanvas.SetTop(shape, y);
                    shape.Width = w;
                    shape.Height = h;
                    break;
                case Tool.Arrow:
                    var line = (Line)_preview[0];
                    line.X1 = a.X; line.Y1 = a.Y;
                    line.X2 = b.X; line.Y2 = b.Y;
                    break;
                case Tool.Pen:
                    var poly = (Polyline)_preview[0];
                    var pts = new PointCollection();
                    foreach (var p in _points)
                    {
                        pts.Add(new Point(
                            _imgLeft + p.X / Math.Max(1.0, _bitmap.Width) * _imgWidth,
                            _imgTop + p.Y / Math.Max(1.0, _bitmap.Height) * _imgHeight));
                    }
                    poly.Points = pts;
                    break;
            }
        }

        private void RemovePreview()
        {
            foreach (var shape in _preview)
            {
                OverlayCanvas.Children.Remove(shape);
            }
            _preview.Clear();
        }

        private void SaveUndo()
        {
            if (_undo.Count >= MaxUndo)
            {
                _undo[0].Dispose();
                _undo.RemoveAt(0);
            }
            _undo.Add((Bitmap)_bitmap.Clone());
        }

        private void CommitStroke(Point from, Point to)
        {
            switch (_tool)
            {
                case Tool.Rect:
                case Tool.Ellipse:
                    var rect = Normalize(from, to);
                    if (rect.Width < 1 || rect.Height < 1) return;
                    using (var g = Graphics.FromImage(_bitmap))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        using (var pen = new Pen(_drawColor, 3f))
                        {
                            if (_tool == Tool.Rect) g.DrawRectangle(pen, rect);
                            else g.DrawEllipse(pen, rect);
                        }
                    }
                    break;
                case Tool.Arrow:
                    DrawArrow(from, to);
                    break;
                case Tool.Pen:
                    DrawPen();
                    break;
                case Tool.Mosaic:
                    ApplyMosaic(Normalize(from, to));
                    break;
            }
        }

        private static Rectangle Normalize(Point a, Point b)
        {
            return new Rectangle(
                (int)Math.Min(a.X, b.X), (int)Math.Min(a.Y, b.Y),
                (int)Math.Abs(a.X - b.X), (int)Math.Abs(a.Y - b.Y));
        }

        private void DrawPen()
        {
            if (_points.Count < 2) return;
            using (var g = Graphics.FromImage(_bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(_drawColor, 3f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    var pts = new System.Drawing.Point[_points.Count];
                    for (var i = 0; i < _points.Count; i++)
                    {
                        pts[i] = new System.Drawing.Point((int)_points[i].X, (int)_points[i].Y);
                    }
                    g.DrawLines(pen, pts);
                }
            }
        }

        private void DrawArrow(Point from, Point to)
        {
            using (var g = Graphics.FromImage(_bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(_drawColor, 3f))
                {
                    var p1 = new System.Drawing.Point((int)from.X, (int)from.Y);
                    var p2 = new System.Drawing.Point((int)to.X, (int)to.Y);
                    g.DrawLine(pen, p1, p2);
                    double angle = Math.Atan2(p2.Y - p1.Y, p2.X - p1.X);
                    const double head = 14;
                    const double spread = 0.45;
                    var a = new System.Drawing.Point(
                        (int)(p2.X - head * Math.Cos(angle - spread)),
                        (int)(p2.Y - head * Math.Sin(angle - spread)));
                    var b = new System.Drawing.Point(
                        (int)(p2.X - head * Math.Cos(angle + spread)),
                        (int)(p2.Y - head * Math.Sin(angle + spread)));
                    g.DrawLine(pen, p2, a);
                    g.DrawLine(pen, p2, b);
                }
            }
        }

        private void ApplyMosaic(Rectangle rect)
        {
            rect.Intersect(new Rectangle(0, 0, _bitmap.Width, _bitmap.Height));
            if (rect.Width < MosaicBlock || rect.Height < MosaicBlock) return;
            int smallW = Math.Max(1, rect.Width / MosaicBlock);
            int smallH = Math.Max(1, rect.Height / MosaicBlock);
            using (var small = new Bitmap(smallW, smallH, ImgPixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(_bitmap, new Rectangle(0, 0, smallW, smallH), rect, GraphicsUnit.Pixel);
                }
                using (var g = Graphics.FromImage(_bitmap))
                {
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.DrawImage(small, rect, 0, 0, smallW, smallH, GraphicsUnit.Pixel);
                }
            }
        }

        private void Undo_OnClick(object sender, RoutedEventArgs e)
        {
            if (_undo.Count == 0) return;
            var last = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);
            _bitmap.Dispose();
            _bitmap = last;
            RefreshDisplay(_bitmap);
        }

        private void Confirm_OnClick(object sender, RoutedEventArgs e)
        {
            Result = new GifDrawingImage((Bitmap)_bitmap.Clone());
            Action = EditorAction.SaveToClipboard;
            DialogResult = true;
            Close();
        }

        private void SaveAs_OnClick(object sender, RoutedEventArgs e)
        {
            Result = new GifDrawingImage((Bitmap)_bitmap.Clone());
            Action = EditorAction.SaveToFile;
            DialogResult = true;
            Close();
        }

        private void Cancel_OnClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) Cancel_OnClick(sender, e);
            else if (e.Key == Key.Enter) Confirm_OnClick(sender, e);
            else if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Control) != 0) Undo_OnClick(sender, e);
        }

        protected override void OnClosed(EventArgs e)
        {
            RemovePreview();
            foreach (var bmp in _undo) bmp.Dispose();
            _undo.Clear();
            _bitmap?.Dispose();
            base.OnClosed(e);
        }
    }
}
