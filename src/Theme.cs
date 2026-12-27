using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CodexTray
{
    public sealed class Palette
    {
        public bool IsLight { get; set; }
        public Color PillBg { get; set; }
        public Color PillHoverBg { get; set; }
        public Color PillActiveBg { get; set; }
        public Color PillBorder { get; set; }
        public Color PillHoverBorder { get; set; }
        public Color PillCriticalBorder { get; set; }
        public Color LabelText { get; set; }
        public Color ValueText { get; set; }
        public Color MutedText { get; set; }
        public Color Divider { get; set; }
        public Color PopupBg { get; set; }
        public Color PopupBorder { get; set; }
        public Color CardBg { get; set; }
        public Color CardAltBg { get; set; }
        public Color CardSelectedBg { get; set; }
        public Color CardBorder { get; set; }
        public Color BarTrack { get; set; }
        public Color ChartGrid { get; set; }
        public Color ButtonBg { get; set; }
        public Color ButtonHoverBg { get; set; }
        public Color ButtonActiveBg { get; set; }
        public Color Accent { get; set; }
        public Color AccentSoft { get; set; }
        public Color InputBg { get; set; }

        public static Palette Create(bool isLight)
        {
            Palette p = new Palette();
            p.IsLight = isLight;
            if (isLight)
            {
                p.PillBg = Color.FromArgb(0x96, 0xFF, 0xFF, 0xFF);
                p.PillHoverBg = Color.FromArgb(0xD4, 0xFF, 0xFF, 0xFF);
                p.PillActiveBg = Color.FromArgb(0xEC, 0xFF, 0xFF, 0xFF);
                p.PillBorder = Color.FromArgb(0x28, 0x00, 0x00, 0x00);
                p.PillHoverBorder = Color.FromArgb(0x46, 0x6D, 0x28, 0xD9);
                p.PillCriticalBorder = Color.FromArgb(0xC8, 0xDC, 0x26, 0x26);
                p.LabelText = Color.FromRgb(0x4B, 0x55, 0x63);
                p.ValueText = Color.FromRgb(0x11, 0x18, 0x27);
                p.MutedText = Color.FromRgb(0x6B, 0x72, 0x80);
                p.Divider = Color.FromArgb(0x20, 0x00, 0x00, 0x00);
                p.PopupBg = Color.FromArgb(0xF6, 0xF5, 0xF7, 0xFA);
                p.PopupBorder = Color.FromArgb(0x30, 0x00, 0x00, 0x00);
                p.CardBg = Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF);
                p.CardAltBg = Color.FromRgb(0xF1, 0xF3, 0xF7);
                p.CardSelectedBg = Color.FromArgb(0x1C, 0x02, 0x84, 0xC7);
                p.CardBorder = Color.FromArgb(0x1A, 0x00, 0x00, 0x00);
                p.BarTrack = Color.FromArgb(0x1E, 0x00, 0x00, 0x00);
                p.ChartGrid = Color.FromArgb(0x16, 0x00, 0x00, 0x00);
                p.ButtonBg = Color.FromArgb(0x14, 0x00, 0x00, 0x00);
                p.ButtonHoverBg = Color.FromArgb(0x22, 0x00, 0x00, 0x00);
                p.ButtonActiveBg = Color.FromArgb(0x28, 0x02, 0x84, 0xC7);
                p.Accent = Color.FromRgb(0x02, 0x84, 0xC7);
                p.AccentSoft = Color.FromArgb(0x20, 0x02, 0x84, 0xC7);
                p.InputBg = Color.FromRgb(0xEE, 0xF1, 0xF6);
            }
            else
            {
                p.PillBg = Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF);
                p.PillHoverBg = Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF);
                p.PillActiveBg = Color.FromArgb(0x2C, 0xFF, 0xFF, 0xFF);
                p.PillBorder = Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF);
                p.PillHoverBorder = Color.FromArgb(0x34, 0xFF, 0xFF, 0xFF);
                p.PillCriticalBorder = Color.FromArgb(0xB8, 0xEF, 0x44, 0x44);
                p.LabelText = Color.FromRgb(0x9C, 0xA3, 0xAF);
                p.ValueText = Color.FromRgb(0xF3, 0xF4, 0xF6);
                p.MutedText = Color.FromRgb(0x8B, 0x92, 0xA0);
                p.Divider = Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF);
                p.PopupBg = Color.FromArgb(0xF4, 0x1A, 0x1C, 0x22);
                p.PopupBorder = Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF);
                p.CardBg = Color.FromRgb(0x23, 0x26, 0x2E);
                p.CardAltBg = Color.FromRgb(0x1B, 0x1E, 0x25);
                p.CardSelectedBg = Color.FromArgb(0x24, 0x38, 0xBD, 0xF8);
                p.CardBorder = Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF);
                p.BarTrack = Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF);
                p.ChartGrid = Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF);
                p.ButtonBg = Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF);
                p.ButtonHoverBg = Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF);
                p.ButtonActiveBg = Color.FromArgb(0x44, 0x38, 0xBD, 0xF8);
                p.Accent = Color.FromRgb(0x38, 0xBD, 0xF8);
                p.AccentSoft = Color.FromArgb(0x28, 0x38, 0xBD, 0xF8);
                p.InputBg = Color.FromRgb(0x18, 0x1A, 0x20);
            }
            return p;
        }
    }

    public static class Theme
    {
        public static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI");
        public static readonly FontFamily DisplayFont = new FontFamily("Segoe UI Variable Display, Segoe UI");
        public static readonly FontFamily MonoFont = new FontFamily("Cascadia Mono, Consolas, Courier New");

        public static SolidColorBrush FreezeBrush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static Color GetQuotaColor(double remainingPct, bool isLight)
        {
            if (remainingPct <= 10.0)
                return isLight ? Color.FromRgb(0xDC, 0x26, 0x26) : Color.FromRgb(0xEF, 0x44, 0x44);
            if (remainingPct <= 28.0)
                return isLight ? Color.FromRgb(0xEA, 0x58, 0x0C) : Color.FromRgb(0xFB, 0x92, 0x3C);
            if (remainingPct <= 50.0)
                return isLight ? Color.FromRgb(0xD9, 0x77, 0x06) : Color.FromRgb(0xFB, 0xBF, 0x24);
            return isLight ? Color.FromRgb(0x05, 0x96, 0x69) : Color.FromRgb(0x34, 0xD3, 0x99);
        }

        public static Color GetWeeklyColor(double remainingPct, bool isLight)
        {
            if (remainingPct <= 5.0)
                return isLight ? Color.FromRgb(0xDC, 0x26, 0x26) : Color.FromRgb(0xEF, 0x44, 0x44);
            if (remainingPct <= 25.0)
                return isLight ? Color.FromRgb(0xD9, 0x77, 0x06) : Color.FromRgb(0xFB, 0xBF, 0x24);
            return isLight ? Color.FromRgb(0x02, 0x84, 0xC7) : Color.FromRgb(0x38, 0xBD, 0xF8);
        }

        public static FrameworkElement CreateCodexIcon(double size, Color accentColor, Color innerColor)
        {
            // Sleek geometric Codex terminal-spark emblem (crisp at 14px taskbar & 32px popup)
            Canvas c = new Canvas();
            c.Width = 24;
            c.Height = 24;

            LinearGradientBrush grad = new LinearGradientBrush(
                accentColor,
                Color.FromRgb(
                    (byte)Math.Max(0, accentColor.R - 14),
                    (byte)Math.Min(255, accentColor.G + 12),
                    (byte)Math.Min(255, accentColor.B + 8)),
                new Point(0, 0),
                new Point(1, 1));
            grad.Freeze();

            Rectangle bg = new Rectangle
            {
                Width = 22,
                Height = 22,
                RadiusX = 6.5,
                RadiusY = 6.5,
                Fill = grad
            };
            Canvas.SetLeft(bg, 1);
            Canvas.SetTop(bg, 1);
            c.Children.Add(bg);

            // Subtle inner glow ring
            Rectangle inner = new Rectangle
            {
                Width = 19,
                Height = 19,
                RadiusX = 5.2,
                RadiusY = 5.2,
                Stroke = FreezeBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)),
                StrokeThickness = 0.8
            };
            Canvas.SetLeft(inner, 2.5);
            Canvas.SetTop(inner, 2.5);
            c.Children.Add(inner);

            // Crisp code chevron ">_" representing Codex agent
            Pen pen = new Pen(FreezeBrush(innerColor), 2.1);
            pen.StartLineCap = PenLineCap.Round;
            pen.EndLineCap = PenLineCap.Round;
            pen.LineJoin = PenLineJoin.Round;
            pen.Freeze();

            Path chevron = new Path
            {
                Data = Geometry.Parse("M 6.8,8.0 L 11.4,12.0 L 6.8,16.0"),
                Stroke = FreezeBrush(innerColor),
                StrokeThickness = 2.1,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            };
            c.Children.Add(chevron);

            Path bar = new Path
            {
                Data = Geometry.Parse("M 13.0,16.0 L 17.5,16.0"),
                Stroke = FreezeBrush(innerColor),
                StrokeThickness = 2.1,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            c.Children.Add(bar);

            Viewbox vb = new Viewbox();
            vb.Width = size;
            vb.Height = size;
            vb.Stretch = Stretch.Uniform;
            vb.Child = c;
            return vb;
        }

        public static FrameworkElement CreateInfinityDotIcon(double size, Color color)
        {
            Path p = new Path
            {
                Data = Geometry.Parse("M 3,8 C 3,5 7,5 9,8 C 11,11 15,11 15,8 C 15,5 11,5 9,8 C 7,11 3,11 3,8 Z"),
                Stroke = FreezeBrush(color),
                StrokeThickness = 1.6,
                StrokeLineJoin = PenLineJoin.Round
            };
            Canvas c = new Canvas { Width = 18, Height = 16 };
            c.Children.Add(p);
            Viewbox vb = new Viewbox { Width = size, Height = size * 0.88, Stretch = Stretch.Uniform, Child = c };
            return vb;
        }

        public static string FormatDuration(long seconds)
        {
            if (seconds < 0) seconds = 0;
            long h = seconds / 3600;
            long m = (seconds % 3600) / 60;
            long s = seconds % 60;
            if (h > 0)
                return Loc.T(
                    string.Format("{0} ч {1:00} мин {2:00} с", h, m, s),
                    string.Format("{0}h {1:00}m {2:00}s", h, m, s));
            if (m > 0)
                return Loc.T(
                    string.Format("{0} мин {1:00} с", m, s),
                    string.Format("{0}m {1:00}s", m, s));
            return Loc.T(string.Format("{0} с", s), string.Format("{0}s", s));
        }

        public static string FormatCompactCountdown(long seconds)
        {
            if (seconds <= 0) return Loc.T("0м", "0m");
            long h = seconds / 3600;
            long m = (seconds % 3600) / 60;
            if (h > 0)
                return string.Format("{0}:{1:00}", h, m);
            return Loc.T(string.Format("{0}м", Math.Max(1, m)), string.Format("{0}m", Math.Max(1, m)));
        }
    }

    public sealed class SparklineGraph : FrameworkElement
    {
        private float[] _values = new float[0];
        private Color _lineColor = Color.FromRgb(0x8B, 0x5C, 0xF6);
        private Color _gridColor = Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF);
        private int _capacity = 60;

        public SparklineGraph()
        {
            SnapsToDevicePixels = true;
            ClipToBounds = true;
        }

        public void Update(float[] values, Color lineColor, Color gridColor, int capacity)
        {
            _values = values ?? new float[0];
            _lineColor = lineColor;
            _gridColor = gridColor;
            _capacity = Math.Max(20, capacity);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth;
            double h = ActualHeight;
            if (w <= 8 || h <= 6) return;

            double padLeft = 2.0;
            double padRight = 5.0;
            double padTop = 5.0;
            double padBot = 3.0;
            double plotW = w - padLeft - padRight;
            double plotH = h - padTop - padBot;

            Pen gridPen = new Pen(Theme.FreezeBrush(_gridColor), 1.0);
            gridPen.Freeze();
            dc.DrawLine(gridPen, new Point(0, Math.Round(h * 0.25) + 0.5), new Point(w, Math.Round(h * 0.25) + 0.5));
            dc.DrawLine(gridPen, new Point(0, Math.Round(h * 0.55) + 0.5), new Point(w, Math.Round(h * 0.55) + 0.5));
            dc.DrawLine(gridPen, new Point(0, Math.Round(h * 0.85) + 0.5), new Point(w, Math.Round(h * 0.85) + 0.5));

            if (_values == null || _values.Length < 1) return;

            int count = _values.Length;
            float minV = 0f;
            float range = 100f;

            if (count == 1)
            {
                double y = padTop + plotH * (1.0 - (_values[0] - minV) / range);
                Brush dot = Theme.FreezeBrush(_lineColor);
                dc.DrawEllipse(Theme.FreezeBrush(Color.FromArgb(0x45, _lineColor.R, _lineColor.G, _lineColor.B)), null, new Point(padLeft + plotW, y), 4.5, 4.5);
                dc.DrawEllipse(dot, null, new Point(padLeft + plotW, y), 2.3, 2.3);
                return;
            }

            double stepX = plotW / (double)(Math.Max(_capacity, count) - 1);
            double startX = padLeft + plotW - (count - 1) * stepX;

            StreamGeometry lineGeom = new StreamGeometry();
            StreamGeometry fillGeom = new StreamGeometry();
            Point lastPt = new Point();

            using (StreamGeometryContext lc = lineGeom.Open())
            using (StreamGeometryContext fc = fillGeom.Open())
            {
                for (int i = 0; i < count; i++)
                {
                    double x = startX + i * stepX;
                    double norm = (_values[i] - minV) / range;
                    if (norm < 0) norm = 0;
                    if (norm > 1) norm = 1;
                    double y = padTop + plotH * (1.0 - norm);
                    Point pt = new Point(x, y);
                    if (i == 0)
                    {
                        lc.BeginFigure(pt, false, false);
                        fc.BeginFigure(new Point(x, h), true, true);
                        fc.LineTo(pt, false, false);
                    }
                    else
                    {
                        lc.LineTo(pt, true, true);
                        fc.LineTo(pt, false, false);
                    }
                    lastPt = pt;
                }
                fc.LineTo(new Point(lastPt.X, h), false, false);
            }
            lineGeom.Freeze();
            fillGeom.Freeze();

            LinearGradientBrush fillBrush = new LinearGradientBrush(
                Color.FromArgb(0x52, _lineColor.R, _lineColor.G, _lineColor.B),
                Color.FromArgb(0x04, _lineColor.R, _lineColor.G, _lineColor.B),
                new Point(0, 0),
                new Point(0, 1));
            fillBrush.Freeze();

            dc.DrawGeometry(fillBrush, null, fillGeom);

            Pen linePen = new Pen(Theme.FreezeBrush(_lineColor), 1.7);
            linePen.LineJoin = PenLineJoin.Round;
            linePen.StartLineCap = PenLineCap.Round;
            linePen.EndLineCap = PenLineCap.Round;
            linePen.Freeze();
            dc.DrawGeometry(null, linePen, lineGeom);

            dc.DrawEllipse(Theme.FreezeBrush(Color.FromArgb(0x48, _lineColor.R, _lineColor.G, _lineColor.B)), null, lastPt, 4.6, 4.6);
            dc.DrawEllipse(Theme.FreezeBrush(_lineColor), null, lastPt, 2.3, 2.3);
        }
    }
}
