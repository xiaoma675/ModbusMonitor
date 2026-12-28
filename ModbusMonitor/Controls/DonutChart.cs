using SkiaSharp;
using SkiaSharp.Views.Desktop;
using SkiaSharp.Views.WPF;

namespace ModbusMonitor.Controls
{
    public sealed record DonutSegment(string Name, double Value, SKColor Color);

    public sealed class DonutChart : SKElement
    {
        private static readonly SKTypeface ChineseTypeface =
            SKTypeface.FromFamilyName("Microsoft YaHei UI")
            ?? SKTypeface.FromFamilyName("Microsoft YaHei")
            ?? SKTypeface.FromFamilyName("SimHei")
            ?? SKTypeface.Default;

        private IReadOnlyList<DonutSegment> _segments = Array.Empty<DonutSegment>();

        public void SetSegments(IReadOnlyList<DonutSegment> segments)
        {
            _segments = segments;
            InvalidateVisual();
        }

        protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
        {
            var c = e.Surface.Canvas;
            c.Clear(SKColors.Transparent);

            var w = e.Info.Width;
            var h = e.Info.Height;
            var cx = w / 2f;
            var cy = h / 2f - 10;
            var r = Math.Min(w, h) * 0.34f;
            var inner = r * 0.32f;
            var total = _segments.Sum(s => Math.Max(0, s.Value));

            if (_segments.Count == 0 || total <= 0)
            {
                using var empty = new SKPaint
                {
                    Color = SKColor.Parse("#203447"),
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = r - inner,
                    IsAntialias = true
                };
                c.DrawCircle(cx, cy, (r + inner) / 2f, empty);

                using var txtPaint = new SKPaint
                {
                    Color = SKColor.Parse("#8FAABF"),
                    IsAntialias = true,
                    TextSize = 14,
                    Typeface = ChineseTypeface,
                    TextAlign = SKTextAlign.Center
                };
                c.DrawText("暂无数据", cx, cy + 5, txtPaint);
                return;
            }

            var start = -90f;
            foreach (var s in _segments)
            {
                var sweep = (float)(360.0 * s.Value / total);
                if (sweep <= 0.01f) continue;

                using var path = new SKPath();
                path.ArcTo(new SKRect(cx - r, cy - r, cx + r, cy + r), start, sweep, true);
                path.ArcTo(new SKRect(cx - inner, cy - inner, cx + inner, cy + inner), start + sweep, -sweep, false);
                path.Close();

                using var fill = new SKPaint { Color = s.Color, Style = SKPaintStyle.Fill, IsAntialias = true };
                c.DrawPath(path, fill);

                var mid = (start + sweep / 2) * MathF.PI / 180f;
                var lr = (r + inner) / 2f;
                var tx = cx + MathF.Cos(mid) * lr;
                var ty = cy + MathF.Sin(mid) * lr;

                using var valPaint = new SKPaint
                {
                    Color = SKColors.White,
                    IsAntialias = true,
                    TextSize = 13,
                    Typeface = ChineseTypeface,
                    TextAlign = SKTextAlign.Center
                };
                c.DrawText(s.Value.ToString("0.#"), tx, ty + 4, valPaint);
                start += sweep;
            }

            using var hole = new SKPaint { Color = SKColor.Parse("#152534"), IsAntialias = true };
            c.DrawCircle(cx, cy, inner, hole);

            var lx = 16f;
            var ly = h - 16f;
            foreach (var s in _segments)
            {
                using var dot = new SKPaint { Color = s.Color, IsAntialias = true };
                c.DrawCircle(lx + 4, ly - 4, 4, dot);

                using var labelPaint = new SKPaint
                {
                    Color = SKColor.Parse("#C8D8E6"),
                    IsAntialias = true,
                    TextSize = 11,
                    Typeface = ChineseTypeface,
                    TextAlign = SKTextAlign.Left
                };
                c.DrawText(s.Name, lx + 12, ly, labelPaint);
                lx += 28 + s.Name.Length * 12;
            }
        }
    }
}