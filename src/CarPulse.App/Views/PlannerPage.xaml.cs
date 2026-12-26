using System.Globalization;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;
using Microsoft.Maui.Controls.Shapes;

namespace CarPulse.App.Views;

public partial class PlannerPage : ContentPage
{
    private readonly AppStateService _state;
    private Vehicle? _vehicle;
    private PlannerTask? _editing;
    private string _filter = "ToDo";
    private bool _isSaving;

    public PlannerPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
        GroupPicker.SelectedIndex = 0;
        PriorityPicker.SelectedIndex = 1;
        TargetDatePicker.Date = DateTime.Today.AddDays(14);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private void OnTargetDateToggled(object? sender, ToggledEventArgs e) => TargetDateBox.IsVisible = e.Value;

    private async Task LoadAsync()
    {
        _vehicle = await _state.EnsureActiveVehicleAsync();
        var s = _state.Settings;
        var cur = s.CurrencySymbol;
        var dLabel = UnitConverter.DistanceLabel(s.DistanceUnit);

        EstCostLabel.Text = $"Est. Cost ({cur})";
        TargetOdoLabel.Text = $"Target Odo ({dLabel})";

        var all = await _state.Database.GetPlannerTasksAsync(_vehicle.Id);
        var todoCount = all.Count(t => t.Status == PlannerStatus.ToDo);
        var activeCount = all.Count(t => t.Status == PlannerStatus.InProgress);
        var doneCount = all.Count(t => t.Status == PlannerStatus.Done);
        var openBudget = all.Where(t => t.Status != PlannerStatus.Done).Sum(t => t.EstimatedCost ?? 0);

        TodoCountLabel.Text = todoCount.ToString();
        ProgressCountLabel.Text = activeCount.ToString();
        DoneCountLabel.Text = doneCount.ToString();
        BudgetLabel.Text = openBudget > 0 ? $"{cur}{openBudget:N0}" : "—";

        UpdateFilterButtons();

        var shown = _filter switch
        {
            "ToDo" => all.Where(t => t.Status == PlannerStatus.ToDo).ToList(),
            "InProgress" => all.Where(t => t.Status == PlannerStatus.InProgress).ToList(),
            "Done" => all.Where(t => t.Status == PlannerStatus.Done).ToList(),
            _ => all
        };

        TasksStack.Children.Clear();
        if (shown.Count == 0)
        {
            TasksStack.Children.Add(new Label
            {
                Text = _filter == "ToDo"
                    ? "Nothing queued yet. Tap + to plan repairs, fixes, or upgrades/mods before you spend."
                    : "No tasks in this column.",
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(16, 28),
                TextColor = Color.FromArgb("#94A3B8")
            });
            return;
        }

        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var cardBg = isDark ? Color.FromArgb("#101829") : Colors.White;
        var mutedCol = isDark ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569");
        var secBg = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4");
        var secBorder = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE");
        var secFg = isDark ? Colors.White : Color.FromArgb("#0B1324");

        foreach (var t in shown)
        {
            var (prioText, prioColor) = t.Priority switch
            {
                PlannerPriority.High => ("HIGH", Color.FromArgb("#E11D48")),
                PlannerPriority.Low => ("LOW", Color.FromArgb("#64748B")),
                _ => ("MED", Color.FromArgb("#D97706"))
            };
            var (grpText, grpColor) = t.TargetGroup switch
            {
                ExpenseGroup.Part => ("Part", Color.FromArgb("#0284C7")),
                ExpenseGroup.Upgrade => ("Mod", Color.FromArgb("#9333EA")),
                ExpenseGroup.Other => ("Other", Color.FromArgb("#D97706")),
                _ => ("Service", Color.FromArgb("#0D9488"))
            };

            var card = new Border
            {
                BackgroundColor = cardBg,
                Stroke = t.Status == PlannerStatus.Done
                    ? (isDark ? Color.FromArgb("#22324C") : Color.FromArgb("#CBD5E1"))
                    : prioColor.WithAlpha(0.75f),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 16 },
                Padding = new Thickness(12)
            };

            var body = new VerticalStackLayout { Spacing = 7 };
            var head = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 8 };
            head.Add(new Label
            {
                Text = t.Title,
                FontFamily = "OpenSansSemibold",
                FontSize = 15,
                TextDecorations = t.Status == PlannerStatus.Done ? TextDecorations.Strikethrough : TextDecorations.None
            }, 0, 0);

            var badges = new HorizontalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Start };
            badges.Add(new Border
            {
                BackgroundColor = grpColor,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 6 },
                Padding = new Thickness(6, 2),
                Content = new Label { Text = grpText, TextColor = Colors.White, FontSize = 10, FontFamily = "OpenSansSemibold" }
            });
            badges.Add(new Border
            {
                BackgroundColor = prioColor,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 6 },
                Padding = new Thickness(6, 2),
                Content = new Label { Text = prioText, TextColor = Colors.White, FontSize = 10, FontFamily = "OpenSansSemibold" }
            });
            head.Add(badges, 1, 0);
            body.Add(head);

            var meta = new List<string>();
            if (t.EstimatedCost is > 0) meta.Add($"Est. {cur}{t.EstimatedCost.Value:N0}");
            if (t.TargetOdometerKm is > 0) meta.Add($"At {UnitConverter.FromKm(t.TargetOdometerKm.Value, s.DistanceUnit):N0} {dLabel}");
            if (t.TargetDateUtc.HasValue) meta.Add($"Target {t.TargetDateUtc.Value.ToLocalTime():dd MMM yyyy}");
            if (t.Status == PlannerStatus.Done && t.CompletedAtUtc.HasValue) meta.Add($"Done {t.CompletedAtUtc.Value.ToLocalTime():dd MMM}");
            if (!string.IsNullOrWhiteSpace(t.Notes)) meta.Add(t.Notes);
            if (meta.Count > 0)
                body.Add(new Label { Text = string.Join(" · ", meta), FontSize = 11.5, TextColor = mutedCol });

            var actions = new Grid
            {
                ColumnDefinitions =
                [
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Auto),
                    new ColumnDefinition(GridLength.Auto)
                ],
                ColumnSpacing = 6
            };

            var stageText = t.Status switch
            {
                PlannerStatus.ToDo => "Start",
                PlannerStatus.InProgress => "Mark Done",
                _ => "Reopen"
            };
            var stageBtn = new Button
            {
                Text = stageText,
                FontSize = 11.5,
                MinimumHeightRequest = 34,
                CornerRadius = 10,
                BackgroundColor = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E"),
                TextColor = isDark ? Color.FromArgb("#041E1D") : Colors.White
            };
            stageBtn.Clicked += async (_, _) => await AdvanceTaskAsync(t);

            var logBtn = new Button
            {
                Text = "Log It",
                FontSize = 11.5,
                Padding = new Thickness(10, 4),
                MinimumHeightRequest = 34,
                CornerRadius = 10,
                BackgroundColor = secBg,
                BorderColor = secBorder,
                BorderWidth = 1,
                TextColor = secFg
            };
            logBtn.Clicked += async (_, _) =>
            {
                var costParam = t.EstimatedCost is > 0 ? $"&cost={Uri.EscapeDataString(t.EstimatedCost.Value.ToString("0.##", CultureInfo.InvariantCulture))}" : string.Empty;
                await Shell.Current.GoToAsync($"{nameof(ExpenseEditorPage)}?title={Uri.EscapeDataString(t.Title)}&group={(int)t.TargetGroup}{costParam}");
            };

            var editBtn = new Button
            {
                Text = "Edit",
                FontSize = 11.5,
                Padding = new Thickness(10, 4),
                MinimumHeightRequest = 34,
                CornerRadius = 10,
                BackgroundColor = secBg,
                BorderColor = secBorder,
                BorderWidth = 1,
                TextColor = secFg
            };
            editBtn.Clicked += (_, _) => OpenEditor(t);

            actions.Add(stageBtn, 0, 0);
            actions.Add(logBtn, 1, 0);
            actions.Add(editBtn, 2, 0);
            body.Add(actions);

            card.Content = body;
            TasksStack.Children.Add(card);
        }
    }

    private async Task AdvanceTaskAsync(PlannerTask t)
    {
        if (t.Status == PlannerStatus.ToDo)
        {
            t.Status = PlannerStatus.InProgress;
        }
        else if (t.Status == PlannerStatus.InProgress)
        {
            t.Status = PlannerStatus.Done;
            t.CompletedAtUtc = DateTime.UtcNow;
            await _state.Database.SavePlannerTaskAsync(t);
            _state.NotifyDataChanged();

            var logNow = await DisplayAlertAsync("Task Done", $"Log '{t.Title}' in your expense history now?", "Log It", "Later");
            if (logNow)
            {
                var costParam = t.EstimatedCost is > 0 ? $"&cost={Uri.EscapeDataString(t.EstimatedCost.Value.ToString("0.##", CultureInfo.InvariantCulture))}" : string.Empty;
                await Shell.Current.GoToAsync($"{nameof(ExpenseEditorPage)}?title={Uri.EscapeDataString(t.Title)}&group={(int)t.TargetGroup}{costParam}");
                return;
            }
            await LoadAsync();
            return;
        }
        else
        {
            t.Status = PlannerStatus.ToDo;
            t.CompletedAtUtc = null;
        }

        await _state.Database.SavePlannerTaskAsync(t);
        _state.NotifyDataChanged();
        await LoadAsync();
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
            (FilterTodoBtn, "ToDo"),
            (FilterActiveBtn, "InProgress"),
            (FilterDoneBtn, "Done"),
            (FilterAllBtn, "All")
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

    private void OnNewTaskClicked(object? sender, EventArgs e) => OpenEditor(null);

    private void OpenEditor(PlannerTask? task)
    {
        _editing = task;
        var s = _state.Settings;
        if (task == null)
        {
            EditorTitleLabel.Text = "New Planned Task";
            SaveBtn.Text = "Save Task";
            DeleteEditBtn.IsVisible = false;
            TitleEntry.Text = string.Empty;
            GroupPicker.SelectedIndex = 0;
            PriorityPicker.SelectedIndex = 1;
            EstCostEntry.Text = string.Empty;
            TargetOdoEntry.Text = string.Empty;
            TargetDateSwitch.IsToggled = false;
            TargetDatePicker.Date = DateTime.Today.AddDays(14);
            NotesEntry.Text = string.Empty;
        }
        else
        {
            EditorTitleLabel.Text = "Edit Task";
            SaveBtn.Text = "Update Task";
            DeleteEditBtn.IsVisible = true;
            TitleEntry.Text = task.Title;
            GroupPicker.SelectedIndex = task.TargetGroup switch
            {
                ExpenseGroup.Part => 1,
                ExpenseGroup.Upgrade => 2,
                ExpenseGroup.Other => 3,
                _ => 0
            };
            PriorityPicker.SelectedIndex = (int)task.Priority;
            EstCostEntry.Text = task.EstimatedCost is > 0 ? task.EstimatedCost.Value.ToString("0.##", CultureInfo.InvariantCulture) : string.Empty;
            TargetOdoEntry.Text = task.TargetOdometerKm is > 0
                ? UnitConverter.FromKm(task.TargetOdometerKm.Value, s.DistanceUnit).ToString("0", CultureInfo.InvariantCulture)
                : string.Empty;
            TargetDateSwitch.IsToggled = task.TargetDateUtc.HasValue;
            TargetDatePicker.Date = task.TargetDateUtc?.ToLocalTime().Date ?? DateTime.Today.AddDays(14);
            NotesEntry.Text = task.Notes;
        }
        EditorCard.IsVisible = true;
    }

    private void OnCancelEditClicked(object? sender, EventArgs e)
    {
        EditorCard.IsVisible = false;
        _editing = null;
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
                await DisplayAlertAsync("Missing Title", "Enter what you want to fix, service, or upgrade.", "OK");
                return;
            }

            var s = _state.Settings;
            var group = GroupPicker.SelectedIndex switch
            {
                1 => ExpenseGroup.Part,
                2 => ExpenseGroup.Upgrade,
                3 => ExpenseGroup.Other,
                _ => ExpenseGroup.Service
            };
            var est = NumberParser.ParseFlexibleDouble(EstCostEntry.Text);
            var odoRaw = NumberParser.ParseFlexibleDouble(TargetOdoEntry.Text);

            var task = _editing ?? new PlannerTask { VehicleId = _vehicle.Id };
            task.VehicleId = _vehicle.Id;
            task.Title = title;
            task.TargetGroup = group;
            task.Priority = (PlannerPriority)Math.Clamp(PriorityPicker.SelectedIndex, 0, 2);
            task.EstimatedCost = est is > 0 ? Math.Round(est.Value, 2) : null;
            task.TargetOdometerKm = odoRaw is > 0 ? UnitConverter.ToKm(odoRaw.Value, s.DistanceUnit) : null;
            task.TargetDateUtc = TargetDateSwitch.IsToggled
                ? DateTime.SpecifyKind((TargetDatePicker.Date ?? DateTime.Today).Date, DateTimeKind.Local).ToUniversalTime()
                : null;
            task.Notes = NotesEntry.Text?.Trim() ?? string.Empty;

            await _state.Database.SavePlannerTaskAsync(task);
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

    private async void OnDeleteEditingClicked(object? sender, EventArgs e)
    {
        if (_editing == null) return;
        var ok = await DisplayAlertAsync("Delete Task", $"Delete '{_editing.Title}'?", "Delete", "Cancel");
        if (!ok) return;
        await _state.Database.DeletePlannerTaskAsync(_editing.Id);
        EditorCard.IsVisible = false;
        _editing = null;
        _state.NotifyDataChanged();
        await LoadAsync();
    }
}
