using CarPulse.Core.Services;

namespace CarPulse.App.Controls;

public sealed class SimpleLineChartDrawable : IDrawable
{
    public IReadOnlyList<ChartPoint> Points { get; set; } = [];
    public Color LineColor { get; set; } = Color.FromArgb("#14B8A6");
    public Color TextColor { get; set; } = Color.FromArgb("#94A3B8");
    public Color GridColor { get; set; } = Color.FromArgb("#24344F");
    public Color ValueTextColor { get; set; } = Color.FromArgb("#F8FAFC");
    public double? AverageLineValue { get; set; }
    public string EmptyText { get; set; } = "Log at least 2 entries to plot trend";
    public string ValueFormat { get; set; } = "0.#";
    public bool UseCompactValues { get; set; }
    public bool ShowPointLabels { get; set; } = true;
    public string ValuePrefix { get; set; } = string.Empty;

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.SaveState();
        var w = dirtyRect.Width;
        var h = dirtyRect.Height;

        if (Points.Count == 0)
        {
            canvas.FontColor = TextColor;
            canvas.FontSize = 12;
            canvas.DrawString(EmptyText, 0, 0, w, h, HorizontalAlignment.Center, VerticalAlignment.Center);
            canvas.RestoreState();
            return;
        }

        const float padLeft = 44f;
        const float padRight = 18f;
        const float padTop = 22f;
        const float padBottom = 24f;

        var plotW = Math.Max(1f, w - padLeft - padRight);
        var plotH = Math.Max(1f, h - padTop - padBottom);

        double min = Points.Min(p => p.Value);
        double max = Points.Max(p => p.Value);
        if (AverageLineValue.HasValue)
        {
            min = Math.Min(min, AverageLineValue.Value);
            max = Math.Max(max, AverageLineValue.Value);
        }

        var span = max - min;
        if (span < 0.001)
        {
            var pad = Math.Max(1.0, Math.Abs(min) * 0.1);
            min -= pad;
            max += pad;
            span = max - min;
        }
        else
        {
            min -= span * 0.2;
            max += span * 0.22;
            span = max - min;
        }

        float YFor(double v) => padTop + plotH - (float)((v - min) / span) * plotH;
        float XFor(int i) => padLeft + (Points.Count == 1 ? plotW / 2f : plotW * i / (Points.Count - 1));

        string FormatVal(double v)
        {
            if (UseCompactValues && Math.Abs(v) >= 1000)
                return $"{ValuePrefix}{v / 1000.0:0.#}k";
            var fmt = span < 2.0 ? "0.##" : ValueFormat;
            return $"{ValuePrefix}{v.ToString(fmt)}";
        }

        // Grid lines + Y labels
        canvas.StrokeSize = 1f;
        canvas.StrokeColor = GridColor;
        canvas.FontColor = TextColor;
        canvas.FontSize = 10;

        for (int g = 0; g <= 2; g++)
        {
            var val = min + (span * g / 2.0);
            var y = YFor(val);
            canvas.DrawLine(padLeft, y, w - padRight, y);
            canvas.DrawString(FormatVal(val), 0, y - 7, padLeft - 6, 14, HorizontalAlignment.Right, VerticalAlignment.Center);
        }

        // Average dashed line + tag
        if (AverageLineValue.HasValue)
        {
            var ay = YFor(AverageLineValue.Value);
            canvas.SaveState();
            canvas.StrokeColor = LineColor.WithAlpha(0.6f);
            canvas.StrokeSize = 1.2f;
            canvas.StrokeDashPattern = [4f, 4f];
            canvas.DrawLine(padLeft, ay, w - padRight, ay);
            canvas.FontColor = LineColor;
            canvas.FontSize = 9.5f;
            canvas.DrawString($"Avg {FormatVal(AverageLineValue.Value)}", padLeft + 4, ay - 14, 90, 12, HorizontalAlignment.Left, VerticalAlignment.Center);
            canvas.RestoreState();
        }

        if (Points.Count >= 2)
        {
            // Area fill
            var area = new PathF();
            area.MoveTo(XFor(0), padTop + plotH);
            for (int i = 0; i < Points.Count; i++)
                area.LineTo(XFor(i), YFor(Points[i].Value));
            area.LineTo(XFor(Points.Count - 1), padTop + plotH);
            area.Close();
            canvas.FillColor = LineColor.WithAlpha(0.14f);
            canvas.FillPath(area);

            // Line stroke
            var path = new PathF();
            path.MoveTo(XFor(0), YFor(Points[0].Value));
            for (int i = 1; i < Points.Count; i++)
                path.LineTo(XFor(i), YFor(Points[i].Value));

            canvas.StrokeColor = LineColor;
            canvas.StrokeSize = 2.4f;
            canvas.StrokeLineCap = LineCap.Round;
            canvas.StrokeLineJoin = LineJoin.Round;
            canvas.DrawPath(path);
        }

        // Determine non-overlapping indices for numeric point labels
        var labelIndices = new HashSet<int>();
        if (ShowPointLabels)
        {
            if (Points.Count <= 6)
            {
                for (int i = 0; i < Points.Count; i++) labelIndices.Add(i);
            }
            else
            {
                int minIdx = 0, maxIdx = 0;
                for (int i = 1; i < Points.Count; i++)
                {
                    if (Points[i].Value < Points[minIdx].Value) minIdx = i;
                    if (Points[i].Value > Points[maxIdx].Value) maxIdx = i;
                }
                labelIndices.Add(0);
                labelIndices.Add(Points.Count - 1);
                labelIndices.Add(minIdx);
                labelIndices.Add(maxIdx);
                var step = Math.Max(2, (int)Math.Ceiling(Points.Count / 5.0));
                for (int i = step; i < Points.Count - 1; i += step)
                {
                    if (Math.Abs(i - minIdx) >= 2 && Math.Abs(i - maxIdx) >= 2)
                        labelIndices.Add(i);
                }
            }
        }

        // Dots + data labels
        for (int i = 0; i < Points.Count; i++)
        {
            var x = XFor(i);
            var y = YFor(Points[i].Value);
            canvas.FillColor = LineColor;
            canvas.FillCircle(x, y, Points.Count == 1 ? 5f : 3.5f);

            if (labelIndices.Contains(i))
            {
                canvas.FontColor = ValueTextColor;
                canvas.FontSize = 9.5f;
                var placeBelow = y < padTop + 14;
                var labelY = placeBelow ? y + 6f : y - 16f;
                var txt = FormatVal(Points[i].Value);
                var align = i == 0 && Points.Count > 1
                    ? HorizontalAlignment.Left
                    : i == Points.Count - 1 && Points.Count > 1
                        ? HorizontalAlignment.Right
                        : HorizontalAlignment.Center;
                var boxX = align == HorizontalAlignment.Left
                    ? Math.Max(padLeft - 4, x - 4)
                    : align == HorizontalAlignment.Right
                        ? Math.Min(w - 4 - 46, x - 42)
                        : Math.Clamp(x - 23, padLeft - 4, w - 4 - 46);
                canvas.DrawString(txt, boxX, labelY, 46, 13, align, VerticalAlignment.Center);
            }
        }

        // X axis labels
        canvas.FontColor = TextColor;
        canvas.FontSize = 10;
        if (Points.Count == 1)
        {
            canvas.DrawString(Points[0].Label, padLeft, h - 18, plotW, 16, HorizontalAlignment.Center, VerticalAlignment.Center);
        }
        else
        {
            canvas.DrawString(Points[0].Label, padLeft, h - 18, 60, 16, HorizontalAlignment.Left, VerticalAlignment.Center);
            if (Points.Count >= 3)
            {
                var mid = Points.Count / 2;
                canvas.DrawString(Points[mid].Label, XFor(mid) - 30, h - 18, 60, 16, HorizontalAlignment.Center, VerticalAlignment.Center);
            }
            canvas.DrawString(Points[^1].Label, w - padRight - 60, h - 18, 60, 16, HorizontalAlignment.Right, VerticalAlignment.Center);
        }

        canvas.RestoreState();
    }
}

public sealed class MonthlySpendBarDrawable : IDrawable
{
    public IReadOnlyList<MonthlySpendBar> Bars { get; set; } = [];
    public Color FuelColor { get; set; } = Color.FromArgb("#14B8A6");
    public Color ServiceColor { get; set; } = Color.FromArgb("#38BDF8");
    public Color UpgradeColor { get; set; } = Color.FromArgb("#A855F7");
    public Color OtherColor { get; set; } = Color.FromArgb("#F59E0B");
    public Color TextColor { get; set; } = Color.FromArgb("#94A3B8");
    public Color ValueTextColor { get; set; } = Color.FromArgb("#F8FAFC");
    public Color GridColor { get; set; } = Color.FromArgb("#24344F");

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.SaveState();
        var w = dirtyRect.Width;
        var h = dirtyRect.Height;

        var max = Bars.Count == 0 ? 0 : Bars.Max(b => b.Total);
        if (Bars.Count == 0 || max <= 0)
        {
            canvas.FontColor = TextColor;
            canvas.FontSize = 12;
            canvas.DrawString("No spending logged yet", 0, 0, w, h, HorizontalAlignment.Center, VerticalAlignment.Center);
            canvas.RestoreState();
            return;
        }

        const float padLeft = 42f;
        const float padRight = 10f;
        const float padTop = 20f;
        const float padBottom = 24f;
        var plotW = Math.Max(1f, w - padLeft - padRight);
        var plotH = Math.Max(1f, h - padTop - padBottom);

        canvas.StrokeSize = 1f;
        canvas.StrokeColor = GridColor;
        canvas.FontColor = TextColor;
        canvas.FontSize = 10;

        for (int g = 0; g <= 2; g++)
        {
            var val = max * g / 2.0;
            var y = padTop + plotH - (float)(val / max) * plotH;
            canvas.DrawLine(padLeft, y, w - padRight, y);
            var txt = FormatCompact(val);
            canvas.DrawString(txt, 0, y - 7, padLeft - 6, 14, HorizontalAlignment.Right, VerticalAlignment.Center);
        }

        var slotW = plotW / Bars.Count;
        var barW = Math.Min(28f, slotW * 0.58f);

        for (int i = 0; i < Bars.Count; i++)
        {
            var b = Bars[i];
            var x = padLeft + i * slotW + (slotW - barW) / 2f;
            var curY = padTop + plotH;

            if (b.FuelCost > 0)
            {
                var bh = (float)(b.FuelCost / max) * plotH;
                canvas.FillColor = FuelColor;
                canvas.FillRoundedRectangle(x, curY - bh, barW, bh, 3f);
                curY -= bh;
            }
            if (b.ServiceAndPartsCost > 0)
            {
                var bh = (float)(b.ServiceAndPartsCost / max) * plotH;
                canvas.FillColor = ServiceColor;
                canvas.FillRoundedRectangle(x, curY - bh, barW, bh, 3f);
                curY -= bh;
            }
            if (b.UpgradeCost > 0)
            {
                var bh = (float)(b.UpgradeCost / max) * plotH;
                canvas.FillColor = UpgradeColor;
                canvas.FillRoundedRectangle(x, curY - bh, barW, bh, 3f);
                curY -= bh;
            }
            if (b.OtherCost > 0)
            {
                var bh = (float)(b.OtherCost / max) * plotH;
                canvas.FillColor = OtherColor;
                canvas.FillRoundedRectangle(x, curY - bh, barW, bh, 3f);
                curY -= bh;
            }

            if (b.Total > 0)
            {
                canvas.FontColor = ValueTextColor;
                canvas.FontSize = 9.5f;
                canvas.DrawString(FormatCompact(b.Total), padLeft + i * slotW, curY - 15, slotW, 13, HorizontalAlignment.Center, VerticalAlignment.Center);
            }

            canvas.FontColor = TextColor;
            canvas.FontSize = 10;
            canvas.DrawString(b.Label, padLeft + i * slotW, h - 18, slotW, 16, HorizontalAlignment.Center, VerticalAlignment.Center);
        }

        canvas.RestoreState();
    }

    internal static string FormatCompact(double val)
    {
        if (Math.Abs(val) >= 100000) return $"{val / 1000.0:0}k";
        if (Math.Abs(val) >= 1000) return $"{val / 1000.0:0.#}k";
        return $"{val:0}";
    }
}

public sealed record CategoryBarItem(string Label, double Value, string FormattedValue, Color BarColor);

public sealed class SimpleBarChartDrawable : IDrawable
{
    public IReadOnlyList<(string Label, double Value)> Bars { get; set; } = [];
    public Color BarColor { get; set; } = Color.FromArgb("#38BDF8");
    public Color TextColor { get; set; } = Color.FromArgb("#94A3B8");
    public Color ValueTextColor { get; set; } = Color.FromArgb("#F8FAFC");
    public Color GridColor { get; set; } = Color.FromArgb("#24344F");
    public string EmptyText { get; set; } = "No data yet";
    public string ValueFormat { get; set; } = "0";
    public bool UseCompactValues { get; set; } = true;
    public string ValuePrefix { get; set; } = string.Empty;

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.SaveState();
        var w = dirtyRect.Width;
        var h = dirtyRect.Height;
        var max = Bars.Count == 0 ? 0 : Bars.Max(b => b.Value);
        if (Bars.Count == 0 || max <= 0)
        {
            canvas.FontColor = TextColor;
            canvas.FontSize = 12;
            canvas.DrawString(EmptyText, 0, 0, w, h, HorizontalAlignment.Center, VerticalAlignment.Center);
            canvas.RestoreState();
            return;
        }

        const float padLeft = 42f;
        const float padRight = 10f;
        const float padTop = 20f;
        const float padBottom = 24f;
        var plotW = Math.Max(1f, w - padLeft - padRight);
        var plotH = Math.Max(1f, h - padTop - padBottom);

        string Fmt(double v) => UseCompactValues && Math.Abs(v) >= 1000
            ? $"{ValuePrefix}{v / 1000.0:0.#}k"
            : $"{ValuePrefix}{v.ToString(ValueFormat)}";

        canvas.StrokeSize = 1f;
        canvas.StrokeColor = GridColor;
        canvas.FontColor = TextColor;
        canvas.FontSize = 10;

        for (int g = 0; g <= 2; g++)
        {
            var val = max * g / 2.0;
            var y = padTop + plotH - (float)(val / max) * plotH;
            canvas.DrawLine(padLeft, y, w - padRight, y);
            canvas.DrawString(Fmt(val), 0, y - 7, padLeft - 6, 14, HorizontalAlignment.Right, VerticalAlignment.Center);
        }

        var slotW = plotW / Bars.Count;
        var barW = Math.Min(28f, slotW * 0.58f);
        for (int i = 0; i < Bars.Count; i++)
        {
            var b = Bars[i];
            if (b.Value > 0)
            {
                var x = padLeft + i * slotW + (slotW - barW) / 2f;
                var bh = (float)(b.Value / max) * plotH;
                var topY = padTop + plotH - bh;
                canvas.FillColor = BarColor;
                canvas.FillRoundedRectangle(x, topY, barW, bh, 4f);

                canvas.FontColor = ValueTextColor;
                canvas.FontSize = 9.5f;
                canvas.DrawString(Fmt(b.Value), padLeft + i * slotW, topY - 15, slotW, 13, HorizontalAlignment.Center, VerticalAlignment.Center);
            }
            canvas.FontColor = TextColor;
            canvas.FontSize = 10;
            canvas.DrawString(b.Label, padLeft + i * slotW, h - 18, slotW, 16, HorizontalAlignment.Center, VerticalAlignment.Center);
        }
        canvas.RestoreState();
    }
}

public sealed class HistogramChartDrawable : IDrawable
{
    public IReadOnlyList<HistogramBucket> Buckets { get; set; } = [];
    public Color BarColor { get; set; } = Color.FromArgb("#00D4B6");
    public Color TextColor { get; set; } = Color.FromArgb("#94A3B8");
    public Color ValueTextColor { get; set; } = Color.FromArgb("#F8FAFC");
    public Color GridColor { get; set; } = Color.FromArgb("#24344F");
    public string EmptyText { get; set; } = "Need more efficiency readings to show distribution";

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.SaveState();
        var w = dirtyRect.Width;
        var h = dirtyRect.Height;
        var max = Buckets.Count == 0 ? 0 : Buckets.Max(b => b.Count);
        if (Buckets.Count == 0 || max <= 0)
        {
            canvas.FontColor = TextColor;
            canvas.FontSize = 12;
            canvas.DrawString(EmptyText, 0, 0, w, h, HorizontalAlignment.Center, VerticalAlignment.Center);
            canvas.RestoreState();
            return;
        }

        const float padLeft = 14f;
        const float padRight = 14f;
        const float padTop = 22f;
        const float padBottom = 26f;
        var plotW = Math.Max(1f, w - padLeft - padRight);
        var plotH = Math.Max(1f, h - padTop - padBottom);

        canvas.StrokeColor = GridColor;
        canvas.StrokeSize = 1f;
        canvas.DrawLine(padLeft, padTop + plotH, w - padRight, padTop + plotH);

        var slotW = plotW / Buckets.Count;
        var barW = Math.Max(16f, slotW * 0.72f);

        for (int i = 0; i < Buckets.Count; i++)
        {
            var b = Buckets[i];
            var x = padLeft + i * slotW + (slotW - barW) / 2f;
            if (b.Count > 0)
            {
                var bh = (float)((double)b.Count / max) * plotH;
                var topY = padTop + plotH - bh;
                canvas.FillColor = BarColor.WithAlpha(0.35f + 0.65f * ((float)b.Count / max));
                canvas.FillRoundedRectangle(x, topY, barW, bh, 5f);

                canvas.FontColor = ValueTextColor;
                canvas.FontSize = 11f;
                canvas.DrawString($"{b.Count}", padLeft + i * slotW, topY - 16, slotW, 14, HorizontalAlignment.Center, VerticalAlignment.Center);
            }

            canvas.FontColor = TextColor;
            canvas.FontSize = 9.5f;
            canvas.DrawString(b.Label, padLeft + i * slotW, h - 20, slotW, 18, HorizontalAlignment.Center, VerticalAlignment.Center);
        }

        canvas.RestoreState();
    }
}

public sealed record DonutSlice(string Label, double Value, string FormattedValue, Color SliceColor);

public sealed class DonutChartDrawable : IDrawable
{
    public IReadOnlyList<DonutSlice> Slices { get; set; } = [];
    public string CenterTitle { get; set; } = "TOTAL";
    public string CenterValue { get; set; } = "—";
    public Color TextColor { get; set; } = Color.FromArgb("#F8FAFC");
    public Color MutedColor { get; set; } = Color.FromArgb("#94A3B8");
    public Color EmptyRingColor { get; set; } = Color.FromArgb("#22324C");
    public string EmptyText { get; set; } = "No spending data yet";

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.SaveState();
        var w = dirtyRect.Width;
        var h = dirtyRect.Height;
        var positive = Slices.Where(s => s.Value > 0).ToList();
        var total = positive.Sum(s => s.Value);
        if (positive.Count == 0 || total <= 0)
        {
            canvas.FontColor = MutedColor;
            canvas.FontSize = 12;
            canvas.DrawString(EmptyText, 0, 0, w, h, HorizontalAlignment.Center, VerticalAlignment.Center);
            canvas.RestoreState();
            return;
        }

        var ringDiameter = Math.Min(h - 16f, Math.Min(156f, w * 0.44f));
        var thickness = Math.Clamp(ringDiameter * 0.24f, 18f, 30f);
        var cx = ringDiameter / 2f + 10f;
        var cy = h / 2f;
        var radius = (ringDiameter - thickness) / 2f;

        // Track ring
        canvas.StrokeColor = EmptyRingColor;
        canvas.StrokeSize = thickness;
        canvas.DrawCircle(cx, cy, radius);

        float startAngle = 90f; // top (12 o'clock) in MAUI DrawArc coords (CCW from 3 o'clock = 0)
        foreach (var s in positive)
        {
            var fraction = s.Value / total;
            var sweep = (float)(fraction * 360.0);
            var endAngle = startAngle - sweep;

            canvas.StrokeColor = s.SliceColor;
            canvas.StrokeSize = thickness;
            canvas.StrokeLineCap = LineCap.Butt;

            if (positive.Count == 1)
            {
                canvas.DrawCircle(cx, cy, radius);
            }
            else
            {
                // DrawArc draws counter-clockwise or clockwise depending on platform; pass clockwise:true for clean sequential slices
                var left = cx - radius;
                var top = cy - radius;
                canvas.DrawArc(left, top, radius * 2f, radius * 2f, startAngle, endAngle, clockwise: true, closed: false);
            }

            // Percentage label directly on slice when >= 10%
            if (fraction >= 0.10)
            {
                var midDeg = startAngle - sweep / 2f;
                var rad = midDeg * Math.PI / 180.0;
                var lx = cx + (float)(Math.Cos(rad) * radius);
                var ly = cy - (float)(Math.Sin(rad) * radius);
                var lum = 0.299 * s.SliceColor.Red + 0.587 * s.SliceColor.Green + 0.114 * s.SliceColor.Blue;
                canvas.FontColor = lum > 0.52 ? Color.FromArgb("#04121E") : Colors.White;
                canvas.FontSize = 9.5f;
                canvas.DrawString($"{fraction * 100:0}%", lx - 16, ly - 7, 32, 14, HorizontalAlignment.Center, VerticalAlignment.Center);
            }

            startAngle = endAngle;
        }

        // Center total readout
        canvas.FontColor = MutedColor;
        canvas.FontSize = 9.5f;
        canvas.DrawString(CenterTitle, cx - radius, cy - 16, radius * 2, 12, HorizontalAlignment.Center, VerticalAlignment.Center);
        canvas.FontColor = TextColor;
        canvas.FontSize = 14f;
        canvas.DrawString(CenterValue, cx - radius, cy - 2, radius * 2, 18, HorizontalAlignment.Center, VerticalAlignment.Center);

        // Right-hand legend with exact values and %
        var legX = cx + ringDiameter / 2f + 16f;
        var legW = Math.Max(60f, w - legX - 8f);
        var rowH = Math.Min(30f, Math.Max(20f, (h - 16f) / positive.Count));
        var startY = cy - (positive.Count * rowH) / 2f;

        for (int i = 0; i < positive.Count; i++)
        {
            var s = positive[i];
            var pct = s.Value / total * 100.0;
            var y = startY + i * rowH;

            canvas.FillColor = s.SliceColor;
            canvas.FillRoundedRectangle(legX, y + (rowH - 10) / 2f, 10, 10, 3);

            canvas.FontColor = TextColor;
            canvas.FontSize = 11.5f;
            canvas.DrawString(s.Label, legX + 16, y, legW * 0.45f, rowH, HorizontalAlignment.Left, VerticalAlignment.Center);

            canvas.FontColor = MutedColor;
            canvas.FontSize = 10.5f;
            canvas.DrawString($"{s.FormattedValue} · {pct:0}%", legX + 16 + legW * 0.42f, y, legW * 0.58f - 16, rowH, HorizontalAlignment.Right, VerticalAlignment.Center);
        }

        canvas.RestoreState();
    }
}

public sealed class HorizontalCategoryBarDrawable : IDrawable
{
    public IReadOnlyList<CategoryBarItem> Items { get; set; } = [];
    public Color TextColor { get; set; } = Color.FromArgb("#E2E8F0");
    public Color TrackColor { get; set; } = Color.FromArgb("#1E293B");
    public bool ShowPercentage { get; set; } = true;
    public string EmptyText { get; set; } = "No expenses logged yet";

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.SaveState();
        if (Items.Count == 0)
        {
            canvas.FontColor = Color.FromArgb("#94A3B8");
            canvas.FontSize = 12;
            canvas.DrawString(EmptyText, 0, 0, dirtyRect.Width, dirtyRect.Height, HorizontalAlignment.Center, VerticalAlignment.Center);
            canvas.RestoreState();
            return;
        }

        var max = Math.Max(0.01, Items.Max(i => i.Value));
        var total = Math.Max(0.01, Items.Sum(i => i.Value));
        var usableH = Math.Max(34f, dirtyRect.Height - 12f);
        var rowH = Math.Min(36f, usableH / Items.Count);
        var barH = Math.Clamp(rowH * 0.25f, 5f, 8f);
        var barW = Math.Max(60f, dirtyRect.Width - 16f);

        for (int i = 0; i < Items.Count; i++)
        {
            var it = Items[i];
            var y = 6f + i * rowH;
            var rightText = ShowPercentage
                ? $"{it.FormattedValue} ({it.Value / total * 100:0}%)"
                : it.FormattedValue;

            canvas.FontSize = 12;
            canvas.FontColor = TextColor;
            canvas.DrawString(it.Label, 8, y, barW * 0.54f, 16, HorizontalAlignment.Left, VerticalAlignment.Center);
            canvas.DrawString(rightText, 8 + barW * 0.52f, y, barW * 0.48f, 16, HorizontalAlignment.Right, VerticalAlignment.Center);

            var trackY = y + Math.Min(19f, rowH - barH - 2f);
            canvas.FillColor = TrackColor;
            canvas.FillRoundedRectangle(8, trackY, barW, barH, 4);

            var fill = (float)(it.Value / max) * barW;
            canvas.FillColor = it.BarColor;
            canvas.FillRoundedRectangle(8, trackY, Math.Max(6f, fill), barH, 4);
        }
        canvas.RestoreState();
    }
}
