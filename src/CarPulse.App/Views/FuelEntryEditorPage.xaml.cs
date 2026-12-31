using System.ComponentModel;
using System.Globalization;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

[QueryProperty(nameof(EntryId), "id")]
public partial class FuelEntryEditorPage : ContentPage
{
    private readonly AppStateService _state;
    private Vehicle? _vehicle;
    private List<FuelEntry> _existing = [];
    private FuelEntry? _editing;
    private bool _tripMode;
    private bool _isUpdatingCalc;
    private bool _userEditedPrice;
    private string? _autoFilledField;
    private bool _loaded;
    private bool _isSaving;
    private string _receiptPath = string.Empty;
    private string _originalReceiptPath = string.Empty;
    private readonly List<string> _newPickedFiles = [];
    private readonly HashSet<string> _selectedTags = new(StringComparer.OrdinalIgnoreCase);

    private static readonly string[] DefaultTags = ["City", "Highway", "Mixed", "A/C", "Traffic", "Hills"];

    public string EntryId { get; set; } = string.Empty;

    public FuelEntryEditorPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
        PaymentPicker.SelectedIndex = 0;
        TankPicker.SelectedIndex = 0;
        BuildTagChips();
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
        _existing = await _state.Database.GetFuelEntriesAsync(_vehicle.Id);
        var settings = _state.Settings;
        var cur = settings.CurrencySymbol;
        var dLabel = UnitConverter.DistanceLabel(settings.DistanceUnit);
        var vLabel = UnitConverter.VolumeLabel(settings.VolumeUnit);

        TankCard.IsVisible = _vehicle.IsBiFuel;
        VolLabel.Text = $"Volume ({vLabel})";
        PriceLabel.Text = $"Price / {vLabel} ({cur})";
        TotalLabel.Text = $"Total Cost ({cur})";
        UpdateOdoHeader();

        // Station suggestion chips
        StationChipsStack.Children.Clear();
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var chipIdleBg = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4");
        var chipIdleBorder = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE");
        var chipIdleFg = isDark ? Colors.White : Color.FromArgb("#0B1324");
        var stations = await _state.Database.GetStationSuggestionsAsync(_vehicle.Id);
        foreach (var st in stations.Take(4))
        {
            var chip = new Button
            {
                Text = st,
                FontSize = 11,
                Padding = new Thickness(8, 3),
                MinimumHeightRequest = 30,
                CornerRadius = 10,
                BackgroundColor = chipIdleBg,
                BorderColor = chipIdleBorder,
                BorderWidth = 1,
                TextColor = chipIdleFg
            };
            chip.Clicked += (_, _) => StationEntry.Text = st;
            StationChipsStack.Children.Add(chip);
        }

        if (!string.IsNullOrWhiteSpace(EntryId))
        {
            _editing = await _state.Database.GetFuelEntryAsync(EntryId);
        }

        if (_editing != null)
        {
            Title = "Edit Refuel";
            DeleteBtn.IsVisible = true;
            TankPicker.SelectedIndex = _editing.TankNumber == 2 ? 1 : 0;
            var local = _editing.OccurredAtUtc.ToLocalTime();
            DatePickerCtrl.Date = local.Date;
            TimePickerCtrl.Time = local.TimeOfDay;

            _isUpdatingCalc = true;
            OdometerEntry.Text = UnitConverter.FromKm(_editing.OdometerKm, settings.DistanceUnit).ToString("0.#", CultureInfo.InvariantCulture);
            VolumeEntry.Text = UnitConverter.FromLiters(_editing.VolumeLiters, settings.VolumeUnit).ToString("0.###", CultureInfo.InvariantCulture);
            PriceEntry.Text = UnitConverter.ConvertPricePerLiterToDisplay(_editing.PricePerLiter, settings.VolumeUnit).ToString("0.###", CultureInfo.InvariantCulture);
            TotalEntry.Text = _editing.TotalCost.ToString("0.##", CultureInfo.InvariantCulture);
            FullTankSwitch.IsToggled = _editing.IsFullTank;
            MissedFillSwitch.IsToggled = _editing.IsMissedFill;
            _isUpdatingCalc = false;

            StationEntry.Text = _editing.StationName;
            GradeEntry.Text = _editing.FuelGrade;
            NotesEditor.Text = _editing.Notes;
            if (!string.IsNullOrWhiteSpace(_editing.PaymentMethod))
            {
                if (!PaymentPicker.Items.Contains(_editing.PaymentMethod))
                    PaymentPicker.Items.Add(_editing.PaymentMethod);
                PaymentPicker.SelectedItem = _editing.PaymentMethod;
            }

            _selectedTags.Clear();
            foreach (var t in (_editing.DrivingTags ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                _selectedTags.Add(t);
            BuildTagChips();

            _receiptPath = _editing.ReceiptPhotoPath;
            _originalReceiptPath = _editing.ReceiptPhotoPath;
            UpdateReceiptPreview();
        }
        else
        {
            var now = DateTime.Now;
            DatePickerCtrl.Date = now.Date;
            TimePickerCtrl.Time = now.TimeOfDay;
            FullTankSwitch.IsToggled = settings.DefaultFullTank;
            _tripMode = settings.DefaultTripCounterMode;
            UpdateOdoHeader();

            // Always default Driving Conditions to "Mixed" for new refills
            _selectedTags.Clear();
            _selectedTags.Add("Mixed");
            BuildTagChips();

            // Pre-fill previous refuel price for the active tank only if a valid price exists.
            ApplyPreviousFuelPriceForSelectedTank();
            var last = _existing.OrderByDescending(e => e.OccurredAtUtc).ThenByDescending(e => e.OdometerKm).FirstOrDefault();
            if (last != null)
            {
                var prevDisp = UnitConverter.FromKm(last.OdometerKm, settings.DistanceUnit);
                PrevOdoHint.Text = $"Previous reading: {prevDisp:N0} {dLabel} ({last.OccurredAtUtc.ToLocalTime():dd MMM})";
            }
            else if (_vehicle.InitialOdometerKm > 0)
            {
                var baseDisp = UnitConverter.FromKm(_vehicle.InitialOdometerKm, settings.DistanceUnit);
                PrevOdoHint.Text = $"Baseline odometer: {baseDisp:N0} {dLabel}";
            }
        }

        UpdatePreview();
    }

    private void BuildTagChips()
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var activeBg = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E");
        var activeFg = isDark ? Color.FromArgb("#041E1D") : Colors.White;
        var idleBg = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4");
        var idleBorder = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE");
        var idleFg = isDark ? Colors.White : Color.FromArgb("#0B1324");
        TagsFlex.Children.Clear();
        foreach (var tag in DefaultTags)
        {
            var active = _selectedTags.Contains(tag);
            var chip = new Button
            {
                Text = tag,
                FontSize = 11,
                Padding = new Thickness(10, 4),
                Margin = new Thickness(0, 0, 6, 6),
                MinimumHeightRequest = 32,
                CornerRadius = 12,
                BackgroundColor = active ? activeBg : idleBg,
                BorderColor = active ? activeBg : idleBorder,
                BorderWidth = 1,
                TextColor = active ? activeFg : idleFg
            };
            chip.Clicked += (_, _) =>
            {
                if (!_selectedTags.Add(tag)) _selectedTags.Remove(tag);
                BuildTagChips();
            };
            TagsFlex.Children.Add(chip);
        }
    }

    private void UpdateOdoHeader()
    {
        var dLabel = UnitConverter.DistanceLabel(_state.Settings.DistanceUnit);
        OdoHeaderLabel.Text = _tripMode ? $"Trip Distance Since Last ({dLabel})" : $"Odometer Reading ({dLabel})";
        TripModeBtn.Text = _tripMode ? "Switch to Odometer" : "Switch to Trip";
        OdometerEntry.Placeholder = _tripMode ? "e.g. 420" : "e.g. 42560";
    }

    private void OnToggleTripModeClicked(object? sender, EventArgs e)
    {
        _tripMode = !_tripMode;
        UpdateOdoHeader();
        OdometerEntry.Text = string.Empty;
        UpdatePreview();
    }

    private void ApplyPreviousFuelPriceForSelectedTank()
    {
        if (_editing != null || _userEditedPrice) return;
        var tank = TankPicker.SelectedIndex == 1 ? 2 : 1;
        var lastWithPrice = _existing
            .Where(e => (e.TankNumber <= 0 ? 1 : e.TankNumber) == tank && e.PricePerLiter > 0)
            .OrderByDescending(e => e.OccurredAtUtc)
            .ThenByDescending(e => e.OdometerKm)
            .FirstOrDefault();

        _isUpdatingCalc = true;
        if (lastWithPrice != null)
        {
            var lastPriceDisp = UnitConverter.ConvertPricePerLiterToDisplay(lastWithPrice.PricePerLiter, _state.Settings.VolumeUnit);
            PriceEntry.Text = lastPriceDisp.ToString("0.###", CultureInfo.InvariantCulture);
        }
        else
        {
            PriceEntry.Text = string.Empty;
        }
        _isUpdatingCalc = false;
    }

    private void OnVolumeChanged(object? sender, TextChangedEventArgs e) => ApplyTwoOfThree("volume");
    private void OnPriceChanged(object? sender, TextChangedEventArgs e)
    {
        if (!_isUpdatingCalc) _userEditedPrice = true;
        ApplyTwoOfThree("price");
    }
    private void OnTotalChanged(object? sender, TextChangedEventArgs e) => ApplyTwoOfThree("total");

    private void ApplyTwoOfThree(string editedField)
    {
        if (_isUpdatingCalc) return;
        if (_autoFilledField == editedField)
            _autoFilledField = null;

        var vol = ParseOpt(VolumeEntry.Text);
        var price = ParseOpt(PriceEntry.Text);
        var total = ParseOpt(TotalEntry.Text);

        var calcVol = _autoFilledField == "volume" ? null : vol;
        var calcPrice = _autoFilledField == "price" ? null : price;
        var calcTotal = _autoFilledField == "total" ? null : total;

        var (nv, np, nt) = FuelEfficiencyCalculator.CalculateTwoOfThree(calcVol, calcPrice, calcTotal, editedField);

        _isUpdatingCalc = true;
        if (editedField != "volume" && nv.HasValue && (!vol.HasValue || _autoFilledField == "volume" || (editedField == "total" && price.HasValue)))
        {
            VolumeEntry.Text = nv.Value.ToString("0.###", CultureInfo.InvariantCulture);
            _autoFilledField = "volume";
        }
        else if (editedField != "price" && np.HasValue && (!price.HasValue || _autoFilledField == "price" || (editedField == "total" && vol.HasValue)))
        {
            PriceEntry.Text = np.Value.ToString("0.###", CultureInfo.InvariantCulture);
            _autoFilledField = "price";
        }
        else if (editedField != "total" && nt.HasValue && (!total.HasValue || _autoFilledField == "total" || (vol.HasValue && price.HasValue)))
        {
            TotalEntry.Text = nt.Value.ToString("0.##", CultureInfo.InvariantCulture);
            _autoFilledField = "total";
        }
        _isUpdatingCalc = false;

        UpdatePreview();
    }

    private void OnAnyInputChanged(object? sender, EventArgs e)
    {
        if (ReferenceEquals(sender, TankPicker) && _loaded && _editing == null)
            ApplyPreviousFuelPriceForSelectedTank();
        UpdatePreview();
    }
    private void OnAnySwitchChanged(object? sender, ToggledEventArgs e) => UpdatePreview();
    private void OnDateChanged(object? sender, DateChangedEventArgs e) => UpdatePreview();
    private void OnTimeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TimePicker.Time)) UpdatePreview();
    }

    private DateTime GetSelectedUtc()
    {
        var date = DatePickerCtrl.Date ?? DateTime.Today;
        var time = TimePickerCtrl.Time ?? DateTime.Now.TimeOfDay;
        var local = date.Date.Add(time);
        return DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime();
    }

    private double? ResolveOdometerKm()
    {
        var raw = ParseOpt(OdometerEntry.Text);
        if (!raw.HasValue || raw.Value < 0) return null;
        var distKm = UnitConverter.ToKm(raw.Value, _state.Settings.DistanceUnit);
        if (!_tripMode) return distKm;

        var selectedUtc = GetSelectedUtc();
        var tank = TankPicker.SelectedIndex == 1 ? 2 : 1;
        var prev = _existing
            .Where(e => e.Id != _editing?.Id && (e.TankNumber <= 0 ? 1 : e.TankNumber) == tank && e.OccurredAtUtc <= selectedUtc)
            .OrderByDescending(e => e.OccurredAtUtc)
            .ThenByDescending(e => e.OdometerKm)
            .FirstOrDefault();

        var baseline = prev?.OdometerKm ?? _vehicle?.InitialOdometerKm ?? 0;
        return baseline + distKm;
    }

    private void UpdatePreview()
    {
        if (!_loaded || _vehicle == null) return;
        var settings = _state.Settings;
        var dLabel = UnitConverter.DistanceLabel(settings.DistanceUnit);
        var odoKm = ResolveOdometerKm();
        var volDisp = ParseOpt(VolumeEntry.Text) ?? 0;
        var priceDisp = ParseOpt(PriceEntry.Text) ?? 0;
        var total = ParseOpt(TotalEntry.Text) ?? 0;

        if (!odoKm.HasValue || volDisp <= 0)
        {
            PreviewHeadline.Text = "Enter odometer and fuel amount";
            PreviewDetail.Text = "Enter any 2 of Volume, Price, and Total Cost to auto-calculate the 3rd.";
            PreviewWarnings.IsVisible = false;
            return;
        }

        var candidate = new FuelEntry
        {
            Id = _editing?.Id ?? "__preview__",
            VehicleId = _vehicle.Id,
            TankNumber = TankPicker.SelectedIndex == 1 ? 2 : 1,
            OccurredAtUtc = GetSelectedUtc(),
            OdometerKm = odoKm.Value,
            VolumeLiters = UnitConverter.ToLiters(volDisp, settings.VolumeUnit),
            PricePerLiter = UnitConverter.ConvertPricePerDisplayToLiter(priceDisp, settings.VolumeUnit),
            TotalCost = total,
            IsFullTank = FullTankSwitch.IsToggled,
            IsMissedFill = MissedFillSwitch.IsToggled
        };

        var cap = candidate.TankNumber == 2 ? _vehicle.SecondaryTankCapacityLiters : _vehicle.TankCapacityLiters;
        var preview = FuelEfficiencyCalculator.PreviewEntry(_existing, candidate, cap);

        var effText = preview.EstimatedKmPerLiter.HasValue
            ? $"Est. {UnitConverter.FormatEfficiency(preview.EstimatedKmPerLiter, settings.EfficiencyUnit, settings.ShowThreeDecimals)}"
            : "Pending baseline / full tank";
        if (preview.SpanDistanceKm.HasValue)
            effText += $" over {UnitConverter.FromKm(preview.SpanDistanceKm.Value, settings.DistanceUnit):0.#} {dLabel}";
        else if (preview.StepDistanceKm.HasValue)
            effText += $" (+{UnitConverter.FromKm(preview.StepDistanceKm.Value, settings.DistanceUnit):0.#} {dLabel})";

        PreviewHeadline.Text = effText;
        PreviewDetail.Text = preview.StatusNote;

        if (preview.Warnings.Count > 0)
        {
            PreviewWarnings.Text = string.Join("\n", preview.Warnings.Select(w => "⚠ " + w));
            PreviewWarnings.IsVisible = true;
        }
        else
        {
            PreviewWarnings.IsVisible = false;
        }
    }

    private void OnToggleMoreClicked(object? sender, EventArgs e)
    {
        MoreSection.IsVisible = !MoreSection.IsVisible;
        MoreToggleBtn.Text = MoreSection.IsVisible
            ? "▾ Hide extra details"
            : "▸ More details (station, tags, receipt, notes)";
    }

    private async void OnPickReceiptClicked(object? sender, EventArgs e)
    {
        var saved = await _state.Attachments.PickAndSavePhotoAsync("fuel");
        if (saved != null)
        {
            _newPickedFiles.Add(saved);
            _receiptPath = saved;
            UpdateReceiptPreview();
        }
    }

    private void OnRemoveReceiptClicked(object? sender, EventArgs e)
    {
        // Defer actual file deletion until Save so cancelling never leaves a broken DB path.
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
            var odoKm = ResolveOdometerKm();
            var volDisp = ParseOpt(VolumeEntry.Text);
            var priceDisp = ParseOpt(PriceEntry.Text);
            var total = ParseOpt(TotalEntry.Text);

            if (!odoKm.HasValue || odoKm.Value < 0)
            {
                await DisplayAlertAsync("Missing Odometer", "Please enter a valid odometer or trip distance.", "OK");
                return;
            }
            if (volDisp is not > 0 && priceDisp is > 0 && total is > 0)
                volDisp = Math.Round(total.Value / priceDisp.Value, 3);

            if (volDisp is not > 0)
            {
                await DisplayAlertAsync("Missing Volume", "Please enter a fuel volume greater than zero (or price + total).", "OK");
                return;
            }

            var volL = UnitConverter.ToLiters(volDisp.Value, settings.VolumeUnit);
            var finalTotal = total ?? (priceDisp.HasValue ? Math.Round(volDisp.Value * priceDisp.Value, 2) : 0);
            var finalPricePerLiter = priceDisp.HasValue
                ? UnitConverter.ConvertPricePerDisplayToLiter(priceDisp.Value, settings.VolumeUnit)
                : (volL > 0 ? finalTotal / volL : 0);

            if (finalTotal <= 0)
            {
                await DisplayAlertAsync("Missing Cost", "Please enter fuel price or total cost.", "OK");
                return;
            }

            var entry = _editing ?? new FuelEntry { VehicleId = _vehicle.Id };
            entry.VehicleId = _vehicle.Id;
            entry.TankNumber = TankPicker.SelectedIndex == 1 ? 2 : 1;
            entry.OccurredAtUtc = GetSelectedUtc();
            entry.OdometerKm = odoKm.Value;
            entry.VolumeLiters = Math.Round(volL, 4);
            entry.PricePerLiter = Math.Round(finalPricePerLiter, 4);
            entry.TotalCost = Math.Round(finalTotal, 2);
            entry.IsFullTank = FullTankSwitch.IsToggled;
            entry.IsMissedFill = MissedFillSwitch.IsToggled;
            entry.StationName = StationEntry.Text?.Trim() ?? string.Empty;
            entry.FuelGrade = GradeEntry.Text?.Trim() ?? string.Empty;
            entry.PaymentMethod = PaymentPicker.SelectedItem?.ToString() ?? string.Empty;
            entry.DrivingTags = string.Join(", ", _selectedTags);
            entry.ReceiptPhotoPath = _receiptPath;
            entry.Notes = NotesEditor.Text?.Trim() ?? string.Empty;

            var cap = entry.TankNumber == 2 ? _vehicle.SecondaryTankCapacityLiters : _vehicle.TankCapacityLiters;
            var preview = FuelEfficiencyCalculator.PreviewEntry(_existing, entry, cap);
            if (preview.Warnings.Count > 0)
            {
                var proceed = await DisplayAlertAsync(
                    "Check Entry",
                    string.Join("\n", preview.Warnings) + "\n\nSave anyway?",
                    "Save", "Review");
                if (!proceed) return;
            }

            await _state.Database.SaveFuelEntryAsync(entry);
            // Delete replaced/removed original receipt and any discarded re-picks only after DB save succeeds.
            if (!string.IsNullOrWhiteSpace(_originalReceiptPath) && _originalReceiptPath != _receiptPath)
                _state.Attachments.TryDelete(_originalReceiptPath);
            foreach (var f in _newPickedFiles.Where(f => f != _receiptPath))
                _state.Attachments.TryDelete(f);
            _originalReceiptPath = _receiptPath;
            _newPickedFiles.Clear();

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
        if (_editing == null || _vehicle == null) return;
        var confirm = await DisplayAlertAsync("Delete Refuel", "Delete this fuel entry and recalculate efficiency?", "Delete", "Cancel");
        if (!confirm) return;

        _state.Attachments.TryDelete(_editing.ReceiptPhotoPath);
        foreach (var f in _newPickedFiles) _state.Attachments.TryDelete(f);
        _newPickedFiles.Clear();
        await _state.Database.DeleteFuelEntryAsync(_editing.Id, _vehicle.Id);
        _state.NotifyDataChanged();
        await Shell.Current.GoToAsync("..");
    }

    private static double? ParseOpt(string? text) => NumberParser.ParseFlexibleDouble(text);
}
