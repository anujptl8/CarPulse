using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;
using Microsoft.Maui.Controls.Shapes;

namespace CarPulse.App.Views;

public partial class ChecklistsPage : ContentPage
{
    private readonly AppStateService _state;
    private Vehicle? _vehicle;
    private double _currentOdoKm;
    private readonly HashSet<string> _expandedIds = new(StringComparer.Ordinal);

    public ChecklistsPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        _vehicle = await _state.EnsureActiveVehicleAsync();
        _currentOdoKm = await _state.Database.GetLatestOdometerKmAsync(_vehicle);
        var lists = await _state.Database.GetChecklistsAsync(_vehicle.Id);
        var s = _state.Settings;
        var dLabel = UnitConverter.DistanceLabel(s.DistanceUnit);

        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var cardBg = isDark ? Color.FromArgb("#101829") : Colors.White;
        var borderCol = isDark ? Color.FromArgb("#22324C") : Color.FromArgb("#DCE5F2");
        var mutedCol = isDark ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569");
        var trackCol = isDark ? Color.FromArgb("#1E2C44") : Color.FromArgb("#DDE6F4");
        var secBg = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4");
        var secBorder = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE");
        var secFg = isDark ? Colors.White : Color.FromArgb("#0B1324");

        ChecklistsStack.Children.Clear();
        foreach (var cl in lists)
        {
            var total = cl.Items.Count;
            var checkedCount = cl.Items.Count(i => i.IsChecked);
            var pct = total > 0 ? (double)checkedCount / total : 0;
            var allDone = total > 0 && checkedCount == total;
            var expanded = _expandedIds.Contains(cl.Id);
            var accent = allDone ? Color.FromArgb("#10B981") : Color.FromArgb("#0D9488");

            var card = new Border
            {
                BackgroundColor = cardBg,
                Stroke = allDone ? accent : borderCol,
                StrokeThickness = allDone ? 1.5 : 1,
                StrokeShape = new RoundRectangle { CornerRadius = 16 },
                Padding = new Thickness(12)
            };

            var col = new VerticalStackLayout { Spacing = 8 };

            // Header (tap to expand/collapse)
            var header = new Grid { ColumnDefinitions = [new ColumnDefinition(38), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 10 };
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) =>
            {
                if (!_expandedIds.Add(cl.Id)) _expandedIds.Remove(cl.Id);
                await LoadAsync();
            };
            header.GestureRecognizers.Add(tap);

            header.Add(new Border
            {
                WidthRequest = 36,
                HeightRequest = 36,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                BackgroundColor = accent.WithAlpha(0.18f),
                VerticalOptions = LayoutOptions.Center,
                Content = new Label { Text = cl.IconGlyph, FontSize = 18, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center }
            }, 0, 0);

            var titles = new VerticalStackLayout { Spacing = 1, VerticalOptions = LayoutOptions.Center };
            titles.Add(new Label { Text = cl.Title, FontFamily = "OpenSansSemibold", FontSize = 15 });
            if (!string.IsNullOrWhiteSpace(cl.Subtitle))
                titles.Add(new Label { Text = cl.Subtitle, FontSize = 11.5, TextColor = mutedCol });
            header.Add(titles, 1, 0);

            header.Add(new Label
            {
                Text = $"{checkedCount}/{total} {(expanded ? "▾" : "▸")}",
                FontFamily = "OpenSansSemibold",
                FontSize = 13,
                TextColor = allDone ? Color.FromArgb("#10B981") : mutedCol,
                VerticalOptions = LayoutOptions.Center
            }, 2, 0);
            col.Add(header);

            // Progress bar
            var barGrid = new Grid
            {
                HeightRequest = 6,
                ColumnDefinitions =
                [
                    new ColumnDefinition(new GridLength(Math.Max(0.005, pct), GridUnitType.Star)),
                    new ColumnDefinition(new GridLength(Math.Max(0.005, 1.0 - pct), GridUnitType.Star))
                ]
            };
            barGrid.Add(new Border { BackgroundColor = accent, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 3 } }, 0, 0);
            col.Add(new Border { BackgroundColor = trackCol, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 3 }, HeightRequest = 6, Padding = 0, Content = pct > 0 ? barGrid : null });

            if (cl.LastCompletedAtUtc.HasValue)
            {
                var lastMeta = $"Last completed: {cl.LastCompletedAtUtc.Value.ToLocalTime().ToString(s.DateFormat)}";
                if (cl.LastCompletedOdometerKm is > 0)
                    lastMeta += $" · {UnitConverter.FromKm(cl.LastCompletedOdometerKm.Value, s.DistanceUnit):N0} {dLabel}";
                if (cl.CompletedCount > 1)
                    lastMeta += $" ({cl.CompletedCount}×)";
                col.Add(new Label { Text = lastMeta, FontSize = 11, TextColor = mutedCol });
            }

            if (expanded)
            {
                col.Add(new BoxView { HeightRequest = 1, Color = borderCol });
                var itemsStack = new VerticalStackLayout { Spacing = 4 };
                foreach (var it in cl.Items)
                {
                    var row = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 6 };
                    var chk = new CheckBox { IsChecked = it.IsChecked, Color = Color.FromArgb("#0D9488"), VerticalOptions = LayoutOptions.Center };
                    var lbl = new Label
                    {
                        Text = it.Text,
                        FontSize = 13,
                        VerticalOptions = LayoutOptions.Center,
                        TextDecorations = it.IsChecked ? TextDecorations.Strikethrough : TextDecorations.None,
                        TextColor = it.IsChecked ? mutedCol : (isDark ? Color.FromArgb("#F1F5F9") : Color.FromArgb("#0B1324"))
                    };
                    chk.CheckedChanged += async (_, ev) =>
                    {
                        it.IsChecked = ev.Value;
                        if (ev.Value && cl.Items.All(x => x.IsChecked))
                        {
                            cl.LastCompletedAtUtc = DateTime.UtcNow;
                            cl.LastCompletedOdometerKm = _currentOdoKm > 0 ? _currentOdoKm : null;
                            cl.CompletedCount++;
                        }
                        await _state.Database.SaveChecklistAsync(cl);
                        await LoadAsync();
                    };

                    var rowTap = new TapGestureRecognizer();
                    rowTap.Tapped += (_, _) => chk.IsChecked = !chk.IsChecked;
                    lbl.GestureRecognizers.Add(rowTap);

                    var rmBtn = new Button
                    {
                        Text = "×",
                        FontSize = 15,
                        Padding = new Thickness(6, 0),
                        MinimumWidthRequest = 30,
                        MinimumHeightRequest = 30,
                        CornerRadius = 8,
                        BackgroundColor = secBg,
                        BorderColor = secBorder,
                        BorderWidth = 1,
                        TextColor = secFg,
                        VerticalOptions = LayoutOptions.Center
                    };
                    rmBtn.Clicked += async (_, _) =>
                    {
                        cl.Items.Remove(it);
                        await _state.Database.SaveChecklistAsync(cl);
                        await LoadAsync();
                    };

                    row.Add(chk, 0, 0);
                    row.Add(lbl, 1, 0);
                    row.Add(rmBtn, 2, 0);
                    itemsStack.Add(row);
                }
                col.Add(itemsStack);

                var actions = new Grid
                {
                    ColumnDefinitions =
                    [
                        new ColumnDefinition(GridLength.Star),
                        new ColumnDefinition(GridLength.Star),
                        new ColumnDefinition(GridLength.Auto),
                        new ColumnDefinition(GridLength.Auto)
                    ],
                    ColumnSpacing = 6,
                    Margin = new Thickness(0, 4, 0, 0)
                };

                var addBtn = new Button
                {
                    Text = "+ Item",
                    FontSize = 11.5,
                    MinimumHeightRequest = 34,
                    CornerRadius = 10,
                    BackgroundColor = secBg,
                    BorderColor = secBorder,
                    BorderWidth = 1,
                    TextColor = secFg
                };
                addBtn.Clicked += async (_, _) =>
                {
                    var text = await DisplayPromptAsync("Add Checklist Item", $"Add an item to '{cl.Title}':", "Add", "Cancel", maxLength: 80);
                    if (string.IsNullOrWhiteSpace(text)) return;
                    cl.Items.Add(new ChecklistItem { Text = text.Trim() });
                    await _state.Database.SaveChecklistAsync(cl);
                    await LoadAsync();
                };

                var doneBtn = new Button
                {
                    Text = "Complete",
                    FontSize = 11.5,
                    MinimumHeightRequest = 34,
                    CornerRadius = 10,
                    BackgroundColor = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E"),
                    TextColor = isDark ? Color.FromArgb("#041E1D") : Colors.White
                };
                doneBtn.Clicked += async (_, _) =>
                {
                    foreach (var i in cl.Items) i.IsChecked = true;
                    cl.LastCompletedAtUtc = DateTime.UtcNow;
                    cl.LastCompletedOdometerKm = _currentOdoKm > 0 ? _currentOdoKm : null;
                    cl.CompletedCount++;
                    await _state.Database.SaveChecklistAsync(cl);
                    await LoadAsync();
                };

                var resetBtn = new Button
                {
                    Text = "Reset",
                    FontSize = 11.5,
                    Padding = new Thickness(10, 4),
                    MinimumHeightRequest = 34,
                    CornerRadius = 10,
                    BackgroundColor = secBg,
                    BorderColor = secBorder,
                    BorderWidth = 1,
                    TextColor = secFg
                };
                resetBtn.Clicked += async (_, _) =>
                {
                    foreach (var i in cl.Items) i.IsChecked = false;
                    await _state.Database.SaveChecklistAsync(cl);
                    await LoadAsync();
                };

                var delBtn = new Button
                {
                    Text = "Del",
                    FontSize = 11,
                    Padding = new Thickness(9, 4),
                    MinimumHeightRequest = 34,
                    CornerRadius = 10,
                    BackgroundColor = Color.FromArgb("#E11D48"),
                    TextColor = Colors.White
                };
                delBtn.Clicked += async (_, _) =>
                {
                    var ok = await DisplayAlertAsync("Delete Checklist", $"Delete '{cl.Title}'?", "Delete", "Cancel");
                    if (!ok) return;
                    await _state.Database.DeleteChecklistAsync(cl.Id);
                    _expandedIds.Remove(cl.Id);
                    await LoadAsync();
                };

                actions.Add(addBtn, 0, 0);
                actions.Add(doneBtn, 1, 0);
                actions.Add(resetBtn, 2, 0);
                actions.Add(delBtn, 3, 0);
                col.Add(actions);
            }

            card.Content = col;
            ChecklistsStack.Children.Add(card);
        }
    }

    private async void OnNewChecklistClicked(object? sender, EventArgs e)
    {
        if (_vehicle == null) return;
        var title = await DisplayPromptAsync("New Checklist", "Name your checklist (e.g. Track Day, Road Trip):", "Create", "Cancel", maxLength: 50);
        if (string.IsNullOrWhiteSpace(title)) return;
        var cl = new Checklist
        {
            VehicleId = _vehicle.Id,
            Title = title.Trim(),
            Subtitle = "Custom checklist",
            IconGlyph = "✓",
            IsBuiltIn = false,
            Items = [new ChecklistItem { Text = "Add your first item using + Item" }]
        };
        await _state.Database.SaveChecklistAsync(cl);
        _expandedIds.Add(cl.Id);
        await LoadAsync();
    }

    private async void OnRestoreDefaultsClicked(object? sender, EventArgs e)
    {
        if (_vehicle == null) return;
        await _state.Database.RestoreDefaultChecklistsAsync(_vehicle.Id);
        await LoadAsync();
    }
}
