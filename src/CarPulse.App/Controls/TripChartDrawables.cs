using CarPulse.Core.Models;

namespace CarPulse.App.Controls;

public sealed class TripProfileDrawable : IDrawable
{
    public IReadOnlyList<double> Values { get; set; } = [];
    public IReadOnlyList<TripEvent> Events { get; set; } = [];
    public int SelectedIndex { get; set; } = -1;
    public Color LineColor { get; set; } = Color.FromArgb("#00D4B6");
    public string UnitLabel { get; set; } = "km/h";
    public bool IsDark { get; set; }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        if (Values.Count < 2)
        {
            canvas.FontSize = 12;
            canvas.FontColor = IsDark ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569");
            canvas.DrawString("Not enough GPS points yet", dirtyRect, HorizontalAlignment.Center, VerticalAlignment.Center);
            return;
        }

        float padL = 36, padR = 12, padT = 18, padB = 18;
        float w = dirtyRect.Width - padL - padR;
        float h = dirtyRect.Height - padT - padB;
        if (w <= 10 || h <= 10) return;

        double minV = Values.Min();
        double maxV = Values.Max();
        if (Math.Abs(maxV - minV) < 1) { maxV += 5; minV = Math.Max(0, minV - 1); }

        var gridCol = IsDark ? Color.FromArgb("#23324A") : Color.FromArgb("#CBD5E1");
        var textCol = IsDark ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569");

        // Grid + Y numbers
        canvas.StrokeSize = 1;
        canvas.FontSize = 9.5f;
        canvas.FontColor = textCol;
        for (int g = 0; g <= 2; g++)
        {
            float frac = g / 2f;
            float y = padT + h - frac * h;
            canvas.StrokeColor = gridCol;
            canvas.DrawLine(padL, y, padL + w, y);
            var val = minV + (maxV - minV) * frac;
            canvas.DrawString($"{val:0}", 2, y - 7, padL - 6, 14, HorizontalAlignment.Right, VerticalAlignment.Center);
        }

        // Fill + line
        var linePath = new PathF();
        var fillPath = new PathF();
        for (int i = 0; i < Values.Count; i++)
        {
            float x = padL + (float)i / (Values.Count - 1) * w;
            float y = padT + h - (float)((Values[i] - minV) / (maxV - minV)) * h;
            if (i == 0)
            {
                linePath.MoveTo(x, y);
                fillPath.MoveTo(x, padT + h);
                fillPath.LineTo(x, y);
            }
            else
            {
                linePath.LineTo(x, y);
                fillPath.LineTo(x, y);
            }
        }
        fillPath.LineTo(padL + w, padT + h);
        fillPath.Close();

        canvas.FillColor = LineColor.WithAlpha(IsDark ? 0.18f : 0.14f);
        canvas.FillPath(fillPath);

        canvas.StrokeColor = LineColor;
        canvas.StrokeSize = 2.2f;
        canvas.StrokeLineJoin = LineJoin.Round;
        canvas.DrawPath(linePath);

        // Harsh event dots
        foreach (var ev in Events)
        {
            if (ev.PointIndex < 0 || ev.PointIndex >= Values.Count) continue;
            float ex = padL + (float)ev.PointIndex / (Values.Count - 1) * w;
            float ey = padT + h - (float)((Values[ev.PointIndex] - minV) / (maxV - minV)) * h;
            canvas.FillColor = ev.Kind == TripEventKind.HardBrake ? Color.FromArgb("#EF4444") : Color.FromArgb("#38BDF8");
            canvas.FillCircle(ex, ey, 3.8f);
        }

        // Selected cursor
        if (SelectedIndex >= 0 && SelectedIndex < Values.Count)
        {
            float sx = padL + (float)SelectedIndex / (Values.Count - 1) * w;
            float sy = padT + h - (float)((Values[SelectedIndex] - minV) / (maxV - minV)) * h;
            canvas.StrokeColor = IsDark ? Colors.White.WithAlpha(0.6f) : Color.FromArgb("#0F172A").WithAlpha(0.45f);
            canvas.StrokeSize = 1.2f;
            canvas.DrawLine(sx, padT, sx, padT + h);
            canvas.FillColor = LineColor;
            canvas.FillCircle(sx, sy, 5);
            canvas.StrokeColor = Colors.White;
            canvas.StrokeSize = 1.5f;
            canvas.DrawCircle(sx, sy, 5);

            var lbl = $"{Values[SelectedIndex]:0.#} {UnitLabel}";
            float lx = Math.Clamp(sx - 36, padL, dirtyRect.Width - 78);
            canvas.FontColor = IsDark ? Colors.White : Color.FromArgb("#0F172A");
            canvas.FontSize = 10;
            canvas.DrawString(lbl, lx, 2, 74, 14, HorizontalAlignment.Center, VerticalAlignment.Center);
        }
        else
        {
            canvas.FontColor = textCol;
            canvas.FontSize = 9.5f;
            canvas.DrawString($"Max {maxV:0.#} {UnitLabel}", padL, 2, w, 14, HorizontalAlignment.Right, VerticalAlignment.Center);
        }
    }
}

public sealed class SpeedBandsDrawable : IDrawable
{
    public IReadOnlyList<TripSpeedBand> Bands { get; set; } = [];
    public bool IsDark { get; set; }

    private static readonly Color[] BandColors =
    [
        Color.FromArgb("#64748B"),
        Color.FromArgb("#38BDF8"),
        Color.FromArgb("#22C55E"),
        Color.FromArgb("#EAB308"),
        Color.FromArgb("#EF4444")
    ];

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        if (Bands.Count == 0) return;
        float rowH = Math.Min(30, dirtyRect.Height / Bands.Count);
        float labelW = 84;
        float pctW = 46;
        float barMaxW = Math.Max(40, dirtyRect.Width - labelW - pctW - 12);
        var textCol = IsDark ? Color.FromArgb("#E2E8F0") : Color.FromArgb("#0F172A");
        var trackCol = IsDark ? Color.FromArgb("#1E293B") : Color.FromArgb("#E2E8F0");

        double maxPct = Math.Max(1, Bands.Max(b => b.SharePct));
        for (int i = 0; i < Bands.Count; i++)
        {
            var b = Bands[i];
            float y = i * rowH + 3;
            float bh = Math.Max(10, rowH - 10);

            canvas.FontSize = 11.5f;
            canvas.FontColor = textCol;
            canvas.DrawString(b.Label, 0, y, labelW - 6, bh + 4, HorizontalAlignment.Left, VerticalAlignment.Center);

            canvas.FillColor = trackCol;
            canvas.FillRoundedRectangle(labelW, y + 2, barMaxW, bh, 5);

            float fw = (float)(b.SharePct / maxPct) * barMaxW;
            if (fw > 2)
            {
                canvas.FillColor = BandColors[i % BandColors.Length];
                canvas.FillRoundedRectangle(labelW, y + 2, fw, bh, 5);
            }

            canvas.FontColor = textCol;
            canvas.FontSize = 11;
            canvas.DrawString($"{b.SharePct:0.#}%", labelW + barMaxW + 6, y, pctW, bh + 4, HorizontalAlignment.Right, VerticalAlignment.Center);
        }
    }
}

public sealed class TripCalendarDrawable : IDrawable
{
    public DateTime MonthLocal { get; set; } = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    public IReadOnlyList<TripCalendarDay> Days { get; set; } = [];
    public bool IsDark { get; set; }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        var daysInMonth = DateTime.DaysInMonth(MonthLocal.Year, MonthLocal.Month);
        var firstDow = (int)new DateTime(MonthLocal.Year, MonthLocal.Month, 1).DayOfWeek; // 0 = Sun
        int cols = 7;
        int rows = (int)Math.Ceiling((firstDow + daysInMonth) / 7.0);
        float headerH = 18;
        float cellW = dirtyRect.Width / cols;
        float cellH = Math.Min(32, (dirtyRect.Height - headerH) / Math.Max(1, rows));

        string[] headers = ["S", "M", "T", "W", "T", "F", "S"];
        var muted = IsDark ? Color.FromArgb("#94A3B8") : Color.FromArgb("#64748B");
        var emptyBg = IsDark ? Color.FromArgb("#172338") : Color.FromArgb("#E2E8F0");
        var activeBase = Color.FromArgb("#00D4B6");

        canvas.FontSize = 10;
        canvas.FontColor = muted;
        for (int c = 0; c < 7; c++)
            canvas.DrawString(headers[c], c * cellW, 0, cellW, headerH, HorizontalAlignment.Center, VerticalAlignment.Center);

        var lookup = Days
            .Where(d => d.DateLocal.Year == MonthLocal.Year && d.DateLocal.Month == MonthLocal.Month)
            .ToDictionary(d => d.DateLocal.Day, d => d);
        double maxKm = Math.Max(5, lookup.Values.Select(d => d.DistanceKm).DefaultIfEmpty(0).Max());

        for (int day = 1; day <= daysInMonth; day++)
        {
            int idx = firstDow + day - 1;
            int r = idx / 7;
            int c = idx % 7;
            float x = c * cellW + 3;
            float y = headerH + r * cellH + 3;
            float cw = cellW - 6;
            float ch = cellH - 6;

            if (lookup.TryGetValue(day, out var info) && info.TripCount > 0)
            {
                float alpha = (float)Math.Clamp(0.28 + (info.DistanceKm / maxKm) * 0.72, 0.28, 1.0);
                canvas.FillColor = activeBase.WithAlpha(alpha);
                canvas.FillRoundedRectangle(x, y, cw, ch, 6);
                canvas.FontColor = IsDark ? Colors.White : (alpha > 0.65 ? Colors.White : Color.FromArgb("#0F172A"));
            }
            else
            {
                canvas.FillColor = emptyBg;
                canvas.FillRoundedRectangle(x, y, cw, ch, 6);
                canvas.FontColor = muted;
            }

            canvas.FontSize = 10.5f;
            canvas.DrawString(day.ToString(), x, y, cw, ch, HorizontalAlignment.Center, VerticalAlignment.Center);
        }
    }
}
