using System.Globalization;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

[QueryProperty(nameof(EntryId), "id")]
[QueryProperty(nameof(PresetTitle), "title")]
[QueryProperty(nameof(PresetCategoryId), "categoryId")]
[QueryProperty(nameof(PresetGroup), "group")]
[QueryProperty(nameof(PresetCost), "cost")]
public partial class ExpenseEditorPage : ContentPage
{
    private readonly AppStateService _state;
    private Vehicle? _vehicle;
    private ExpenseEntry? _editing;
    private ExpenseGroup _group = ExpenseGroup.Service;
    private List<ExpenseCategory> _groupCategories = [];
    private string _receiptPath = string.Empty;
    private string _originalReceiptPath = string.Empty;
    private readonly List<string> _newPickedFiles = [];
    private bool _loaded;
    private bool _isSaving;

    public string EntryId { get; set; } = string.Empty;
    public string PresetTitle { get; set; } = string.Empty;
    public string PresetCategoryId { get; set; } = string.Empty;
    public string PresetGroup { get; set; } = string.Empty;
    public string PresetCost { get; set; } = string.Empty;

    public ExpenseEditorPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_loaded) return;
        _loaded = true;
        await InitAsync();
    }

    private async Task InitAsync()
    {
        _vehicle = await _state.EnsureActiveVehicleAsync();
        var settings = _state.Settings;
        var cur = settings.CurrencySymbol;
        var dLabel = UnitConverter.DistanceLabel(settings.DistanceUnit);

        PartsCostLabel.Text = $"Parts ({cur}, optional)";
        LaborCostLabel.Text = $"Labor ({cur}, optional)";
        TotalCostLabel.Text = $"Total Cost ({cur})";
        OdoLabel.Text = $"Odometer ({dLabel})";
        WarrantyKmLabel.Text = $"Warranty Odo ({dLabel})";
        RemKmLabel.Text = $"Every ({dLabel})";

        // Vendor quick chips
        VendorChipsStack.Children.Clear();
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var chipBg = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4");
        var chipBorder = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE");
        var chipFg = isDark ? Colors.White : Color.FromArgb("#0B1324");
        foreach (var v in (await _state.Database.GetVendorSuggestionsAsync(_vehicle.Id)).Take(4))
        {
            var chip = new Button
            {
                Text = v, FontSize = 11, Padding = new Thickness(8, 3), MinimumHeightRequest = 30,
                CornerRadius = 10, BackgroundColor = chipBg, BorderColor = chipBorder, BorderWidth = 1, TextColor = chipFg
            };
            chip.Clicked += (_, _) => VendorEntry.Text = v;
            VendorChipsStack.Children.Add(chip);
        }

        if (!string.IsNullOrWhiteSpace(EntryId))
            _editing = await _state.Database.GetExpenseAsync(EntryId);

        if (_editing != null)
        {
            Title = "Edit Record";
            DeleteBtn.IsVisible = true;
            ReminderCard.IsVisible = false;
            _group = _editing.Group;
            UpdateGroupUi();
            await LoadCategoriesAsync(_editing.CategoryId);

            TitleEntry.Text = _editing.Title;
            DatePickerCtrl.Date = _editing.OccurredAtUtc.ToLocalTime().Date;
            if (_editing.OdometerKm.HasValue)
                OdometerEntry.Text = UnitConverter.FromKm(_editing.OdometerKm.Value, settings.DistanceUnit).ToString("0.#", CultureInfo.InvariantCulture);
            if (_editing.PartsCost.HasValue) PartsCostEntry.Text = _editing.PartsCost.Value.ToString("0.##", CultureInfo.InvariantCulture);
            if (_editing.LaborCost.HasValue) LaborCostEntry.Text = _editing.LaborCost.Value.ToString("0.##", CultureInfo.InvariantCulture);
            TotalCostEntry.Text = _editing.TotalCost.ToString("0.##", CultureInfo.InvariantCulture);
            VendorEntry.Text = _editing.VendorName;
            PartBrandEntry.Text = _editing.PartBrand;
            PartNumberEntry.Text = _editing.PartNumber;
            if (_editing.WarrantyExpiryUtc.HasValue)
            {
                WarrantySwitch.IsToggled = true;
                WarrantyDatePicker.Date = _editing.WarrantyExpiryUtc.Value.ToLocalTime().Date;
            }
            if (_editing.WarrantyExpiryKm.HasValue)
                WarrantyKmEntry.Text = UnitConverter.FromKm(_editing.WarrantyExpiryKm.Value, settings.DistanceUnit).ToString("0", CultureInfo.InvariantCulture);
            _receiptPath = _editing.ReceiptPhotoPath;
            _originalReceiptPath = _editing.ReceiptPhotoPath;
            NotesEditor.Text = _editing.Notes;
            UpdateReceiptPreview();
        }
        else
        {
            DatePickerCtrl.Date = DateTime.Today;
            WarrantyDatePicker.Date = DateTime.Today.AddYears(1);
            var latestOdo = await _state.Database.GetLatestOdometerKmAsync(_vehicle);
            if (latestOdo > 0)
                OdometerEntry.Text = UnitConverter.FromKm(latestOdo, settings.DistanceUnit).ToString("0", CultureInfo.InvariantCulture);

            if (!string.IsNullOrWhiteSpace(PresetCategoryId))
            {
                var allCats = await _state.Database.GetCategoriesAsync();
                var preset = allCats.FirstOrDefault(c => c.Id == PresetCategoryId);
                if (preset != null) _group = preset.Group;
            }
            else if (int.TryParse(PresetGroup, out var pg) && Enum.IsDefined(typeof(ExpenseGroup), pg))
            {
                _group = (ExpenseGroup)pg;
            }

            UpdateGroupUi();
            await LoadCategoriesAsync(PresetCategoryId);
            if (!string.IsNullOrWhiteSpace(PresetTitle))
                TitleEntry.Text = PresetTitle;
            if (!string.IsNullOrWhiteSpace(PresetCost))
                TotalCostEntry.Text = PresetCost;
        }
    }

    private async Task LoadCategoriesAsync(string? selectId = null)
    {
        _groupCategories = await _state.Database.GetCategoriesAsync(_group);
        CategoryPicker.ItemsSource = _groupCategories.Select(c => $"{c.IconGlyph} {c.Name}").ToList();
        var idx = !string.IsNullOrWhiteSpace(selectId) ? _groupCategories.FindIndex(c => c.Id == selectId) : 0;
        CategoryPicker.SelectedIndex = idx >= 0 ? idx : (_groupCategories.Count > 0 ? 0 : -1);
    }

    private void UpdateGroupUi()
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var activeBg = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E");
        var activeFg = isDark ? Color.FromArgb("#041E1D") : Colors.White;
        var idleBg = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4");
        var idleBorder = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE");
        var idleFg = isDark ? Color.FromArgb("#F1F5F9") : Color.FromArgb("#0B1324");

        foreach (var (btn, g) in new[] { (BtnService, ExpenseGroup.Service), (BtnPart, ExpenseGroup.Part), (BtnUpgrade, ExpenseGroup.Upgrade), (BtnOther, ExpenseGroup.Other) })
        {
            var sel = _group == g;
            btn.BackgroundColor = sel ? activeBg : idleBg;
            btn.TextColor = sel ? activeFg : idleFg;
            btn.BorderColor = sel ? activeBg : idleBorder;
            btn.BorderWidth = 1;
        }
        PartDetailsCard.IsVisible = _group == ExpenseGroup.Part || _group == ExpenseGroup.Upgrade;
    }

    private async void OnGroupClicked(object? sender, EventArgs e)
    {
        if (sender is Button btn && int.TryParse(btn.CommandParameter?.ToString(), out var g))
        {
            _group = (ExpenseGroup)g;
            UpdateGroupUi();
            await LoadCategoriesAsync();
        }
    }

    private void OnBreakdownChanged(object? sender, TextChangedEventArgs e)
    {
        var parts = ParseOpt(PartsCostEntry.Text);
        var labor = ParseOpt(LaborCostEntry.Text);
        if (parts.HasValue || labor.HasValue)
        {
            TotalCostEntry.Text = ((parts ?? 0) + (labor ?? 0)).ToString("0.##", CultureInfo.InvariantCulture);
        }
    }

    private void OnWarrantyToggled(object? sender, ToggledEventArgs e) => WarrantyDateBox.IsVisible = e.Value;
    private void OnReminderToggled(object? sender, ToggledEventArgs e) => ReminderInputsGrid.IsVisible = e.Value;

    private async void OnPickReceiptClicked(object? sender, EventArgs e)
    {
        var saved = await _state.Attachments.PickAndSavePhotoAsync("exp");
        if (saved != null)
        {
            _newPickedFiles.Add(saved);
            _receiptPath = saved;
            UpdateReceiptPreview();
        }
    }

    private void OnRemoveReceiptClicked(object? sender, EventArgs e)
    {
        _receiptPath = string.Empty;
        UpdateReceiptPreview();
    }

    private void UpdateReceiptPreview()
    {
        var has = !string.IsNullOrWhiteSpace(_receiptPath) && File.Exists(_receiptPath);
        ReceiptPreview.IsVisible = has;
        RemoveReceiptBtn.IsVisible = has;
        if (has) ReceiptPreview.Source = ImageSource.FromFile(_receiptPath);
    }

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        if (_vehicle == null || _isSaving) return;
        _isSaving = true;
        try
        {
            var settings = _state.Settings;
            var total = ParseOpt(TotalCostEntry.Text);
            var partsCost = ParseOpt(PartsCostEntry.Text);
            var laborCost = ParseOpt(LaborCostEntry.Text);
            var odoRaw = ParseOpt(OdometerEntry.Text);
            var wKmRaw = _group == ExpenseGroup.Part ? ParseOpt(WarrantyKmEntry.Text) : null;
            if (total is null or < 0)
            {
                await DisplayAlertAsync("Invalid Cost", "Please enter a valid total cost.", "OK");
                return;
            }
            if (partsCost is < 0 || laborCost is < 0 || odoRaw is < 0 || wKmRaw is < 0)
            {
                await DisplayAlertAsync("Invalid Value", "Parts cost, labor cost, and odometer values cannot be negative.", "OK");
                return;
            }

            var rKmRaw = _editing == null && ReminderSwitch.IsToggled ? ParseOpt(RemKmEntry.Text) : null;
            var rMonths = _editing == null && ReminderSwitch.IsToggled && int.TryParse(RemMonthsEntry.Text?.Trim(), out var rm) && rm > 0 ? rm : (int?)null;
            if (_editing == null && ReminderSwitch.IsToggled && rKmRaw is not > 0 && !rMonths.HasValue)
            {
                await DisplayAlertAsync("Missing Reminder Interval", "Enter a positive distance or month interval for the reminder, or turn off Set Next Reminder.", "OK");
                return;
            }

            var cat = CategoryPicker.SelectedIndex >= 0 && CategoryPicker.SelectedIndex < _groupCategories.Count
                ? _groupCategories[CategoryPicker.SelectedIndex]
                : null;

            var title = string.IsNullOrWhiteSpace(TitleEntry.Text) ? (cat?.Name ?? _group.ToString()) : TitleEntry.Text.Trim();
            double? odoKm = odoRaw.HasValue ? UnitConverter.ToKm(odoRaw.Value, settings.DistanceUnit) : null;
            var localDate = (DatePickerCtrl.Date ?? DateTime.Today).Date.AddHours(12);
            var occurredUtc = DateTime.SpecifyKind(localDate, DateTimeKind.Local).ToUniversalTime();

            var entry = _editing ?? new ExpenseEntry { VehicleId = _vehicle.Id };
            entry.VehicleId = _vehicle.Id;
            entry.Group = _group;
            entry.CategoryId = cat?.Id ?? string.Empty;
            entry.CategoryName = cat?.Name ?? _group.ToString();
            entry.Title = title;
            entry.OccurredAtUtc = occurredUtc;
            entry.OdometerKm = odoKm;
            entry.PartsCost = partsCost;
            entry.LaborCost = laborCost;
            entry.TotalCost = Math.Round(total.Value, 2);
            entry.VendorName = VendorEntry.Text?.Trim() ?? string.Empty;
            entry.PartBrand = _group == ExpenseGroup.Part ? (PartBrandEntry.Text?.Trim() ?? string.Empty) : string.Empty;
            entry.PartNumber = _group == ExpenseGroup.Part ? (PartNumberEntry.Text?.Trim() ?? string.Empty) : string.Empty;
            entry.WarrantyExpiryUtc = _group == ExpenseGroup.Part && WarrantySwitch.IsToggled
                ? DateTime.SpecifyKind((WarrantyDatePicker.Date ?? DateTime.Today).Date, DateTimeKind.Local).ToUniversalTime()
                : null;
            entry.WarrantyExpiryKm = wKmRaw.HasValue ? UnitConverter.ToKm(wKmRaw.Value, settings.DistanceUnit) : null;
            entry.ReceiptPhotoPath = _receiptPath;
            entry.Notes = NotesEditor.Text?.Trim() ?? string.Empty;

            await _state.Database.SaveExpenseAsync(entry);

            if (!string.IsNullOrWhiteSpace(_originalReceiptPath) && _originalReceiptPath != _receiptPath)
                _state.Attachments.TryDelete(_originalReceiptPath);
            foreach (var f in _newPickedFiles.Where(f => f != _receiptPath))
                _state.Attachments.TryDelete(f);
            _originalReceiptPath = _receiptPath;
            _newPickedFiles.Clear();

            // Optional next reminder created straight from the expense entry
            if (_editing == null && ReminderSwitch.IsToggled)
            {
                var intervalKm = rKmRaw.HasValue ? UnitConverter.ToKm(rKmRaw.Value, settings.DistanceUnit) : (double?)null;
                var baseOdo = odoKm ?? await _state.Database.GetLatestOdometerKmAsync(_vehicle);
                var reminder = new Reminder
                {
                    VehicleId = _vehicle.Id,
                    CategoryId = entry.CategoryId,
                    Title = title,
                    IntervalKm = intervalKm,
                    IntervalMonths = rMonths,
                    NextDueOdometerKm = intervalKm.HasValue ? baseOdo + intervalKm.Value : null,
                    NextDueDateUtc = rMonths.HasValue ? occurredUtc.AddMonths(rMonths.Value) : null,
                    LastCompletedOdometerKm = odoKm ?? baseOdo,
                    LastCompletedDateUtc = occurredUtc,
                    IsRecurring = true,
                    IsEnabled = true
                };
                await _state.Database.SaveReminderAsync(reminder);
            }
            else if (_editing == null && !string.IsNullOrWhiteSpace(entry.CategoryId))
            {
                var activeRems = (await _state.Database.GetRemindersAsync(_vehicle.Id))
                    .Where(r => r.IsEnabled && !r.IsCompleted && string.Equals(r.CategoryId, entry.CategoryId, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (activeRems.Count > 0)
                {
                    var names = string.Join(", ", activeRems.Select(r => r.Title));
                    var reset = await DisplayAlertAsync(
                        "Update Reminder?",
                        $"Found matching reminder(s): {names}. Reset next due date/odometer from this record?",
                        "Reset", "Skip");
                    if (reset)
                    {
                        var anchorOdo = odoKm ?? await _state.Database.GetLatestOdometerKmAsync(_vehicle);
                        foreach (var r in activeRems)
                        {
                            ReminderEvaluator.MarkCompleted(r, anchorOdo, occurredUtc);
                            await _state.Database.SaveReminderAsync(r);
                        }
                    }
                }
            }

            _state.NotifyDataChanged();
            await Shell.Current.GoToAsync("..");
        }
        finally
        {
            _isSaving = false;
        }
    }

    private async void OnDeleteClicked(object? sender, EventArgs e)
    {
        if (_editing == null) return;
        var confirm = await DisplayAlertAsync("Delete Record", "Delete this service/expense record?", "Delete", "Cancel");
        if (!confirm) return;

        _state.Attachments.TryDelete(_editing.ReceiptPhotoPath);
        foreach (var f in _newPickedFiles) _state.Attachments.TryDelete(f);
        _newPickedFiles.Clear();
        await _state.Database.DeleteExpenseAsync(_editing.Id);
        _state.NotifyDataChanged();
        await Shell.Current.GoToAsync("..");
    }

    private static double? ParseOpt(string? text) => NumberParser.ParseFlexibleDouble(text);
}
