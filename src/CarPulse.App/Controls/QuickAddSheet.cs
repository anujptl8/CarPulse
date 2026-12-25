using CarPulse.App.Views;
using Microsoft.Maui.Controls.Shapes;

namespace CarPulse.App.Controls;

/// <summary>
/// Custom rounded bottom-sheet modal for quick logging (Refueling, Cost, Reminder, Record trip).
/// </summary>
public sealed class QuickAddSheet : ContentPage
{
    private readonly Border _sheet;
    private bool _closing;
    private bool _navigating;

    private QuickAddSheet()
    {
        BackgroundColor = Color.FromArgb("#88000000");

        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var sheetBg = isDark ? Color.FromArgb("#1A2230") : Colors.White;
        var textCol = isDark ? Color.FromArgb("#F1F5F9") : Color.FromArgb("#0F172A");
        var handleCol = isDark ? Color.FromArgb("#475569") : Color.FromArgb("#CBD5E1");
        var divCol = isDark ? Color.FromArgb("#293548") : Color.FromArgb("#E2E8F0");

        var itemsStack = new VerticalStackLayout { Spacing = 2 };

        itemsStack.Add(new BoxView
        {
            WidthRequest = 38,
            HeightRequest = 4,
            CornerRadius = 2,
            Color = handleCol,
            HorizontalOptions = LayoutOptions.Center,
            Margin = new Thickness(0, 2, 0, 10)
        });

        itemsStack.Add(BuildRow("nav_fuel.png", "Refueling", "Log fuel amount, cost & odometer", Color.FromArgb("#14B8A6"), textCol, async () =>
            await SelectRouteAsync(nameof(FuelEntryEditorPage))));

        itemsStack.Add(BuildRow("nav_service.png", "Cost", "Service, part replacement or other expense", Color.FromArgb("#38BDF8"), textCol, async () =>
            await SelectRouteAsync(nameof(ExpenseEditorPage))));

        itemsStack.Add(BuildRow("nav_reminders.png", "Add reminder", "Due by odometer and/or date", Color.FromArgb("#F59E0B"), textCol, async () =>
            await SelectRouteAsync(nameof(RemindersPage))));

        itemsStack.Add(new BoxView { HeightRequest = 1, Color = divCol, Margin = new Thickness(0, 6) });

        var cancelBtn = new Button
        {
            Text = "Cancel",
            BackgroundColor = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4"),
            BorderColor = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE"),
            BorderWidth = 1,
            TextColor = isDark ? Colors.White : Color.FromArgb("#0B1324"),
            FontFamily = "OpenSansSemibold",
            FontSize = 14,
            CornerRadius = 12,
            MinimumHeightRequest = 42
        };
        cancelBtn.Clicked += async (_, _) => await CloseAsync();
        itemsStack.Add(cancelBtn);

        _sheet = new Border
        {
            BackgroundColor = sheetBg,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(24, 24, 0, 0) },
            Padding = new Thickness(18, 12, 18, 26),
            VerticalOptions = LayoutOptions.End,
            TranslationY = 320,
            Content = itemsStack
        };

        var dismissTap = new TapGestureRecognizer();
        dismissTap.Tapped += async (_, _) => await CloseAsync();
        var backdrop = new BoxView { BackgroundColor = Colors.Transparent };
        backdrop.GestureRecognizers.Add(dismissTap);

        var root = new Grid();
        root.Add(backdrop);
        root.Add(_sheet);
        Content = root;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _sheet.TranslateToAsync(0, 0, 200, Easing.CubicOut);
    }

    private static View BuildRow(string icon, string title, string subtitle, Color badgeColor, Color textColor, Func<Task> onTap)
    {
        var grid = new Grid
        {
            ColumnDefinitions =
            [
                new ColumnDefinition(42),
                new ColumnDefinition(GridLength.Star)
            ],
            ColumnSpacing = 14,
            Padding = new Thickness(8, 12)
        };

        grid.Add(new Border
        {
            WidthRequest = 40,
            HeightRequest = 40,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            BackgroundColor = badgeColor.WithAlpha(0.18f),
            VerticalOptions = LayoutOptions.Center,
            Content = new Image
            {
                Source = icon,
                WidthRequest = 22,
                HeightRequest = 22,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center
            }
        }, 0, 0);

        var labels = new VerticalStackLayout { Spacing = 1, VerticalOptions = LayoutOptions.Center };
        labels.Add(new Label { Text = title, TextColor = textColor, FontFamily = "OpenSansSemibold", FontSize = 16 });
        labels.Add(new Label { Text = subtitle, TextColor = Color.FromArgb("#94A3B8"), FontSize = 12 });
        grid.Add(labels, 1, 0);

        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await onTap();
        grid.GestureRecognizers.Add(tap);
        return grid;
    }

    private async Task SelectRouteAsync(string route)
    {
        if (_navigating || _closing) return;
        _navigating = true;
        await CloseAsync();
        if (Shell.Current != null)
            await Shell.Current.GoToAsync(route);
    }

    private async Task CloseAsync()
    {
        if (_closing) return;
        _closing = true;
        await _sheet.TranslateToAsync(0, 320, 150, Easing.CubicIn);
        if (Shell.Current?.Navigation.ModalStack.LastOrDefault() == this)
            await Shell.Current.Navigation.PopModalAsync(animated: false);
    }

    public static async Task OpenAsync()
    {
        if (Shell.Current == null) return;
        await Shell.Current.Navigation.PushModalAsync(new QuickAddSheet(), animated: false);
    }
}
