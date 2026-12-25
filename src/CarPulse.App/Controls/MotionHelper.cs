namespace CarPulse.App.Controls;

/// <summary>
/// Lightweight, snappy 120 Hz-friendly motion helpers for Car Pulse.
/// </summary>
public static class MotionHelper
{
    public static async Task AnimateEntranceAsync(VisualElement container)
    {
        try
        {
            if (container is Layout layout)
            {
                var items = layout.Children.OfType<VisualElement>().Take(8).ToList();
                foreach (var el in items)
                {
                    el.Opacity = 0;
                    el.TranslationY = 14;
                }

                var tasks = new List<Task>(items.Count * 2);
                for (int i = 0; i < items.Count; i++)
                {
                    var el = items[i];
                    var delay = (uint)(i * 28);
                    tasks.Add(FadeAndSlideAsync(el, delay));
                }
                await Task.WhenAll(tasks);
            }
            else
            {
                container.Opacity = 0;
                container.TranslationY = 12;
                await FadeAndSlideAsync(container, 0);
            }
        }
        catch { }
    }

    private static async Task FadeAndSlideAsync(VisualElement el, uint delayMs)
    {
        if (delayMs > 0) await Task.Delay((int)delayMs);
        await Task.WhenAll(
            el.FadeToAsync(1, 220, Easing.CubicOut),
            el.TranslateToAsync(0, 0, 240, Easing.CubicOut));
    }

    public static async Task PulseFabAsync(VisualElement? fab)
    {
        if (fab == null) return;
        await Task.WhenAll(
            fab.ScaleToAsync(0.88, 70, Easing.CubicOut),
            fab.RotateToAsync(45, 90, Easing.CubicOut));
        await Task.WhenAll(
            fab.ScaleToAsync(1.0, 120, Easing.SpringOut),
            fab.RotateToAsync(0, 120, Easing.CubicOut));
    }

    public static async Task CrossfadeAsync(VisualElement show, VisualElement? hide = null)
    {
        if (hide != null) hide.IsVisible = false;
        show.Opacity = 0;
        show.TranslationY = 8;
        show.IsVisible = true;
        await Task.WhenAll(
            show.FadeToAsync(1, 180, Easing.CubicOut),
            show.TranslateToAsync(0, 0, 180, Easing.CubicOut));
    }
}
