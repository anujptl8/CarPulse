using CarPulse.Core.Models;

namespace CarPulse.App.Controls;

/// <summary>
/// Animated 5-pill duration bar: 1M, 3M, 6M, 1Y, All.
/// Selecting a pill smoothly stretches it horizontally (2.15*) and shrinks siblings (0.85*),
/// switching the selected label to its full name.
/// </summary>
public sealed class PeriodToggleBar : ContentView
{
    private sealed record PillMeta(DashboardPeriod Period, string ShortLabel, string LongLabel);

    private static readonly PillMeta[] Items =
    [
        new(DashboardPeriod.ThisMonth, "1M", "1 Month"),
        new(DashboardPeriod.Last3Months, "3M", "3 Months"),
        new(DashboardPeriod.Last6Months, "6M", "6 Months"),
        new(DashboardPeriod.ThisYear, "1Y", "1 Year"),
        new(DashboardPeriod.AllTime, "All", "All Time")
    ];

    private readonly Grid _grid;
    private readonly Border _container;
    private readonly Button[] _buttons = new Button[Items.Length];
    private readonly double[] _weights = new double[Items.Length];

    public DashboardPeriod SelectedPeriod { get; private set; } = DashboardPeriod.AllTime;
    public event EventHandler<DashboardPeriod>? PeriodChanged;

    public PeriodToggleBar()
    {
        _grid = new Grid
        {
            ColumnSpacing = 5,
            Padding = new Thickness(4)
        };

        for (int i = 0; i < Items.Length; i++)
        {
            _weights[i] = Items[i].Period == SelectedPeriod ? 2.15 : 0.85;
            _grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(_weights[i], GridUnitType.Star)));

            var idx = i;
            var btn = new Button
            {
                Text = Items[i].Period == SelectedPeriod ? Items[i].LongLabel : Items[i].ShortLabel,
                FontSize = 11.5,
                FontFamily = "OpenSansSemibold",
                CornerRadius = 11,
                Padding = new Thickness(4, 0),
                MinimumHeightRequest = 36,
                HeightRequest = 36,
                LineBreakMode = LineBreakMode.NoWrap
            };
            btn.Clicked += (_, _) => Select(Items[idx].Period, animate: true, raiseEvent: true);
            _buttons[i] = btn;
            _grid.Add(btn, i, 0);
        }

        _container = new Border
        {
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
            Padding = 0,
            Content = _grid
        };
        Content = _container;

        ApplyVisualColors();
    }

    public void RefreshThemeColors() => ApplyVisualColors();

    public void Select(DashboardPeriod period, bool animate = true, bool raiseEvent = false)
    {
        SelectedPeriod = period;
        var targets = new double[Items.Length];
        for (int i = 0; i < Items.Length; i++)
        {
            var isSel = Items[i].Period == period;
            targets[i] = isSel ? 2.15 : 0.85;
            _buttons[i].Text = isSel ? Items[i].LongLabel : Items[i].ShortLabel;
        }

        ApplyVisualColors();

        if (!animate)
        {
            for (int i = 0; i < Items.Length; i++)
            {
                _weights[i] = targets[i];
                _grid.ColumnDefinitions[i].Width = new GridLength(_weights[i], GridUnitType.Star);
            }
        }
        else
        {
            var starts = (double[])_weights.Clone();
            var anim = new Animation(progress =>
            {
                for (int i = 0; i < Items.Length; i++)
                {
                    var w = starts[i] + (targets[i] - starts[i]) * progress;
                    _weights[i] = w;
                    _grid.ColumnDefinitions[i].Width = new GridLength(w, GridUnitType.Star);
                }
            });
            anim.Commit(this, "PeriodStretch", length: 220, easing: Easing.CubicOut);
        }

        if (raiseEvent)
            PeriodChanged?.Invoke(this, period);
    }

    private void ApplyVisualColors()
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        _container.BackgroundColor = isDark ? Color.FromArgb("#101829") : Color.FromArgb("#DCE6F4");
        _container.Stroke = isDark ? Color.FromArgb("#3D5578") : Color.FromArgb("#94A3B8");
        var activeBg = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E");
        var activeFg = isDark ? Color.FromArgb("#041E1D") : Colors.White;
        var idleBg = isDark ? Color.FromArgb("#1A2840") : Color.FromArgb("#EEF3FA");
        var idleFg = isDark ? Color.FromArgb("#E2E8F0") : Color.FromArgb("#1E293B");

        for (int i = 0; i < Items.Length; i++)
        {
            var isSel = Items[i].Period == SelectedPeriod;
            _buttons[i].BackgroundColor = isSel ? activeBg : idleBg;
            _buttons[i].TextColor = isSel ? activeFg : idleFg;
        }
    }
}
