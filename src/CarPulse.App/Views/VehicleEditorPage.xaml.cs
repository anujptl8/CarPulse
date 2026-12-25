using System.Globalization;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

[QueryProperty(nameof(VehicleId), "id")]
public partial class VehicleEditorPage : ContentPage
{
    private readonly AppStateService _state;
    private Vehicle? _editing;
    private string _selectedColor = "#0D9488";
    private string _photoPath = string.Empty;
    private string _originalPhotoPath = string.Empty;
    private readonly List<string> _newPickedFiles = [];
    private bool _loaded;
    private bool _isSaving;

    private static readonly string[] Palette = ["#0D9488", "#0284C7", "#6366F1", "#E11D48", "#D97706", "#16A34A", "#64748B"];

    public string VehicleId { get; set; } = string.Empty;

    public VehicleEditorPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
        TypePicker.SelectedIndex = 0;
        FuelPicker.SelectedIndex = 0;
        Fuel2Picker.SelectedIndex = 2;
        BuildSwatches();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_loaded) return;
        _loaded = true;

        var settings = _state.Settings;
        CapLabel.Text = $"Tank Capacity ({UnitConverter.VolumeLabel(settings.VolumeUnit)})";
        InitOdoLabel.Text = $"Starting Odometer ({UnitConverter.DistanceLabel(settings.DistanceUnit)})";

        if (!string.IsNullOrWhiteSpace(VehicleId))
        {
            var all = await _state.Database.GetVehiclesAsync(includeArchived: true);
            _editing = all.FirstOrDefault(v => v.Id == VehicleId);
        }

        if (_editing != null)
        {
            Title = "Edit Vehicle";
            DeleteBtn.IsVisible = true;
            NameEntry.Text = _editing.Name;
            TypePicker.SelectedIndex = (int)_editing.Type;
            PlateEntry.Text = _editing.PlateNumber;
            VinEntry.Text = _editing.Vin;
            MakeEntry.Text = _editing.Make;
            ModelEntry.Text = _editing.Model;
            YearEntry.Text = _editing.Year?.ToString() ?? string.Empty;
            _selectedColor = string.IsNullOrWhiteSpace(_editing.ColorHex) ? "#0D9488" : _editing.ColorHex;
            BuildSwatches();
            FuelPicker.SelectedIndex = (int)_editing.PrimaryFuelType;
            if (_editing.TankCapacityLiters.HasValue)
                CapacityEntry.Text = UnitConverter.FromLiters(_editing.TankCapacityLiters.Value, settings.VolumeUnit).ToString("0.#", CultureInfo.InvariantCulture);
            if (_editing.InitialOdometerKm > 0)
                InitialOdoEntry.Text = UnitConverter.FromKm(_editing.InitialOdometerKm, settings.DistanceUnit).ToString("0", CultureInfo.InvariantCulture);
            BiFuelSwitch.IsToggled = _editing.IsBiFuel;
            SecondaryTankGrid.IsVisible = _editing.IsBiFuel;
            if (_editing.SecondaryFuelType.HasValue) Fuel2Picker.SelectedIndex = (int)_editing.SecondaryFuelType.Value;
            if (_editing.SecondaryTankCapacityLiters.HasValue)
                Capacity2Entry.Text = UnitConverter.FromLiters(_editing.SecondaryTankCapacityLiters.Value, settings.VolumeUnit).ToString("0.#", CultureInfo.InvariantCulture);
            _photoPath = _editing.PhotoPath;
            _originalPhotoPath = _editing.PhotoPath;
            UpdatePhotoPreview();
            NotesEditor.Text = _editing.Notes;
        }
        else
        {
            Title = "Add Vehicle";
        }
    }

    private void BuildSwatches()
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var selectedBorder = isDark ? Colors.White : Color.FromArgb("#0F172A");
        ColorSwatchesStack.Children.Clear();
        foreach (var hex in Palette)
        {
            var selected = string.Equals(hex, _selectedColor, StringComparison.OrdinalIgnoreCase);
            var btn = new Button
            {
                WidthRequest = 30,
                HeightRequest = 30,
                CornerRadius = 15,
                MinimumHeightRequest = 30,
                MinimumWidthRequest = 30,
                Padding = 0,
                BackgroundColor = Color.FromArgb(hex),
                BorderColor = selected ? selectedBorder : Colors.Transparent,
                BorderWidth = selected ? 3 : 0
            };
            btn.Clicked += (_, _) => { _selectedColor = hex; BuildSwatches(); };
            ColorSwatchesStack.Children.Add(btn);
        }
    }

    private void OnBiFuelToggled(object? sender, ToggledEventArgs e) => SecondaryTankGrid.IsVisible = e.Value;

    private async void OnPickPhotoClicked(object? sender, EventArgs e)
    {
        var saved = await _state.Attachments.PickAndSavePhotoAsync("vehicle");
        if (saved != null)
        {
            _newPickedFiles.Add(saved);
            _photoPath = saved;
            UpdatePhotoPreview();
        }
    }

    private void OnRemovePhotoClicked(object? sender, EventArgs e)
    {
        _photoPath = string.Empty;
        UpdatePhotoPreview();
    }

    private void UpdatePhotoPreview()
    {
        var has = !string.IsNullOrWhiteSpace(_photoPath) && File.Exists(_photoPath);
        VehiclePhotoPreview.IsVisible = has;
        RemovePhotoBtn.IsVisible = has;
        if (has) VehiclePhotoPreview.Source = ImageSource.FromFile(_photoPath);
    }

    private async void OnLookupVinClicked(object? sender, EventArgs e)
    {
        VinLookupBtn.IsEnabled = false;
        VinStatusLabel.IsVisible = true;
        VinStatusLabel.Text = "Checking VIN online...";
        VinStatusLabel.TextColor = Color.FromArgb("#94A3B8");
        try
        {
            var res = await _state.Online.DecodeVinAsync(VinEntry.Text ?? string.Empty, _state.Settings.EnableOnlineLookups);
            VinStatusLabel.Text = res.Message;
            VinStatusLabel.TextColor = res.Success ? Color.FromArgb("#22C55E") : Color.FromArgb("#F59E0B");
            if (res.Success)
            {
                if (!string.IsNullOrWhiteSpace(res.Make)) MakeEntry.Text = res.Make;
                if (!string.IsNullOrWhiteSpace(res.Model)) ModelEntry.Text = res.Model;
                if (res.Year.HasValue) YearEntry.Text = res.Year.Value.ToString();
                if (res.FuelType.HasValue) FuelPicker.SelectedIndex = (int)res.FuelType.Value;
                if (string.IsNullOrWhiteSpace(NameEntry.Text) && !string.IsNullOrWhiteSpace(res.Model))
                    NameEntry.Text = res.Model;
            }
        }
        finally
        {
            VinLookupBtn.IsEnabled = true;
        }
    }

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        if (_isSaving) return;
        _isSaving = true;
        try
        {
            var name = NameEntry.Text?.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                await DisplayAlertAsync("Missing Name", "Please enter a vehicle nickname.", "OK");
                return;
            }

            int? year = null;
            if (!string.IsNullOrWhiteSpace(YearEntry.Text))
            {
                if (!int.TryParse(YearEntry.Text.Trim(), out var yr) || yr is < 1900 or > 2100)
                {
                    await DisplayAlertAsync("Invalid Year", "Enter a year between 1900 and 2100, or leave blank.", "OK");
                    return;
                }
                year = yr;
            }

            var capRaw = ParseOpt(CapacityEntry.Text);
            var odoRaw = ParseOpt(InitialOdoEntry.Text) ?? 0;
            var cap2Raw = BiFuelSwitch.IsToggled ? ParseOpt(Capacity2Entry.Text) : null;
            if (odoRaw < 0 || capRaw is <= 0 || cap2Raw is <= 0)
            {
                await DisplayAlertAsync("Invalid Value", "Starting odometer cannot be negative and tank capacity must be greater than zero.", "OK");
                return;
            }

            var settings = _state.Settings;
            var v = _editing ?? new Vehicle();
            v.Name = name;
            v.Type = (VehicleType)Math.Max(0, TypePicker.SelectedIndex);
            v.PlateNumber = PlateEntry.Text?.Trim() ?? string.Empty;
            v.Vin = VinEntry.Text?.Trim().ToUpperInvariant() ?? string.Empty;
            v.Make = MakeEntry.Text?.Trim() ?? string.Empty;
            v.Model = ModelEntry.Text?.Trim() ?? string.Empty;
            v.Year = year;
            v.ColorHex = _selectedColor;
            v.PrimaryFuelType = (FuelType)Math.Max(0, FuelPicker.SelectedIndex);
            v.TankCapacityLiters = capRaw.HasValue ? UnitConverter.ToLiters(capRaw.Value, settings.VolumeUnit) : null;
            v.InitialOdometerKm = UnitConverter.ToKm(odoRaw, settings.DistanceUnit);
            v.IsBiFuel = BiFuelSwitch.IsToggled;
            v.SecondaryFuelType = v.IsBiFuel ? (FuelType)Math.Max(0, Fuel2Picker.SelectedIndex) : null;
            v.SecondaryTankCapacityLiters = cap2Raw.HasValue ? UnitConverter.ToLiters(cap2Raw.Value, settings.VolumeUnit) : null;
            v.PhotoPath = _photoPath;
            v.Notes = NotesEditor.Text?.Trim() ?? string.Empty;

            await _state.Database.SaveVehicleAsync(v);

            if (!string.IsNullOrWhiteSpace(_originalPhotoPath) && _originalPhotoPath != _photoPath)
                _state.Attachments.TryDelete(_originalPhotoPath);
            foreach (var f in _newPickedFiles.Where(f => f != _photoPath))
                _state.Attachments.TryDelete(f);
            _originalPhotoPath = _photoPath;
            _newPickedFiles.Clear();

            if (_editing == null)
            {
                _state.SetActiveVehicle(v);
                _state.NotifyDataChanged(dataMutated: true);
            }
            else
            {
                _state.NotifyDataChanged();
            }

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
        var all = await _state.Database.GetVehiclesAsync();
        if (all.Count <= 1)
        {
            await DisplayAlertAsync("Cannot Delete", "You must keep at least one vehicle.", "OK");
            return;
        }
        var confirm = await DisplayAlertAsync("Delete Vehicle", $"Delete '{_editing.Name}' and ALL its fuel, service, vault documents, and reminder records?", "Delete", "Cancel");
        if (!confirm) return;

        foreach (var f in _newPickedFiles) _state.Attachments.TryDelete(f);
        _newPickedFiles.Clear();
        await _state.Database.DeleteVehicleAsync(_editing.Id, _state.Attachments.TryDeleteAnyManaged);
        await _state.EnsureActiveVehicleAsync();
        _state.NotifyDataChanged();
        await Shell.Current.GoToAsync("..");
    }

    private static double? ParseOpt(string? text) => NumberParser.ParseFlexibleDouble(text);
}
