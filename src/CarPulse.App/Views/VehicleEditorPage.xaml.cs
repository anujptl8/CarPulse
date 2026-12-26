using System.Globalization;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

[QueryProperty(nameof(VehicleId), "id")]
public partial class VehicleEditorPage : ContentPage
{
    private const string CustomOption = "Other / Custom";
    private const string AllFuelsOption = "All Fuels";

    private readonly AppStateService _state;
    private readonly CarCatalogClient _catalogClient;
    private Vehicle? _editing;
    private CatalogDataset? _catalog;
    private CatalogModel? _selectedCatalogModel;
    private List<CatalogVariant> _currentVariants = [];
    private string _selectedColor = "#0D9488";
    private string _photoPath = string.Empty;
    private string _originalPhotoPath = string.Empty;
    private readonly List<string> _newPickedFiles = [];
    private bool _loaded;
    private bool _isSaving;
    private bool _suppressPickers;

    private static readonly string[] Palette = ["#0D9488", "#0284C7", "#6366F1", "#E11D48", "#D97706", "#16A34A", "#64748B"];

    public string VehicleId { get; set; } = string.Empty;

    public VehicleEditorPage(AppStateService state, CarCatalogClient catalogClient)
    {
        InitializeComponent();
        _state = state;
        _catalogClient = catalogClient;
        TypePicker.SelectedIndex = 0;
        FuelPicker.SelectedIndex = 0;
        Fuel2Picker.SelectedIndex = 2;
        BuildSwatches();
        PopulateMakes();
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
            VariantEntry.Text = _editing.Variant;
            TransmissionEntry.Text = _editing.Transmission;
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

            SelectMakeAndModel(_editing.Make, _editing.Model);
        }
        else
        {
            Title = "Add Vehicle";
        }
    }

    private void PopulateMakes()
    {
        _suppressPickers = true;
        var brands = new List<string>(IndianCarCatalogService.PopularBrandsOrdered);
        if (_catalog != null)
        {
            foreach (var b in _catalog.Models.Select(m => m.Brand).Distinct(StringComparer.OrdinalIgnoreCase))
                if (!brands.Contains(b, StringComparer.OrdinalIgnoreCase))
                    brands.Add(b);
        }
        brands.Add(CustomOption);
        MakePicker.ItemsSource = brands;
        _suppressPickers = false;
    }

    private void PopulateModelsForBrand(string? brand)
    {
        _suppressPickers = true;
        var models = new List<string>();
        if (!string.IsNullOrWhiteSpace(brand) && brand != CustomOption)
        {
            if (_catalog != null)
            {
                models.AddRange(_catalog.Models
                    .Where(m => string.Equals(m.Brand, brand, StringComparison.OrdinalIgnoreCase))
                    .Select(m => m.Name)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(n => n, StringComparer.OrdinalIgnoreCase));
            }

            if (models.Count == 0 && IndianCarCatalogService.DefaultModelsByBrand.TryGetValue(brand, out var fallback))
                models.AddRange(fallback);
        }

        models.Add(CustomOption);
        ModelPicker.ItemsSource = models;
        ModelPicker.SelectedIndex = -1;
        _currentVariants = [];
        FuelFilterPicker.ItemsSource = new List<string> { AllFuelsOption };
        FuelFilterPicker.SelectedIndex = 0;
        VariantPicker.ItemsSource = null;
        _selectedCatalogModel = null;
        VariantPreviewCard.IsVisible = false;
        _suppressPickers = false;
    }

    private void SelectMakeAndModel(string make, string model)
    {
        if (string.IsNullOrWhiteSpace(make))
        {
            UpdateCustomFallbackVisibility();
            return;
        }

        _suppressPickers = true;
        var brands = MakePicker.ItemsSource as IList<string> ?? [];
        var mIdx = -1;
        for (int i = 0; i < brands.Count; i++)
        {
            if (string.Equals(brands[i], make, StringComparison.OrdinalIgnoreCase)) { mIdx = i; break; }
        }

        if (mIdx >= 0)
        {
            MakePicker.SelectedIndex = mIdx;
            _suppressPickers = false;
            PopulateModelsForBrand(brands[mIdx]);
            _suppressPickers = true;
        }
        else
        {
            MakePicker.SelectedItem = CustomOption;
            MakeCustomEntry.Text = make;
        }

        var models = ModelPicker.ItemsSource as IList<string> ?? [];
        if (!string.IsNullOrWhiteSpace(model))
        {
            var modIdx = -1;
            for (int i = 0; i < models.Count; i++)
            {
                if (string.Equals(models[i], model, StringComparison.OrdinalIgnoreCase)) { modIdx = i; break; }
            }
            if (modIdx >= 0)
                ModelPicker.SelectedIndex = modIdx;
            else
            {
                ModelPicker.SelectedItem = CustomOption;
                ModelCustomEntry.Text = model;
            }
        }
        _suppressPickers = false;
        UpdateCustomFallbackVisibility();
    }

    private void UpdateCustomFallbackVisibility()
    {
        var customMake = MakePicker.SelectedItem?.ToString() == CustomOption;
        var customModel = ModelPicker.SelectedItem?.ToString() == CustomOption;
        CustomMakeBox.IsVisible = customMake;
        CustomModelBox.IsVisible = customModel;
        CustomMakeModelGrid.IsVisible = customMake || customModel;
    }

    private void OnMakeSelected(object? sender, EventArgs e)
    {
        if (_suppressPickers) return;
        var brand = MakePicker.SelectedItem?.ToString();
        PopulateModelsForBrand(brand);
        UpdateCustomFallbackVisibility();
    }

    private async void OnModelSelected(object? sender, EventArgs e)
    {
        if (_suppressPickers) return;
        UpdateCustomFallbackVisibility();

        var brand = MakePicker.SelectedItem?.ToString();
        var model = ModelPicker.SelectedItem?.ToString();
        if (string.IsNullOrWhiteSpace(brand) || brand == CustomOption ||
            string.IsNullOrWhiteSpace(model) || model == CustomOption)
        {
            _currentVariants = [];
            VariantPicker.ItemsSource = null;
            _selectedCatalogModel = null;
            VariantPreviewCard.IsVisible = false;
            return;
        }

        await LoadVariantsForSelectionAsync(brand, model, forceRefresh: false);
    }

    private async void OnFetchSpecsClicked(object? sender, EventArgs e)
    {
        var brand = MakePicker.SelectedItem?.ToString();
        var model = ModelPicker.SelectedItem?.ToString();
        await LoadVariantsForSelectionAsync(brand, model, forceRefresh: true);
    }

    private async Task LoadVariantsForSelectionAsync(string? brand, string? model, bool forceRefresh)
    {
        FetchSpecsBtn.IsEnabled = false;
        FetchSpecsBtn.Text = "Loading…";
        CatalogStatusLabel.Text = "Fetching latest Indian car specs…";

        try
        {
            var (dataset, status, _) = await _catalogClient.LoadOrFetchAsync(forceRefresh);
            _catalog = dataset;
            CatalogStatusLabel.Text = status;

            if (_catalog != null)
            {
                var prevMake = brand;
                var prevModel = model;
                PopulateMakes();
                if (!string.IsNullOrWhiteSpace(prevMake) && prevMake != CustomOption)
                {
                    SelectMakeAndModel(prevMake, prevModel ?? string.Empty);
                }
            }

            if (_catalog == null || string.IsNullOrWhiteSpace(brand) || brand == CustomOption ||
                string.IsNullOrWhiteSpace(model) || model == CustomOption)
            {
                VariantPicker.ItemsSource = null;
                VariantPreviewCard.IsVisible = false;
                return;
            }

            _selectedCatalogModel = _catalog.Models.FirstOrDefault(m =>
                string.Equals(m.Brand, brand, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(m.Name, model, StringComparison.OrdinalIgnoreCase));

            if (_selectedCatalogModel == null || _selectedCatalogModel.Variants.Count == 0)
            {
                _currentVariants = [];
                _suppressPickers = true;
                FuelFilterPicker.ItemsSource = new List<string> { AllFuelsOption };
                FuelFilterPicker.SelectedIndex = 0;
                VariantPicker.ItemsSource = null;
                _suppressPickers = false;
                VariantPreviewCard.IsVisible = false;
                CatalogStatusLabel.Text = $"No variants listed for {brand} {model}. You can type Variant & Transmission below.";
                return;
            }

            var availableFuels = IndianCarCatalogService.GetAvailableFuels(_selectedCatalogModel);
            var fuelOptions = new List<string> { AllFuelsOption };
            fuelOptions.AddRange(availableFuels);

            string preferredFuel = AllFuelsOption;
            if (_editing != null)
            {
                var editFuelName = _editing.PrimaryFuelType.ToString();
                var match = availableFuels.FirstOrDefault(f => string.Equals(f, editFuelName, StringComparison.OrdinalIgnoreCase));
                if (match != null) preferredFuel = match;
            }
            else if (FuelFilterPicker.SelectedItem is string existingPick &&
                     availableFuels.Any(f => string.Equals(f, existingPick, StringComparison.OrdinalIgnoreCase)))
            {
                preferredFuel = existingPick;
            }

            _suppressPickers = true;
            FuelFilterPicker.ItemsSource = fuelOptions;
            FuelFilterPicker.SelectedItem = preferredFuel;
            _suppressPickers = false;

            ApplyFuelFilterAndPopulateVariants(preferredFuel);
        }
        finally
        {
            FetchSpecsBtn.Text = "Fetch Specs";
            FetchSpecsBtn.IsEnabled = true;
        }
    }

    private void OnFuelFilterSelected(object? sender, EventArgs e)
    {
        if (_suppressPickers) return;
        var fuel = FuelFilterPicker.SelectedItem?.ToString() ?? AllFuelsOption;
        ApplyFuelFilterAndPopulateVariants(fuel);
    }

    private void ApplyFuelFilterAndPopulateVariants(string fuelFilter)
    {
        if (_selectedCatalogModel == null)
        {
            _currentVariants = [];
            VariantPicker.ItemsSource = null;
            return;
        }

        _currentVariants = IndianCarCatalogService.FilterVariantsByFuel(_selectedCatalogModel, fuelFilter);
        _suppressPickers = true;
        VariantPicker.ItemsSource = _currentVariants.Select(v => v.DisplayLabel).ToList();
        VariantPicker.SelectedIndex = -1;
        _suppressPickers = false;
        VariantPreviewCard.IsVisible = false;

        var fuelText = string.Equals(fuelFilter, AllFuelsOption, StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : $" {fuelFilter}";
        var credit = _catalog?.Attribution ?? IndianCarCatalogService.AttributionCredit;
        CatalogStatusLabel.Text = _currentVariants.Count > 0
            ? $"Showing {_currentVariants.Count}{fuelText} variants · {credit}"
            : $"No{fuelText} variants found for {_selectedCatalogModel.Name}. Try All Fuels or type manually.";
    }

    private void OnVariantSelected(object? sender, EventArgs e)
    {
        if (_suppressPickers || _selectedCatalogModel == null) return;
        var idx = VariantPicker.SelectedIndex;
        if (idx < 0 || idx >= _currentVariants.Count) return;

        var variant = _currentVariants[idx];
        var model = _selectedCatalogModel;
        var settings = _state.Settings;

        VariantEntry.Text = variant.TrimName;
        TransmissionEntry.Text = variant.Transmission;

        if (string.IsNullOrWhiteSpace(NameEntry.Text))
            NameEntry.Text = $"{model.Name} {variant.TrimName}".Trim();

        TypePicker.SelectedIndex = (int)IndianCarCatalogService.MapVehicleType(model.BodyStyle, model.BodyType);

        if (IndianCarCatalogService.IsLikelyFactoryBiFuelCng(variant.Fuel))
        {
            FuelPicker.SelectedIndex = (int)FuelType.Petrol;
            BiFuelSwitch.IsToggled = true;
            SecondaryTankGrid.IsVisible = true;
            Fuel2Picker.SelectedIndex = (int)FuelType.Cng;
        }
        else
        {
            FuelPicker.SelectedIndex = (int)IndianCarCatalogService.MapFuelType(variant.Fuel);
            BiFuelSwitch.IsToggled = false;
            SecondaryTankGrid.IsVisible = false;
        }

        var tankL = variant.TankCapacityOverrideL ?? model.FuelTankL;
        if (tankL is > 0 && !string.Equals(variant.NormalizedFuelLabel, "Electric", StringComparison.OrdinalIgnoreCase))
        {
            CapacityEntry.Text = UnitConverter.FromLiters(tankL.Value, settings.VolumeUnit)
                .ToString("0.#", CultureInfo.InvariantCulture);
        }

        var summary = IndianCarCatalogService.BuildSpecsSummary(model, variant);
        VariantPreviewLabel.Text = summary;
        VariantPreviewCard.IsVisible = !string.IsNullOrWhiteSpace(summary);

        if (string.IsNullOrWhiteSpace(NotesEditor.Text) && !string.IsNullOrWhiteSpace(summary))
            NotesEditor.Text = summary;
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

            var selectedMake = MakePicker.SelectedItem?.ToString();
            var make = selectedMake == CustomOption ? (MakeCustomEntry.Text?.Trim() ?? string.Empty) : (selectedMake ?? string.Empty);

            var selectedModel = ModelPicker.SelectedItem?.ToString();
            var model = selectedModel == CustomOption ? (ModelCustomEntry.Text?.Trim() ?? string.Empty) : (selectedModel ?? string.Empty);

            var settings = _state.Settings;
            var v = _editing ?? new Vehicle();
            v.Name = name;
            v.Type = (VehicleType)Math.Max(0, TypePicker.SelectedIndex);
            v.PlateNumber = PlateEntry.Text?.Trim() ?? string.Empty;
            v.Vin = VinEntry.Text?.Trim().ToUpperInvariant() ?? string.Empty;
            v.Make = make;
            v.Model = model;
            v.Variant = VariantEntry.Text?.Trim() ?? string.Empty;
            v.Transmission = TransmissionEntry.Text?.Trim() ?? string.Empty;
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
        var confirm = await DisplayAlertAsync("Delete Vehicle", $"Delete '{_editing.Name}' and ALL its fuel, service, vault documents, planner tasks, checklists, and reminder records?", "Delete", "Cancel");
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
