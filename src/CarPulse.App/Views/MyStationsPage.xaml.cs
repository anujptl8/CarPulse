using CarPulse.App.Services;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

public partial class MyStationsPage : ContentPage
{
    private readonly AppStateService _state;

    public MyStationsPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        var vehicle = await _state.EnsureActiveVehicleAsync();
        var fuel = await _state.Database.GetFuelEntriesAsync(vehicle.Id);
        var s = _state.Settings;
        var cur = s.CurrencySymbol;
        var vLabel = UnitConverter.VolumeLabel(s.VolumeUnit);

        var groups = fuel
            .Where(f => !string.IsNullOrWhiteSpace(f.StationName))
            .GroupBy(f => new
            {
                Name = f.StationName.Trim().ToLowerInvariant(),
                Tank = vehicle.IsBiFuel ? (f.TankNumber <= 0 ? 1 : f.TankNumber) : 1
            })
            .Select(g => new
            {
                Name = g.First().StationName.Trim(),
                Tank = g.Key.Tank,
                Count = g.Count(),
                TotalVol = g.Sum(x => x.VolumeLiters),
                TotalCost = g.Sum(x => x.TotalCost),
                LastPrice = g.OrderByDescending(x => x.OccurredAtUtc).First().PricePerLiter,
                MinPrice = g.Where(x => x.PricePerLiter > 0).Select(x => x.PricePerLiter).DefaultIfEmpty(0).Min(),
                AvgPrice = g.Sum(x => x.VolumeLiters) > 0 ? g.Sum(x => x.TotalCost) / g.Sum(x => x.VolumeLiters) : 0
            })
            .OrderByDescending(x => x.Count)
            .ToList();

        StationsStack.Children.Clear();
        if (groups.Count == 0)
        {
            StationsStack.Children.Add(new Label
            {
                Text = "No station names logged yet. Add a station under 'More details' when logging a refuel.",
                Style = (Style)Application.Current!.Resources["MutedLabel"],
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(16, 40)
            });
            return;
        }

        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var totalTextColor = isDark ? Color.FromArgb("#CBD5E1") : Color.FromArgb("#475569");
        foreach (var st in groups)
        {
            var card = new Border
            {
                BackgroundColor = isDark ? Color.FromArgb("#131D31") : Colors.White,
                Stroke = isDark ? Color.FromArgb("#24344F") : Color.FromArgb("#E2E8F0"),
                StrokeThickness = 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
                Padding = new Thickness(12)
            };

            var col = new VerticalStackLayout { Spacing = 4 };
            var top = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)] };
            var title = vehicle.IsBiFuel ? $"{st.Name} · Tank {st.Tank}" : st.Name;
            top.Add(new Label { Text = title, FontFamily = "OpenSansSemibold", FontSize = 15 }, 0, 0);
            top.Add(new Label { Text = $"{st.Count} {(st.Count == 1 ? "visit" : "visits")}", FontSize = 12, TextColor = Color.FromArgb("#14B8A6") }, 1, 0);
            col.Add(top);

            var avgDisp = UnitConverter.ConvertPricePerLiterToDisplay(st.AvgPrice, s.VolumeUnit);
            var minDisp = UnitConverter.ConvertPricePerLiterToDisplay(st.MinPrice, s.VolumeUnit);
            var lastDisp = UnitConverter.ConvertPricePerLiterToDisplay(st.LastPrice, s.VolumeUnit);
            var volDisp = UnitConverter.FromLiters(st.TotalVol, s.VolumeUnit);

            col.Add(new Label { Text = $"Last: {cur}{lastDisp:0.##}/{vLabel} · Avg: {cur}{avgDisp:0.##} · Best: {cur}{minDisp:0.##}", FontSize = 12, TextColor = Color.FromArgb("#94A3B8") });
            col.Add(new Label { Text = $"Total: {volDisp:0.##} {vLabel} · {cur}{st.TotalCost:N0}", FontSize = 12, TextColor = totalTextColor });
            card.Content = col;
            StationsStack.Children.Add(card);
        }
    }
}
