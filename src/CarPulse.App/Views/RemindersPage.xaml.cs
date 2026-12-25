using System.Globalization;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

public partial class RemindersPage : ContentPage
{
    private readonly AppStateService _state;
    private Vehicle? _vehicle;
    private double _currentOdoKm;
    private bool _isSaving;

    public RemindersPage(AppStateService state)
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
        var dLabel = UnitConverter.DistanceLabel(_state.Settings.DistanceUnit);

        IntKmLabel.Text = $"Every ({dLabel})";
        CurrentOdoLabel.Text = $"Current vehicle odometer: {UnitConverter.FromKm(_currentOdoKm, _state.Settings.DistanceUnit):N0} {dLabel}";

        var list = await _state.Database.GetRemindersAsync(_vehicle.Id);
        var evaluated = ReminderEvaluator.EvaluateAll(
            list,
            _currentOdoKm,
            DateTime.UtcNow,
            _state.Settings.DistanceUnit,
            _state.Settings.ReminderDueSoonKm,
            _state.Settings.ReminderDueSoonDays);

        RemindersStack.Children.Clear();
        if (evaluated.Count == 0)
        {
            RemindersStack.Children.Add(new Label
            {
                Text = "No active reminders yet. Add oil changes, tyre rotation, insurance, or PUC above.",
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(12, 24),
                TextColor = Color.FromArgb("#94A3B8")
            });
            return;
        }

        foreach (var item in evaluated)
        {
            var r = item.Reminder;
            var statusColor = item.Status switch
            {
                ReminderStatus.Overdue => Color.FromArgb("#EF4444"),
                ReminderStatus.DueSoon => Color.FromArgb("#F59E0B"),
                _ => Color.FromArgb("#22C55E")
            };

            var card = new Border
            {
                BackgroundColor = Application.Current?.RequestedTheme == AppTheme.Dark ? Color.FromArgb("#131D31") : Colors.White,
                Stroke = statusColor,
                StrokeThickness = 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
                Padding = new Thickness(12)
            };

            var body = new VerticalStackLayout { Spacing = 6 };
            var top = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 8 };
            top.Add(new Label { Text = r.Title, FontFamily = "OpenSansSemibold", FontSize = 15, VerticalOptions = LayoutOptions.Center }, 0, 0);
            top.Add(new Label { Text = item.StatusText, TextColor = statusColor, FontSize = 12, FontFamily = "OpenSansSemibold", VerticalOptions = LayoutOptions.Center }, 1, 0);
            body.Add(top);

            var targetParts = new List<string>();
            if (r.NextDueOdometerKm.HasValue)
                targetParts.Add($"At {UnitConverter.FromKm(r.NextDueOdometerKm.Value, _state.Settings.DistanceUnit):N0} {dLabel}");
            if (r.NextDueDateUtc.HasValue)
                targetParts.Add($"By {r.NextDueDateUtc.Value.ToLocalTime():dd MMM yyyy}");
            body.Add(new Label { Text = string.Join(" · ", targetParts), FontSize = 12, TextColor = Color.FromArgb("#94A3B8") });

            var actions = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 8 };
            var doneBtn = new Button { Text = "Mark Done", FontSize = 12, MinimumHeightRequest = 36, Padding = new Thickness(12, 4) };
            doneBtn.Clicked += async (_, _) => await OnMarkDoneAsync(r);
            var delBtn = new Button { Text = "Delete", FontSize = 12, MinimumHeightRequest = 36, Padding = new Thickness(12, 4), BackgroundColor = Color.FromArgb("#DC2626"), TextColor = Colors.White };
            delBtn.Clicked += async (_, _) =>
            {
                var ok = await DisplayAlertAsync("Delete Reminder", $"Delete '{r.Title}'?", "Delete", "Cancel");
                if (!ok) return;
                await _state.Database.DeleteReminderAsync(r.Id);
                _state.NotifyDataChanged();
                await LoadAsync();
            };
            actions.Add(doneBtn, 0, 0);
            actions.Add(delBtn, 1, 0);
            body.Add(actions);

            card.Content = body;
            RemindersStack.Children.Add(card);
        }
    }

    private async Task OnMarkDoneAsync(Reminder r)
    {
        ReminderEvaluator.MarkCompleted(r, _currentOdoKm, DateTime.UtcNow);
        await _state.Database.SaveReminderAsync(r);
        _state.NotifyDataChanged();

        var logNow = await DisplayAlertAsync("Reminder Completed", r.IsRecurring ? "Next interval scheduled! Log this service/part record now?" : "Reminder cleared! Log this service/part record now?", "Log Record", "Done");
        if (logNow)
        {
            await Shell.Current.GoToAsync($"{nameof(ExpenseEditorPage)}?title={Uri.EscapeDataString(r.Title)}&categoryId={Uri.EscapeDataString(r.CategoryId)}");
        }
        else
        {
            await LoadAsync();
        }
    }

    private async void OnAddTemplatesClicked(object? sender, EventArgs e)
    {
        if (_vehicle == null) return;
        var existing = await _state.Database.GetRemindersAsync(_vehicle.Id);
        var existingTitles = existing.Select(x => x.Title.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var choice = await DisplayActionSheetAsync(
            "Add Starter Schedule",
            "Cancel",
            null,
            ["Add All Missing (11 items)", .. ServiceTemplates.Defaults.Select(t => $"{t.Title} ({t.FormatSummary(_state.Settings.DistanceUnit)})")]);

        if (string.IsNullOrWhiteSpace(choice) || choice == "Cancel") return;

        int added = 0;
        if (choice.StartsWith("Add All Missing", StringComparison.Ordinal))
        {
            foreach (var t in ServiceTemplates.Defaults)
            {
                if (existingTitles.Contains(t.Title)) continue;
                await _state.Database.SaveReminderAsync(new Reminder
                {
                    VehicleId = _vehicle.Id,
                    CategoryId = t.CategoryId,
                    Title = t.Title,
                    IntervalKm = t.IntervalKm,
                    IntervalMonths = t.IntervalMonths,
                    NextDueOdometerKm = t.IntervalKm.HasValue ? _currentOdoKm + t.IntervalKm.Value : null,
                    NextDueDateUtc = t.IntervalMonths.HasValue ? DateTime.UtcNow.AddMonths(t.IntervalMonths.Value) : null,
                    IsRecurring = true,
                    IsEnabled = true
                });
                added++;
            }
        }
        else
        {
            var picked = ServiceTemplates.Defaults.FirstOrDefault(t => choice.StartsWith(t.Title, StringComparison.Ordinal));
            if (picked != null)
            {
                await _state.Database.SaveReminderAsync(new Reminder
                {
                    VehicleId = _vehicle.Id,
                    CategoryId = picked.CategoryId,
                    Title = picked.Title,
                    IntervalKm = picked.IntervalKm,
                    IntervalMonths = picked.IntervalMonths,
                    NextDueOdometerKm = picked.IntervalKm.HasValue ? _currentOdoKm + picked.IntervalKm.Value : null,
                    NextDueDateUtc = picked.IntervalMonths.HasValue ? DateTime.UtcNow.AddMonths(picked.IntervalMonths.Value) : null,
                    IsRecurring = true,
                    IsEnabled = true
                });
                added = 1;
            }
        }

        _state.NotifyDataChanged();
        await LoadAsync();
        await DisplayAlertAsync("Schedule Updated", added > 0 ? $"Added {added} reminder(s)." : "All starter reminders are already added.", "OK");
    }

    private async void OnAddClicked(object? sender, EventArgs e)
    {
        if (_vehicle == null || _isSaving) return;
        _isSaving = true;
        try
        {
            var title = TitleEntry.Text?.Trim();
            if (string.IsNullOrWhiteSpace(title))
            {
                await DisplayAlertAsync("Missing Title", "Enter a title such as 'Engine Oil Change' or 'Insurance'.", "OK");
                return;
            }

            var kmRaw = NumberParser.ParseFlexibleDouble(IntKmEntry.Text);
            if (kmRaw is <= 0) kmRaw = null;
            var months = int.TryParse(IntMonthsEntry.Text?.Trim(), out var mv) && mv > 0 ? mv : (int?)null;

            if (!kmRaw.HasValue && !months.HasValue)
            {
                await DisplayAlertAsync("Missing Interval", "Enter a distance interval, a month interval, or both.", "OK");
                return;
            }

            var intervalKm = kmRaw.HasValue ? UnitConverter.ToKm(kmRaw.Value, _state.Settings.DistanceUnit) : (double?)null;
            var rem = new Reminder
            {
                VehicleId = _vehicle.Id,
                Title = title,
                IntervalKm = intervalKm,
                IntervalMonths = months,
                NextDueOdometerKm = intervalKm.HasValue ? _currentOdoKm + intervalKm.Value : null,
                NextDueDateUtc = months.HasValue ? DateTime.UtcNow.AddMonths(months.Value) : null,
                IsRecurring = RecurringSwitch.IsToggled,
                IsEnabled = true
            };

            await _state.Database.SaveReminderAsync(rem);
            TitleEntry.Text = string.Empty;
            IntKmEntry.Text = string.Empty;
            IntMonthsEntry.Text = string.Empty;
            _state.NotifyDataChanged();
            await LoadAsync();
        }
        finally
        {
            _isSaving = false;
        }
    }
}
