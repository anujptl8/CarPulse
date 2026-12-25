using CarPulse.Core.Services;

namespace CarPulse.App.Controls;

public sealed class SimpleLineChartDrawable : IDrawable
{
    public IReadOnlyList<ChartPoint> Points { get; set; } = [];
    public Color LineColor { get; set; } = Color.FromArgb("#14B8A6");
    public Color TextColor { get; set; } = Color.FromArgb("#94A3B8");
    public Color GridColor { get; set; } = Color.FromArgb("#24344F");
    public double? AverageLineValue { get; set; }
    public string EmptyText { get; set; } = "Add at least 2 entries to plot trend";
    public string ValueFormat { get; set; } = "0.#";

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.SaveState();
        var w = dirtyRect.Width;
        var h = dirtyRect.Height;

        if (Points.Count < 2)
        {
            canvas.FontColor = TextColor;
            canvas.FontSize = 12;
            canvas.DrawString(EmptyText, 0, 0, w, h, HorizontalAlignment.Center, VerticalAlignment.Center);
            canvas.RestoreState();
            return;
        }

        const float padLeft = 40f;
        const float padRight = 14f;
        const float padTop = 14f;
        const float padBottom = 22f;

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
            min -= 1;
            max += 1;
            span = max - min;
        }
        else
        {
            min -= span * 0.15;
            max += span * 0.15;
            span = max - min;
        }

        float YFor(double v) => padTop + plotH - (float)((v - min) / span) * plotH;
        float XFor(int i) => padLeft + (Points.Count == 1 ? plotW / 2 : plotW * i / (Points.Count - 1));

        // Grid lines + Y labels
        canvas.StrokeSize = 1f;
        canvas.StrokeColor = GridColor;
        canvas.FontColor = TextColor;
        canvas.FontSize = 10;

        var yFormat = span < 2.0 ? "0.##" : ValueFormat;
        for (int g = 0; g <= 2; g++)
        {
            var val = min + (span * g / 2.0);
            var y = YFor(val);
            canvas.DrawLine(padLeft, y, w - padRight, y);
            canvas.DrawString(val.ToString(yFormat), 0, y - 7, padLeft - 6, 14, HorizontalAlignment.Right, VerticalAlignment.Center);
        }

        // Average dashed line
        if (AverageLineValue.HasValue)
        {
            var ay = YFor(AverageLineValue.Value);
            canvas.SaveState();
            canvas.StrokeColor = LineColor.WithAlpha(0.55f);
            canvas.StrokeSize = 1.2f;
            canvas.StrokeDashPattern = [4f, 4f];
            canvas.DrawLine(padLeft, ay, w - padRight, ay);
            canvas.RestoreState();
        }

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

        // Dots
        canvas.FillColor = LineColor;
        for (int i = 0; i < Points.Count; i++)
            canvas.FillCircle(XFor(i), YFor(Points[i].Value), 3.5f);

        // First & Last X labels
        canvas.FontColor = TextColor;
        canvas.FontSize = 10;
        canvas.DrawString(Points[0].Label, padLeft, h - 18, 60, 16, HorizontalAlignment.Left, VerticalAlignment.Center);
        canvas.DrawString(Points[^1].Label, w - padRight - 60, h - 18, 60, 16, HorizontalAlignment.Right, VerticalAlignment.Center);

        canvas.RestoreState();
    }
}

public sealed class MonthlySpendBarDrawable : IDrawable
{
    public IReadOnlyList<MonthlySpendBar> Bars { get; set; } = [];
    public Color FuelColor { get; set; } = Color.FromArgb("#14B8A6");
    public Color ServiceColor { get; set; } = Color.FromArgb("#38BDF8");
    public Color OtherColor { get; set; } = Color.FromArgb("#F59E0B");
    public Color TextColor { get; set; } = Color.FromArgb("#94A3B8");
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
        const float padTop = 12f;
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
            var txt = val >= 1000 ? $"{val / 1000:0.#}k" : $"{val:0}";
            canvas.DrawString(txt, 0, y - 7, padLeft - 6, 14, HorizontalAlignment.Right, VerticalAlignment.Center);
        }

        var slotW = plotW / Bars.Count;
        var barW = Math.Min(26f, slotW * 0.56f);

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
            if (b.OtherCost > 0)
            {
                var bh = (float)(b.OtherCost / max) * plotH;
                canvas.FillColor = OtherColor;
                canvas.FillRoundedRectangle(x, curY - bh, barW, bh, 3f);
            }

            canvas.FontColor = TextColor;
            canvas.FontSize = 10;
            canvas.DrawString(b.Label, padLeft + i * slotW, h - 18, slotW, 16, HorizontalAlignment.Center, VerticalAlignment.Center);
        }

        canvas.RestoreState();
    }
}

public sealed record CategoryBarItem(string Label, double Value, string FormattedValue, Color BarColor);

public sealed class SimpleBarChartDrawable : IDrawable
{
    public IReadOnlyList<(string Label, double Value)> Bars { get; set; } = [];
    public Color BarColor { get; set; } = Color.FromArgb("#38BDF8");
    public Color TextColor { get; set; } = Color.FromArgb("#94A3B8");
    public Color GridColor { get; set; } = Color.FromArgb("#24344F");
    public string EmptyText { get; set; } = "No data yet";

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
        const float padTop = 12f;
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
            var txt = val >= 1000 ? $"{val / 1000:0.#}k" : $"{val:0}";
            canvas.DrawString(txt, 0, y - 7, padLeft - 6, 14, HorizontalAlignment.Right, VerticalAlignment.Center);
        }

        var slotW = plotW / Bars.Count;
        var barW = Math.Min(26f, slotW * 0.56f);
        canvas.FillColor = BarColor;
        for (int i = 0; i < Bars.Count; i++)
        {
            var b = Bars[i];
            if (b.Value > 0)
            {
                var x = padLeft + i * slotW + (slotW - barW) / 2f;
                var bh = (float)(b.Value / max) * plotH;
                canvas.FillRoundedRectangle(x, padTop + plotH - bh, barW, bh, 4f);
            }
            canvas.DrawString(b.Label, padLeft + i * slotW, h - 18, slotW, 16, HorizontalAlignment.Center, VerticalAlignment.Center);
        }
        canvas.RestoreState();
    }
}

public sealed class HorizontalCategoryBarDrawable : IDrawable
{
    public IReadOnlyList<CategoryBarItem> Items { get; set; } = [];
    public Color TextColor { get; set; } = Color.FromArgb("#E2E8F0");
    public Color TrackColor { get; set; } = Color.FromArgb("#1E293B");

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.SaveState();
        if (Items.Count == 0)
        {
            canvas.FontColor = Color.FromArgb("#94A3B8");
            canvas.FontSize = 12;
            canvas.DrawString("No expenses logged yet", 0, 0, dirtyRect.Width, dirtyRect.Height, HorizontalAlignment.Center, VerticalAlignment.Center);
            canvas.RestoreState();
            return;
        }

        var max = Math.Max(0.01, Items.Max(i => i.Value));
        var usableH = Math.Max(34f, dirtyRect.Height - 12f);
        var rowH = Math.Min(34f, usableH / Items.Count);
        var barH = Math.Clamp(rowH * 0.25f, 4f, 8f);
        var barW = Math.Max(60f, dirtyRect.Width - 16f);

        for (int i = 0; i < Items.Count; i++)
        {
            var it = Items[i];
            var y = 6f + i * rowH;
            canvas.FontSize = 12;
            canvas.FontColor = TextColor;
            canvas.DrawString(it.Label, 8, y, barW * 0.65f, 16, HorizontalAlignment.Left, VerticalAlignment.Center);
            canvas.DrawString(it.FormattedValue, 8 + barW * 0.65f, y, barW * 0.35f, 16, HorizontalAlignment.Right, VerticalAlignment.Center);

            var trackY = y + Math.Min(18f, rowH - barH - 2f);
            canvas.FillColor = TrackColor;
            canvas.FillRoundedRectangle(8, trackY, barW, barH, 4);

            var fill = (float)(it.Value / max) * barW;
            canvas.FillColor = it.BarColor;
            canvas.FillRoundedRectangle(8, trackY, Math.Max(6f, fill), barH, 4);
        }
        canvas.RestoreState();
    }
}
