using System.Globalization;
using CarPulse.App.Controls;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;
using Microsoft.Maui.Controls.Shapes;

namespace CarPulse.App.Views;

public partial class RemindersPage : ContentPage
{
    private readonly AppStateService _state;
    private Vehicle? _vehicle;
    private double _currentOdoKm;
    private double? _avgDailyKm;
    private List<ExpenseCategory> _categories = [];
    private List<ExpenseEntry> _expenses = [];
    private Reminder? _editing;
    private string _filter = "All";
    private bool _isSaving;
    private bool _updatingPreview;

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
        var s = _state.Settings;
        var cur = s.CurrencySymbol;
        var dLabel = UnitConverter.DistanceLabel(s.DistanceUnit);

        var fuel = await _state.Database.GetFuelEntriesAsync(_vehicle.Id);
        _expenses = await _state.Database.GetExpensesAsync(_vehicle.Id);
        var trips = await _state.Database.GetTripsAsync(_vehicle.Id);
        _currentOdoKm = await _state.Database.GetLatestOdometerKmAsync(_vehicle);
        _avgDailyKm = ReminderEvaluator.ComputeAverageDailyKm(fuel, _expenses, trips, DateTime.UtcNow);

        _categories = await _state.Database.GetCategoriesAsync();
        if (CategoryPicker.ItemsSource == null)
        {
            var items = new List<string> { "None (general reminder)" };
            items.AddRange(_categories.Select(c => $"{c.IconGlyph} {c.Name}"));
            CategoryPicker.ItemsSource = items;
            CategoryPicker.SelectedIndex = 0;
        }

        IntKmLabel.Text = $"Every ({dLabel})";
        LastOdoLabel.Text = $"Last odo ({dLabel})";
        EstCostInputLabel.Text = $"Est. cost ({cur}, opt.)";
        CurrentOdoLabel.Text = $"Odo {UnitConverter.FromKm(_currentOdoKm, s.DistanceUnit):N0} {dLabel}";

        if (_avgDailyKm.HasValue)
        {
            var dailyDisp = UnitConverter.FromKm(_avgDailyKm.Value, s.DistanceUnit);
            var monthlyDisp = dailyDisp * 30.4;
            PaceLabel.Text = $"Pace: ~{dailyDisp:0.#} {dLabel}/day (~{monthlyDisp:N0}/mo)";
        }
        else
        {
            PaceLabel.Text = "Pace: log fills over 7+ days for smart due dates";
        }

        var list = await _state.Database.GetRemindersAsync(_vehicle.Id);
        var allEval = ReminderEvaluator.EvaluateAllIncludingInactive(
            list,
            _currentOdoKm,
            DateTime.UtcNow,
            s.DistanceUnit,
            s.ReminderDueSoonKm,
            s.ReminderDueSoonDays,
            _avgDailyKm);

        var active = allEval.Where(x => !x.IsPaused && !x.IsCompleted).ToList();
        var overdueCount = active.Count(x => x.Status == ReminderStatus.Overdue);
        var dueSoonCount = active.Count(x => x.Status == ReminderStatus.DueSoon);
        var okCount = active.Count(x => x.Status == ReminderStatus.Ok);

        OverdueCountLabel.Text = overdueCount.ToString();
        DueSoonCountLabel.Text = dueSoonCount.ToString();
        OkCountLabel.Text = okCount.ToString();

        var urgentCost = active
            .Where(x => x.Status is ReminderStatus.Overdue or ReminderStatus.DueSoon)
            .Sum(x => x.Reminder.EstimatedCost ?? 0);
        if (urgentCost > 0)
        {
            EstCostLabel.Text = $"{cur}{urgentCost:N0}";
            EstCostCaption.Text = "Urgent est.";
        }
        else
        {
            var totalPlanned = active.Sum(x => x.Reminder.EstimatedCost ?? 0);
            EstCostLabel.Text = totalPlanned > 0 ? $"{cur}{totalPlanned:N0}" : "—";
            EstCostCaption.Text = totalPlanned > 0 ? "All est." : "Est. cost";
        }

        UpdateFilterButtons();

        IEnumerable<EvaluatedReminder> shown = _filter switch
        {
            "Urgent" => active.Where(x => x.Status is ReminderStatus.Overdue or ReminderStatus.DueSoon),
            "Healthy" => active.Where(x => x.Status == ReminderStatus.Ok),
            "Inactive" => allEval.Where(x => x.IsPaused || x.IsCompleted),
            _ => allEval
        };

        var itemsToRender = shown.ToList();
        RemindersStack.Children.Clear();
        if (itemsToRender.Count == 0)
        {
            var msg = _filter == "All"
                ? "No maintenance reminders yet. Tap \"Starter Schedule\" for a 1-tap plan anchored to your service logs, or \"+ New Reminder\"."
                : "No reminders match this filter.";
            RemindersStack.Children.Add(new Label
            {
                Text = msg,
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(16, 28),
                TextColor = Color.FromArgb("#94A3B8")
            });
            return;
        }

        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var cardBg = isDark ? Color.FromArgb("#101829") : Colors.White;
        var mutedCol = isDark ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569");
        var trackCol = isDark ? Color.FromArgb("#1E2C44") : Color.FromArgb("#DDE6F4");
        var secBg = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4");
        var secBorder = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE");
        var secFg = isDark ? Colors.White : Color.FromArgb("#0B1324");

        foreach (var item in itemsToRender)
        {
            var r = item.Reminder;
            var (accent, badgeText) = item.IsCompleted
                ? (Color.FromArgb("#64748B"), "DONE")
                : item.IsPaused
                    ? (Color.FromArgb("#64748B"), "PAUSED")
                    : item.Status switch
                    {
                        ReminderStatus.Overdue => (isDark ? Color.FromArgb("#FB7185") : Color.FromArgb("#E11D48"), "OVERDUE"),
                        ReminderStatus.DueSoon => (isDark ? Color.FromArgb("#FBBF24") : Color.FromArgb("#D97706"), "DUE SOON"),
                        _ => (isDark ? Color.FromArgb("#34D399") : Color.FromArgb("#059669"), "HEALTHY")
                    };

            var card = new Border
            {
                BackgroundColor = cardBg,
                Stroke = item.IsPaused || item.IsCompleted
                    ? (isDark ? Color.FromArgb("#22324C") : Color.FromArgb("#CBD5E1"))
                    : accent.WithAlpha(0.75f),
                StrokeThickness = item.Status == ReminderStatus.Overdue && !item.IsPaused && !item.IsCompleted ? 1.6 : 1,
                StrokeShape = new RoundRectangle { CornerRadius = 16 },
                Padding = new Thickness(0)
            };

            var shell = new Grid { ColumnDefinitions = [new ColumnDefinition(5), new ColumnDefinition(GridLength.Star)] };
            shell.Add(new BoxView { Color = accent, VerticalOptions = LayoutOptions.Fill }, 0, 0);

            var body = new VerticalStackLayout { Padding = new Thickness(12, 11), Spacing = 7 };

            // Header row: Title + Status pill
            var top = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 8 };
            var titleStack = new VerticalStackLayout { Spacing = 1 };
            titleStack.Add(new Label { Text = r.Title, FontFamily = "OpenSansSemibold", FontSize = 15 });
            titleStack.Add(new Label { Text = item.StatusText, TextColor = accent, FontSize = 12, FontFamily = "OpenSansSemibold" });
            top.Add(titleStack, 0, 0);

            var lum = 0.299 * accent.Red + 0.587 * accent.Green + 0.114 * accent.Blue;
            top.Add(new Border
            {
                BackgroundColor = accent,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 8 },
                Padding = new Thickness(8, 3),
                VerticalOptions = LayoutOptions.Start,
                Content = new Label { Text = badgeText, TextColor = lum > 0.55 ? Color.FromArgb("#04121E") : Colors.White, FontSize = 10, FontFamily = "OpenSansSemibold" }
            }, 1, 0);
            body.Add(top);

            // Smart prediction ("whichever comes first")
            if (!string.IsNullOrWhiteSpace(item.PredictionText))
            {
                body.Add(new Label { Text = item.PredictionText, FontSize = 11.5, TextColor = isDark ? Color.FromArgb("#CBD5E1") : Color.FromArgb("#334155") });
            }

            // Dual visual progress bars
            if (!item.IsCompleted && !item.IsPaused)
            {
                if (item.DistanceProgress.HasValue && r.NextDueOdometerKm.HasValue)
                {
                    var pct = Math.Clamp(item.DistanceProgress.Value, 0, 1);
                    var targetDisp = UnitConverter.FromKm(r.NextDueOdometerKm.Value, s.DistanceUnit);
                    var curDisp = UnitConverter.FromKm(_currentOdoKm, s.DistanceUnit);
                    var barCol = item.DistanceProgress.Value >= 1 ? (isDark ? Color.FromArgb("#FB7185") : Color.FromArgb("#E11D48"))
                        : item.DistanceProgress.Value >= 0.8 ? Color.FromArgb("#F59E0B")
                        : Color.FromArgb("#0D9488");
                    body.Add(BuildProgressRow($"Distance · {curDisp:N0} / {targetDisp:N0} {dLabel}", $"{item.DistanceProgress.Value * 100:0}%", pct, barCol, trackCol, mutedCol));
                }

                if (item.TimeProgress.HasValue && r.NextDueDateUtc.HasValue)
                {
                    var pct = Math.Clamp(item.TimeProgress.Value, 0, 1);
                    var dueLocal = r.NextDueDateUtc.Value.ToLocalTime();
                    var barCol = item.TimeProgress.Value >= 1 ? (isDark ? Color.FromArgb("#FB7185") : Color.FromArgb("#E11D48"))
                        : item.TimeProgress.Value >= 0.8 ? Color.FromArgb("#F59E0B")
                        : Color.FromArgb("#38BDF8");
                    body.Add(BuildProgressRow($"Time · Due {dueLocal:dd MMM yyyy}", $"{item.TimeProgress.Value * 100:0}%", pct, barCol, trackCol, mutedCol));
                }
            }

            // Secondary meta line (interval, last done, cost, snooze, notes)
            var metaParts = new List<string>();
            if (r.IntervalKm.HasValue && r.IntervalMonths.HasValue)
                metaParts.Add($"Every {UnitConverter.FromKm(r.IntervalKm.Value, s.DistanceUnit):N0} {dLabel} or {r.IntervalMonths} mo");
            else if (r.IntervalKm.HasValue)
                metaParts.Add($"Every {UnitConverter.FromKm(r.IntervalKm.Value, s.DistanceUnit):N0} {dLabel}");
            else if (r.IntervalMonths.HasValue)
                metaParts.Add($"Every {r.IntervalMonths} mo");
            else
                metaParts.Add("One-time");

            if (r.LastCompletedOdometerKm.HasValue || r.LastCompletedDateUtc.HasValue)
            {
                var lp = new List<string>();
                if (r.LastCompletedOdometerKm.HasValue) lp.Add($"{UnitConverter.FromKm(r.LastCompletedOdometerKm.Value, s.DistanceUnit):N0} {dLabel}");
                if (r.LastCompletedDateUtc.HasValue) lp.Add(r.LastCompletedDateUtc.Value.ToLocalTime().ToString("MMM yyyy"));
                metaParts.Add($"Last: {string.Join(", ", lp)}");
            }
            if (r.EstimatedCost is > 0) metaParts.Add($"Est. {cur}{r.EstimatedCost.Value:N0}");
            if (r.SnoozeCount > 0) metaParts.Add($"Snoozed {r.SnoozeCount}×");
            if (!string.IsNullOrWhiteSpace(r.Notes)) metaParts.Add(r.Notes);
            body.Add(new Label { Text = string.Join(" · ", metaParts), FontSize = 11, TextColor = mutedCol });

            // Action row
            if (!item.IsCompleted && !item.IsPaused)
            {
                var actions = new Grid
                {
                    ColumnDefinitions =
                    [
                        new ColumnDefinition(GridLength.Star),
                        new ColumnDefinition(GridLength.Star),
                        new ColumnDefinition(GridLength.Auto)
                    ],
                    ColumnSpacing = 6,
                    Margin = new Thickness(0, 2, 0, 0)
                };

                var doneBtn = new Button
                {
                    Text = "Mark Done",
                    FontSize = 11.5,
                    MinimumHeightRequest = 36,
                    Padding = new Thickness(8, 4),
                    CornerRadius = 10,
                    BackgroundColor = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E"),
                    TextColor = isDark ? Color.FromArgb("#041E1D") : Colors.White
                };
                doneBtn.Clicked += async (_, _) => await OnMarkDoneAsync(r);

                var snoozeBtn = new Button
                {
                    Text = "Snooze",
                    FontSize = 11.5,
                    MinimumHeightRequest = 36,
                    Padding = new Thickness(8, 4),
                    CornerRadius = 10,
                    BackgroundColor = secBg,
                    BorderColor = secBorder,
                    BorderWidth = 1,
                    TextColor = secFg
                };
                snoozeBtn.Clicked += async (_, _) => await OnSnoozeAsync(r);

                var editBtn = new Button
                {
                    Text = "Edit",
                    FontSize = 11.5,
                    MinimumHeightRequest = 36,
                    Padding = new Thickness(12, 4),
                    CornerRadius = 10,
                    BackgroundColor = secBg,
                    BorderColor = secBorder,
                    BorderWidth = 1,
                    TextColor = secFg
                };
                editBtn.Clicked += (_, _) => OpenEditor(r);

                actions.Add(doneBtn, 0, 0);
                actions.Add(snoozeBtn, 1, 0);
                actions.Add(editBtn, 2, 0);
                body.Add(actions);
            }
            else
            {
                var actions = new Grid
                {
                    ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
                    ColumnSpacing = 8,
                    Margin = new Thickness(0, 2, 0, 0)
                };

                var resumeBtn = new Button
                {
                    Text = item.IsCompleted ? "Restart" : "Resume",
                    FontSize = 11.5,
                    MinimumHeightRequest = 36,
                    CornerRadius = 10,
                    BackgroundColor = secBg,
                    BorderColor = secBorder,
                    BorderWidth = 1,
                    TextColor = secFg
                };
                resumeBtn.Clicked += async (_, _) =>
                {
                    r.IsCompleted = false;
                    r.IsEnabled = true;
                    if (item.IsCompleted)
                        ReminderEvaluator.MarkCompleted(r, _currentOdoKm, DateTime.UtcNow);
                    await _state.Database.SaveReminderAsync(r);
                    _state.NotifyDataChanged();
                    await LoadAsync();
                };

                var delBtn = new Button
                {
                    Text = "Delete",
                    FontSize = 11.5,
                    MinimumHeightRequest = 36,
                    Padding = new Thickness(12, 4),
                    CornerRadius = 10,
                    BackgroundColor = Color.FromArgb("#E11D48"),
                    TextColor = Colors.White
                };
                delBtn.Clicked += async (_, _) => await ConfirmDeleteAsync(r);

                actions.Add(resumeBtn, 0, 0);
                actions.Add(delBtn, 1, 0);
                body.Add(actions);
            }

            shell.Add(body, 1, 0);
            card.Content = shell;
            RemindersStack.Children.Add(card);
        }
    }

    private static View BuildProgressRow(string label, string pctText, double fraction, Color fillColor, Color trackColor, Color mutedColor)
    {
        var wrap = new VerticalStackLayout { Spacing = 2 };
        var caption = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)] };
        caption.Add(new Label { Text = label, FontSize = 10.5, TextColor = mutedColor }, 0, 0);
        caption.Add(new Label { Text = pctText, FontSize = 10.5, FontFamily = "OpenSansSemibold", TextColor = fillColor }, 1, 0);
        wrap.Add(caption);

        var clamped = Math.Clamp(fraction, 0, 1);
        var bar = new Grid
        {
            HeightRequest = 7,
            ColumnDefinitions =
            [
                new ColumnDefinition(new GridLength(Math.Max(0.01, clamped), GridUnitType.Star)),
                new ColumnDefinition(new GridLength(Math.Max(0.001, 1.0 - clamped), GridUnitType.Star))
            ]
        };
        bar.Add(new Border
        {
            BackgroundColor = fillColor,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 3.5 }
        }, 0, 0);

        wrap.Add(new Border
        {
            BackgroundColor = trackColor,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 3.5 },
            HeightRequest = 7,
            Padding = 0,
            Content = clamped <= 0 ? null : bar
        });
        return wrap;
    }

    private void UpdateFilterButtons()
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var activeBg = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E");
        var activeFg = isDark ? Color.FromArgb("#041E1D") : Colors.White;
        var idleBg = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4");
        var idleBorder = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE");
        var idleFg = isDark ? Color.FromArgb("#F1F5F9") : Color.FromArgb("#0B1324");

        foreach (var (btn, key) in new[]
        {
            (FilterAllBtn, "All"),
            (FilterUrgentBtn, "Urgent"),
            (FilterUpcomingBtn, "Healthy"),
            (FilterInactiveBtn, "Inactive")
        })
        {
            var sel = _filter == key;
            btn.BackgroundColor = sel ? activeBg : idleBg;
            btn.TextColor = sel ? activeFg : idleFg;
            btn.BorderColor = sel ? activeBg : idleBorder;
            btn.BorderWidth = 1;
        }
    }

    private async void OnFilterClicked(object? sender, EventArgs e)
    {
        if (sender is Button btn && btn.CommandParameter is string key)
        {
            _filter = key;
            await LoadAsync();
        }
    }

    private void OnOpenNewClicked(object? sender, EventArgs e) => OpenEditor(null);

    private void OpenEditor(Reminder? rem)
    {
        _editing = rem;
        var s = _state.Settings;
        _updatingPreview = true;

        if (rem == null)
        {
            EditorTitleLabel.Text = "New Maintenance Reminder";
            SaveBtn.Text = "Save Reminder";
            DeleteEditBtn.IsVisible = false;
            PausedRow.IsVisible = false;
            TitleEntry.Text = string.Empty;
            CategoryPicker.SelectedIndex = 0;
            IntKmEntry.Text = string.Empty;
            IntMonthsEntry.Text = string.Empty;
            LastOdoEntry.Text = _currentOdoKm > 0
                ? UnitConverter.FromKm(_currentOdoKm, s.DistanceUnit).ToString("0", CultureInfo.InvariantCulture)
                : string.Empty;
            LastDatePicker.Date = DateTime.Today;
            EstCostEntry.Text = string.Empty;
            LeadDaysEntry.Text = string.Empty;
            NotesEntry.Text = string.Empty;
            RecurringSwitch.IsToggled = true;
            PausedSwitch.IsToggled = false;
        }
        else
        {
            EditorTitleLabel.Text = "Edit Reminder";
            SaveBtn.Text = "Update Reminder";
            DeleteEditBtn.IsVisible = true;
            PausedRow.IsVisible = true;
            TitleEntry.Text = rem.Title;
            var catIdx = !string.IsNullOrWhiteSpace(rem.CategoryId)
                ? _categories.FindIndex(c => c.Id == rem.CategoryId) + 1
                : 0;
            CategoryPicker.SelectedIndex = catIdx >= 0 ? catIdx : 0;
            IntKmEntry.Text = rem.IntervalKm.HasValue
                ? UnitConverter.FromKm(rem.IntervalKm.Value, s.DistanceUnit).ToString("0", CultureInfo.InvariantCulture)
                : string.Empty;
            IntMonthsEntry.Text = rem.IntervalMonths?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

            var anchorOdo = rem.LastCompletedOdometerKm
                            ?? (rem.NextDueOdometerKm.HasValue && rem.IntervalKm.HasValue ? rem.NextDueOdometerKm.Value - rem.IntervalKm.Value : (double?)null);
            LastOdoEntry.Text = anchorOdo.HasValue
                ? UnitConverter.FromKm(anchorOdo.Value, s.DistanceUnit).ToString("0", CultureInfo.InvariantCulture)
                : string.Empty;

            var anchorDate = rem.LastCompletedDateUtc
                             ?? (rem.NextDueDateUtc.HasValue && rem.IntervalMonths.HasValue ? rem.NextDueDateUtc.Value.AddMonths(-rem.IntervalMonths.Value) : (DateTime?)null);
            LastDatePicker.Date = anchorDate?.ToLocalTime().Date ?? DateTime.Today;
            EstCostEntry.Text = rem.EstimatedCost is > 0 ? rem.EstimatedCost.Value.ToString("0", CultureInfo.InvariantCulture) : string.Empty;
            LeadDaysEntry.Text = rem.AlertLeadDays is > 0 ? rem.AlertLeadDays.Value.ToString(CultureInfo.InvariantCulture) : string.Empty;
            NotesEntry.Text = rem.Notes;
            RecurringSwitch.IsToggled = rem.IsRecurring;
            PausedSwitch.IsToggled = !rem.IsEnabled && !rem.IsCompleted;
        }

        _updatingPreview = false;
        UpdateNextDuePreview();
        EditorCard.IsVisible = true;
    }

    private void OnCancelEditClicked(object? sender, EventArgs e)
    {
        EditorCard.IsVisible = false;
        _editing = null;
    }

    private void OnEditorChanged(object? sender, TextChangedEventArgs e) => UpdateNextDuePreview();
    private void OnEditorDateChanged(object? sender, DateChangedEventArgs e) => UpdateNextDuePreview();

    private void UpdateNextDuePreview()
    {
        if (_updatingPreview) return;
        var s = _state.Settings;
        var dLabel = UnitConverter.DistanceLabel(s.DistanceUnit);
        var kmInt = NumberParser.ParseFlexibleDouble(IntKmEntry.Text);
        var moInt = int.TryParse(IntMonthsEntry.Text?.Trim(), out var mv) && mv > 0 ? mv : (int?)null;
        var baseOdoDisp = NumberParser.ParseFlexibleDouble(LastOdoEntry.Text) ?? UnitConverter.FromKm(_currentOdoKm, s.DistanceUnit);
        var baseDate = LastDatePicker.Date ?? DateTime.Today;

        var parts = new List<string>();
        if (kmInt is > 0) parts.Add($"{baseOdoDisp + kmInt.Value:N0} {dLabel}");
        if (moInt.HasValue) parts.Add($"{baseDate.AddMonths(moInt.Value):dd MMM yyyy}");

        NextDuePreviewLabel.Text = parts.Count > 0
            ? $"Next due: {string.Join(" or ", parts)} (whichever comes first)"
            : "Enter a distance interval, month interval, or both.";
    }

    private async void OnSaveClicked(object? sender, EventArgs e)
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

            var s = _state.Settings;
            var kmRaw = NumberParser.ParseFlexibleDouble(IntKmEntry.Text);
            if (kmRaw is <= 0) kmRaw = null;
            var months = int.TryParse(IntMonthsEntry.Text?.Trim(), out var mv) && mv > 0 ? mv : (int?)null;

            if (!kmRaw.HasValue && !months.HasValue)
            {
                await DisplayAlertAsync("Missing Interval", "Enter a distance interval, a month interval, or both.", "OK");
                return;
            }

            var intervalKm = kmRaw.HasValue ? UnitConverter.ToKm(kmRaw.Value, s.DistanceUnit) : (double?)null;
            var baseOdoRaw = NumberParser.ParseFlexibleDouble(LastOdoEntry.Text);
            var baseOdoKm = baseOdoRaw.HasValue ? UnitConverter.ToKm(baseOdoRaw.Value, s.DistanceUnit) : _currentOdoKm;
            var baseDateUtc = DateTime.SpecifyKind((LastDatePicker.Date ?? DateTime.Today).Date.AddHours(12), DateTimeKind.Local).ToUniversalTime();
            var estCost = NumberParser.ParseFlexibleDouble(EstCostEntry.Text);
            var leadDays = int.TryParse(LeadDaysEntry.Text?.Trim(), out var ld) && ld > 0 ? ld : (int?)null;

            var catId = CategoryPicker.SelectedIndex > 0 && CategoryPicker.SelectedIndex - 1 < _categories.Count
                ? _categories[CategoryPicker.SelectedIndex - 1].Id
                : string.Empty;

            var rem = _editing ?? new Reminder { VehicleId = _vehicle.Id };
            rem.VehicleId = _vehicle.Id;
            rem.Title = title;
            rem.CategoryId = catId;
            rem.IntervalKm = intervalKm;
            rem.IntervalMonths = months;
            rem.LastCompletedOdometerKm = baseOdoKm > 0 ? baseOdoKm : null;
            rem.LastCompletedDateUtc = baseDateUtc;
            rem.NextDueOdometerKm = intervalKm.HasValue ? baseOdoKm + intervalKm.Value : null;
            rem.NextDueDateUtc = months.HasValue ? baseDateUtc.AddMonths(months.Value) : null;
            rem.EstimatedCost = estCost is > 0 ? Math.Round(estCost.Value, 2) : null;
            rem.AlertLeadDays = leadDays;
            rem.Notes = NotesEntry.Text?.Trim() ?? string.Empty;
            rem.IsRecurring = RecurringSwitch.IsToggled;
            if (_editing != null)
            {
                rem.IsEnabled = !PausedSwitch.IsToggled;
                if (rem.IsEnabled) rem.IsCompleted = false;
            }
            else
            {
                rem.IsEnabled = true;
                rem.IsCompleted = false;
            }

            await _state.Database.SaveReminderAsync(rem);
            EditorCard.IsVisible = false;
            _editing = null;
            _state.NotifyDataChanged();
            await LoadAsync();
        }
        finally
        {
            _isSaving = false;
        }
    }

    private async Task OnMarkDoneAsync(Reminder r)
    {
        var s = _state.Settings;
        var dLabel = UnitConverter.DistanceLabel(s.DistanceUnit);
        var defaultOdo = UnitConverter.FromKm(_currentOdoKm, s.DistanceUnit).ToString("0", CultureInfo.InvariantCulture);

        var odoInput = await DisplayPromptAsync(
            $"Complete: {r.Title}",
            $"Confirm odometer ({dLabel}) when done:",
            "Complete",
            "Cancel",
            initialValue: defaultOdo,
            keyboard: Keyboard.Numeric);
        if (odoInput == null) return;

        var enteredDisp = NumberParser.ParseFlexibleDouble(odoInput);
        var doneOdoKm = enteredDisp is >= 0
            ? UnitConverter.ToKm(enteredDisp.Value, s.DistanceUnit)
            : _currentOdoKm;

        ReminderEvaluator.MarkCompleted(r, doneOdoKm, DateTime.UtcNow);
        await _state.Database.SaveReminderAsync(r);
        _state.NotifyDataChanged();

        var logNow = await DisplayAlertAsync(
            "Reminder Completed",
            r.IsRecurring ? "Next interval scheduled automatically! Log this service/part record now?" : "One-time reminder completed! Log this service/part record now?",
            "Log Record",
            "Done");
        if (logNow)
        {
            await Shell.Current.GoToAsync($"{nameof(ExpenseEditorPage)}?title={Uri.EscapeDataString(r.Title)}&categoryId={Uri.EscapeDataString(r.CategoryId)}");
        }
        else
        {
            await LoadAsync();
        }
    }

    private async Task OnSnoozeAsync(Reminder r)
    {
        var dLabel = UnitConverter.DistanceLabel(_state.Settings.DistanceUnit);
        var choice = await DisplayActionSheetAsync(
            $"Snooze {r.Title}",
            "Cancel",
            null,
            $"+500 {dLabel}",
            $"+1,000 {dLabel}",
            "+7 days",
            "+30 days");
        if (string.IsNullOrWhiteSpace(choice) || choice == "Cancel") return;

        if (choice.StartsWith("+500", StringComparison.Ordinal))
            ReminderEvaluator.Snooze(r, UnitConverter.ToKm(500, _state.Settings.DistanceUnit), 0, _currentOdoKm, DateTime.UtcNow);
        else if (choice.StartsWith("+1,000", StringComparison.Ordinal))
            ReminderEvaluator.Snooze(r, UnitConverter.ToKm(1000, _state.Settings.DistanceUnit), 0, _currentOdoKm, DateTime.UtcNow);
        else if (choice == "+7 days")
            ReminderEvaluator.Snooze(r, 0, 7, _currentOdoKm, DateTime.UtcNow);
        else if (choice == "+30 days")
            ReminderEvaluator.Snooze(r, 0, 30, _currentOdoKm, DateTime.UtcNow);

        await _state.Database.SaveReminderAsync(r);
        _state.NotifyDataChanged();
        await LoadAsync();
    }

    private async void OnDeleteEditingClicked(object? sender, EventArgs e)
    {
        if (_editing == null) return;
        await ConfirmDeleteAsync(_editing);
    }

    private async Task ConfirmDeleteAsync(Reminder r)
    {
        var ok = await DisplayAlertAsync("Delete Reminder", $"Delete '{r.Title}'?", "Delete", "Cancel");
        if (!ok) return;
        await _state.Database.DeleteReminderAsync(r.Id);
        if (_editing?.Id == r.Id)
        {
            EditorCard.IsVisible = false;
            _editing = null;
        }
        _state.NotifyDataChanged();
        await LoadAsync();
    }

    private async void OnAddTemplatesClicked(object? sender, EventArgs e)
    {
        if (_vehicle == null) return;
        var existing = await _state.Database.GetRemindersAsync(_vehicle.Id);
        var existingTitles = existing.Select(x => x.Title.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var choice = await DisplayActionSheetAsync(
            "Starter Maintenance Schedule",
            "Cancel",
            null,
            ["Add All Missing (11 items)", .. ServiceTemplates.Defaults.Select(t => $"{t.Title} ({t.FormatSummary(_state.Settings.DistanceUnit)})")]);

        if (string.IsNullOrWhiteSpace(choice) || choice == "Cancel") return;

        int added = 0;
        int anchoredFromLogs = 0;

        async Task AddTemplateAsync(ServiceScheduleTemplate t)
        {
            // Auto-anchor baseline to the latest matching Service & Parts log if one exists
            var lastLog = _expenses
                .Where(e => (!string.IsNullOrWhiteSpace(t.CategoryId) && e.CategoryId == t.CategoryId) ||
                            string.Equals(e.Title?.Trim(), t.Title, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(e => e.OccurredAtUtc)
                .FirstOrDefault();

            var anchorOdo = lastLog?.OdometerKm ?? _currentOdoKm;
            var anchorDate = lastLog?.OccurredAtUtc ?? DateTime.UtcNow;
            if (lastLog != null) anchoredFromLogs++;

            var rem = new Reminder
            {
                VehicleId = _vehicle.Id,
                CategoryId = t.CategoryId,
                Title = t.Title,
                IntervalKm = t.IntervalKm,
                IntervalMonths = t.IntervalMonths,
                EstimatedCost = t.EstimatedCost is > 0 ? t.EstimatedCost : null,
                IsRecurring = true,
                IsEnabled = true
            };
            ReminderEvaluator.ApplyLastServiceAnchor(rem, anchorOdo, anchorDate);
            await _state.Database.SaveReminderAsync(rem);
            added++;
        }

        if (choice.StartsWith("Add All Missing", StringComparison.Ordinal))
        {
            foreach (var t in ServiceTemplates.Defaults)
            {
                if (existingTitles.Contains(t.Title)) continue;
                await AddTemplateAsync(t);
            }
        }
        else
        {
            var picked = ServiceTemplates.Defaults.FirstOrDefault(t => choice.StartsWith(t.Title, StringComparison.Ordinal));
            if (picked != null)
                await AddTemplateAsync(picked);
        }

        _state.NotifyDataChanged();
        await LoadAsync();
        var note = anchoredFromLogs > 0
            ? $"Added {added} reminder(s). {anchoredFromLogs} anchored automatically from your service history!"
            : added > 0 ? $"Added {added} reminder(s)." : "All starter reminders are already added.";
        await DisplayAlertAsync("Schedule Updated", note, "OK");
    }
}
