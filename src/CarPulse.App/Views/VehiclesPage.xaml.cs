using CarPulse.App.Services;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

public partial class VehiclesPage : ContentPage
{
    private readonly AppStateService _state;
    private bool _subscribed;

    public VehiclesPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!_subscribed)
        {
            _subscribed = true;
            _state.DataChanged += OnDataChanged;
        }
        await LoadAsync();
    }

    protected override void OnDisappearing()
    {
        if (_subscribed)
        {
            _subscribed = false;
            _state.DataChanged -= OnDataChanged;
        }
        base.OnDisappearing();
    }

    private void OnDataChanged() => MainThread.BeginInvokeOnMainThread(async () =>
    {
        try { await LoadAsync(); } catch { }
    });

    private async Task LoadAsync()
    {
        var active = await _state.EnsureActiveVehicleAsync();
        var vehicles = await _state.Database.GetVehiclesAsync();
        var s = _state.Settings;
        var dLabel = UnitConverter.DistanceLabel(s.DistanceUnit);
        var vLabel = UnitConverter.VolumeLabel(s.VolumeUnit);
        var eLabel = UnitConverter.EfficiencyLabel(s.EfficiencyUnit);
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;

        VehiclesStack.Children.Clear();
        foreach (var v in vehicles)
        {
            var isActive = v.Id == active.Id;
            var latestOdo = await _state.Database.GetLatestOdometerKmAsync(v);

            var card = new Border
            {
                BackgroundColor = isDark ? Color.FromArgb("#131D31") : Colors.White,
                Stroke = isActive ? Color.FromArgb("#14B8A6") : (isDark ? Color.FromArgb("#24344F") : Color.FromArgb("#E2E8F0")),
                StrokeThickness = isActive ? 2 : 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
                Padding = new Thickness(0)
            };

            var content = new VerticalStackLayout { Spacing = 0 };

            if (!string.IsNullOrWhiteSpace(v.PhotoPath) && File.Exists(v.PhotoPath))
            {
                var photoGrid = new Grid { HeightRequest = 155 };
                photoGrid.Add(new Image
                {
                    Source = ImageSource.FromFile(v.PhotoPath),
                    HeightRequest = 155,
                    Aspect = Aspect.AspectFill
                });
                if (isActive)
                {
                    photoGrid.Add(new Border
                    {
                        BackgroundColor = Color.FromArgb("#0D9488"),
                        StrokeThickness = 0,
                        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
                        Padding = new Thickness(10, 4),
                        Margin = new Thickness(12),
                        HorizontalOptions = LayoutOptions.End,
                        VerticalOptions = LayoutOptions.Start,
                        Content = new Label { Text = "ACTIVE", TextColor = Colors.White, FontSize = 11, FontFamily = "OpenSansSemibold" }
                    });
                }
                content.Add(photoGrid);
            }
            else
            {
                Color accent;
                try { accent = Color.FromArgb(v.ColorHex); } catch { accent = Color.FromArgb("#0D9488"); }
                var banner = new Grid
                {
                    HeightRequest = 86,
                    BackgroundColor = accent.WithAlpha(0.18f),
                    Padding = new Thickness(16)
                };
                banner.Add(new Label
                {
                    Text = v.Type == Core.Models.VehicleType.Motorcycle ? "🏍" : "🚗",
                    FontSize = 38,
                    HorizontalOptions = LayoutOptions.Start,
                    VerticalOptions = LayoutOptions.Center
                });
                if (isActive)
                {
                    banner.Add(new Border
                    {
                        BackgroundColor = Color.FromArgb("#0D9488"),
                        StrokeThickness = 0,
                        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
                        Padding = new Thickness(10, 4),
                        HorizontalOptions = LayoutOptions.End,
                        VerticalOptions = LayoutOptions.Center,
                        Content = new Label { Text = "ACTIVE", TextColor = Colors.White, FontSize = 11, FontFamily = "OpenSansSemibold" }
                    });
                }
                content.Add(banner);
            }

            var footer = new Grid
            {
                ColumnDefinitions =
                [
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Auto),
                    new ColumnDefinition(GridLength.Auto)
                ],
                ColumnSpacing = 8,
                Padding = new Thickness(14, 12)
            };

            var info = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
            info.Add(new Label { Text = v.Name, FontFamily = "OpenSansSemibold", FontSize = 17 });
            var subParts = new List<string> { $"{dLabel} · {vLabel} · {eLabel}" };
            subParts.Add(v.PrimaryFuelType.ToString());
            if (latestOdo > 0) subParts.Add($"{UnitConverter.FromKm(latestOdo, s.DistanceUnit):N0} {dLabel}");
            info.Add(new Label { Text = string.Join(" · ", subParts), FontSize = 12, TextColor = Color.FromArgb("#94A3B8") });
            footer.Add(info, 0, 0);

            if (!isActive)
            {
                var useBtn = new Button
                {
                    Text = "Use",
                    FontSize = 12,
                    Padding = new Thickness(12, 4),
                    MinimumHeightRequest = 36,
                    BackgroundColor = Color.FromArgb("#0D9488"),
                    TextColor = Colors.White
                };
                useBtn.Clicked += (_, _) => _state.SetActiveVehicle(v);
                footer.Add(useBtn, 1, 0);
            }

            var editBtn = new Button
            {
                Text = "Edit",
                FontSize = 12,
                Padding = new Thickness(12, 4),
                MinimumHeightRequest = 36,
                BackgroundColor = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4"),
                BorderColor = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE"),
                BorderWidth = 1,
                TextColor = isDark ? Colors.White : Color.FromArgb("#0B1324")
            };
            editBtn.Clicked += async (_, _) => await Shell.Current.GoToAsync($"{nameof(VehicleEditorPage)}?id={Uri.EscapeDataString(v.Id)}");
            footer.Add(editBtn, 2, 0);

            content.Add(footer);
            card.Content = content;
            VehiclesStack.Children.Add(card);
        }
    }

    private async void OnAddVehicleClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(VehicleEditorPage));
}
