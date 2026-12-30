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
    private string _btAddress = string.Empty;
    private string _btName = string.Empty;
    private readonly List<string> _newPickedFiles = [];
    private bool _loaded;
    private bool _isSaving;
    private int _suppressDepth;
    private bool _isLoadingVariants;
    private (string? Brand, string? Model, bool ForceRefresh)? _pendingCatalogLoad;
    private string? _lastSelectedBrand;
    private string? _lastSelectedModel;
    private string _lastFuelFilter = AllFuelsOption;
    private string? _loadedCatalogKey;
    private bool _userChangedFuelFilter;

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
            _btAddress = _editing.BluetoothDeviceAddress;
            _btName = _editing.BluetoothDeviceName;
            AutoRecordBtSwitch.IsToggled = _editing.AutoRecordOnBluetooth;
            BtDeviceNameEntry.Text = _btName;
            AutoStopMinEntry.Text = (_editing.AutoStopStandstillMinutes > 0 ? _editing.AutoStopStandstillMinutes : 15).ToString();
            UpdatePhotoPreview();
            NotesEditor.Text = _editing.Notes;

            SelectMakeAndModel(_editing.Make, _editing.Model);
        }
        else
        {
            Title = "Add Vehicle";
        }
    }

    private void WithSuppressedPickers(Action action)
    {
        _suppressDepth++;
        try
        {
            action();
        }
        finally
        {
            _suppressDepth--;
        }
    }

    private static bool SameStringList(IList<string>? existing, List<string> target)
    {
        if (existing == null || existing.Count != target.Count) return false;
        for (int i = 0; i < target.Count; i++)
        {
            if (!string.Equals(existing[i], target[i], StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    private static int FindIndexIgnoreCase(IList<string> list, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return -1;
        for (int i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i], value, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }

    private List<string> BuildBrandList()
    {
        var brands = new List<string>(IndianCarCatalogService.PopularBrandsOrdered);
        if (_catalog != null)
        {
            foreach (var b in _catalog.Models.Select(m => m.Brand).Distinct(StringComparer.OrdinalIgnoreCase))
                if (!brands.Contains(b, StringComparer.OrdinalIgnoreCase))
                    brands.Add(b);
        }
        brands.Add(CustomOption);
        return brands;
    }

    private List<string> BuildModelsForBrand(string? brand)
    {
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
        return models;
    }

    private void PopulateMakes()
    {
        WithSuppressedPickers(() =>
        {
            var brands = BuildBrandList();
            if (!SameStringList(MakePicker.ItemsSource as IList<string>, brands))
                MakePicker.ItemsSource = brands;
        });
    }

    private void PopulateModelsForBrand(string? brand)
    {
        WithSuppressedPickers(() =>
        {
            var models = BuildModelsForBrand(brand);
            if (!SameStringList(ModelPicker.ItemsSource as IList<string>, models))
                ModelPicker.ItemsSource = models;
            ModelPicker.SelectedIndex = -1;
            _lastSelectedModel = null;
            _loadedCatalogKey = null;
            _currentVariants = [];
            var singleFuel = new List<string> { AllFuelsOption };
            if (!SameStringList(FuelFilterPicker.ItemsSource as IList<string>, singleFuel))
                FuelFilterPicker.ItemsSource = singleFuel;
            FuelFilterPicker.SelectedIndex = 0;
            _lastFuelFilter = AllFuelsOption;
            VariantPicker.ItemsSource = null;
            _selectedCatalogModel = null;
            VariantPreviewCard.IsVisible = false;
        });
    }

    private void SelectMakeAndModel(string make, string model)
    {
        if (string.IsNullOrWhiteSpace(make))
        {
            UpdateCustomFallbackVisibility();
            return;
        }

        WithSuppressedPickers(() =>
        {
            var brands = MakePicker.ItemsSource as IList<string> ?? [];
            var mIdx = FindIndexIgnoreCase(brands, make);

            if (mIdx >= 0)
            {
                MakePicker.SelectedIndex = mIdx;
                _lastSelectedBrand = brands[mIdx];
                PopulateModelsForBrand(brands[mIdx]);
            }
            else
            {
                var customIdx = FindIndexIgnoreCase(brands, CustomOption);
                if (customIdx >= 0) MakePicker.SelectedIndex = customIdx;
                _lastSelectedBrand = CustomOption;
                MakeCustomEntry.Text = make;
                PopulateModelsForBrand(CustomOption);
            }

            var models = ModelPicker.ItemsSource as IList<string> ?? [];
            if (!string.IsNullOrWhiteSpace(model))
            {
                var modIdx = FindIndexIgnoreCase(models, model);
                if (modIdx >= 0)
                {
                    ModelPicker.SelectedIndex = modIdx;
                    _lastSelectedModel = models[modIdx];
                }
                else
                {
                    var customModIdx = FindIndexIgnoreCase(models, CustomOption);
                    if (customModIdx >= 0) ModelPicker.SelectedIndex = customModIdx;
                    _lastSelectedModel = CustomOption;
                    ModelCustomEntry.Text = model;
                }
            }
        });
        UpdateCustomFallbackVisibility();
    }

    private void SyncMakeModelListsIfChanged(string? targetBrand, string? targetModel, List<string> brands, List<string> models)
    {
        if (!string.Equals(_lastSelectedBrand, targetBrand, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(_lastSelectedModel, targetModel, StringComparison.OrdinalIgnoreCase))
            return;

        WithSuppressedPickers(() =>
        {
            if (!SameStringList(MakePicker.ItemsSource as IList<string>, brands))
            {
                MakePicker.ItemsSource = brands;
                var bIdx = FindIndexIgnoreCase(brands, targetBrand);
                if (bIdx >= 0) MakePicker.SelectedIndex = bIdx;
            }

            if (!string.IsNullOrWhiteSpace(targetBrand) && targetBrand != CustomOption &&
                !SameStringList(ModelPicker.ItemsSource as IList<string>, models))
            {
                ModelPicker.ItemsSource = models;
                var modIdx = FindIndexIgnoreCase(models, targetModel);
                if (modIdx >= 0)
                    ModelPicker.SelectedIndex = modIdx;
                else
                    ModelPicker.SelectedIndex = -1;
            }
        });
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
        if (_suppressDepth > 0 || MakePicker.SelectedIndex < 0) return;
        var brand = MakePicker.SelectedItem?.ToString();
        if (string.IsNullOrWhiteSpace(brand)) return;
        if (string.Equals(brand, _lastSelectedBrand, StringComparison.OrdinalIgnoreCase)) return;

        _lastSelectedBrand = brand;
        _userChangedFuelFilter = false;
        PopulateModelsForBrand(brand);
        UpdateCustomFallbackVisibility();
    }

    private async void OnModelSelected(object? sender, EventArgs e)
    {
        if (_suppressDepth > 0 || ModelPicker.SelectedIndex < 0) return;

        var brand = MakePicker.SelectedItem?.ToString();
        var model = ModelPicker.SelectedItem?.ToString();
        if (string.Equals(brand, _lastSelectedBrand, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(model, _lastSelectedModel, StringComparison.OrdinalIgnoreCase))
            return;

        _lastSelectedModel = model;
        UpdateCustomFallbackVisibility();

        if (string.IsNullOrWhiteSpace(brand) || brand == CustomOption ||
            string.IsNullOrWhiteSpace(model) || model == CustomOption)
        {
            _loadedCatalogKey = null;
            _currentVariants = [];
            WithSuppressedPickers(() => VariantPicker.ItemsSource = null);
            _selectedCatalogModel = null;
            VariantPreviewCard.IsVisible = false;
            return;
        }

        try
        {
            await LoadVariantsForSelectionAsync(brand, model, forceRefresh: false);
        }
        catch (Exception ex)
        {
            CatalogStatusLabel.Text = $"Could not load variants: {ex.Message}";
        }
    }

    private async void OnFetchSpecsClicked(object? sender, EventArgs e)
    {
        try
        {
            var brand = MakePicker.SelectedItem?.ToString();
            var model = ModelPicker.SelectedItem?.ToString();
            await LoadVariantsForSelectionAsync(brand, model, forceRefresh: true);
        }
        catch (Exception ex)
        {
            CatalogStatusLabel.Text = $"Could not fetch specs: {ex.Message}";
        }
    }

    private async Task LoadVariantsForSelectionAsync(string? brand, string? model, bool forceRefresh)
    {
        if (_isLoadingVariants)
        {
            _pendingCatalogLoad = (brand, model, forceRefresh);
            return;
        }

        var initialKey = BuildCatalogKey(brand, model);
        if (!forceRefresh && _catalog != null && initialKey != null &&
            string.Equals(initialKey, _loadedCatalogKey, StringComparison.OrdinalIgnoreCase))
            return;

        _isLoadingVariants = true;
        FetchSpecsBtn.IsEnabled = false;
        FetchSpecsBtn.Text = "Loading…";

        try
        {
            var next = (Brand: brand, Model: model, ForceRefresh: forceRefresh);
            while (true)
            {
                _pendingCatalogLoad = null;
                var reqBrand = next.Brand;
                var reqModel = next.Model;
                var reqForce = next.ForceRefresh;

                CatalogStatusLabel.Text = "Fetching latest Indian car specs…";

                var (dataset, status, _) = await _catalogClient.LoadOrFetchAsync(reqForce);
                _catalog = dataset;
                CatalogStatusLabel.Text = status;

                if (_catalog != null)
                {
                    var brands = BuildBrandList();
                    var models = BuildModelsForBrand(reqBrand);
                    var needBrands = !SameStringList(MakePicker.ItemsSource as IList<string>, brands);
                    var needModels = !string.IsNullOrWhiteSpace(reqBrand) && reqBrand != CustomOption &&
                                     !SameStringList(ModelPicker.ItemsSource as IList<string>, models);
                    if (needBrands || needModels)
                    {
                        var capturedBrand = reqBrand;
                        var capturedModel = reqModel;
                        MainThread.BeginInvokeOnMainThread(() =>
                            SyncMakeModelListsIfChanged(capturedBrand, capturedModel, brands, models));
                    }
                }

                // If user changed selection while loading, skip applying stale variants and process latest.
                if (_pendingCatalogLoad is { } queued)
                {
                    next = queued;
                    continue;
                }

                var reqKey = BuildCatalogKey(reqBrand, reqModel);
                if (_catalog == null || reqKey == null)
                {
                    _loadedCatalogKey = null;
                    _currentVariants = [];
                    _selectedCatalogModel = null;
                    WithSuppressedPickers(() => VariantPicker.ItemsSource = null);
                    VariantPreviewCard.IsVisible = false;
                    break;
                }

                _selectedCatalogModel = _catalog.Models.FirstOrDefault(m =>
                    string.Equals(m.Brand, reqBrand, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(m.Name, reqModel, StringComparison.OrdinalIgnoreCase));

                if (_selectedCatalogModel == null || _selectedCatalogModel.Variants.Count == 0)
                {
                    _loadedCatalogKey = reqKey;
                    _currentVariants = [];
                    var singleFuel = new List<string> { AllFuelsOption };
                    WithSuppressedPickers(() =>
                    {
                        if (!SameStringList(FuelFilterPicker.ItemsSource as IList<string>, singleFuel))
                            FuelFilterPicker.ItemsSource = singleFuel;
                        FuelFilterPicker.SelectedIndex = 0;
                        _lastFuelFilter = AllFuelsOption;
                        VariantPicker.ItemsSource = null;
                    });
                    VariantPreviewCard.IsVisible = false;
                    CatalogStatusLabel.Text = $"No variants listed for {reqBrand} {reqModel}. You can type Variant & Transmission below.";
                    break;
                }

                var availableFuels = IndianCarCatalogService.GetAvailableFuels(_selectedCatalogModel);
                var fuelOptions = new List<string> { AllFuelsOption };
                fuelOptions.AddRange(availableFuels);

                string preferredFuel = AllFuelsOption;
                if (_userChangedFuelFilter &&
                    availableFuels.Any(f => string.Equals(f, _lastFuelFilter, StringComparison.OrdinalIgnoreCase)))
                {
                    preferredFuel = availableFuels.First(f => string.Equals(f, _lastFuelFilter, StringComparison.OrdinalIgnoreCase));
                }
                else if (_editing != null)
                {
                    var editFuelName = _editing.PrimaryFuelType.ToString();
                    var match = availableFuels.FirstOrDefault(f => string.Equals(f, editFuelName, StringComparison.OrdinalIgnoreCase));
                    if (match != null) preferredFuel = match;
                }

                var fuelIdx = Math.Max(0, FindIndexIgnoreCase(fuelOptions, preferredFuel));
                preferredFuel = fuelOptions[fuelIdx];

                WithSuppressedPickers(() =>
                {
                    if (!SameStringList(FuelFilterPicker.ItemsSource as IList<string>, fuelOptions))
                        FuelFilterPicker.ItemsSource = fuelOptions;
                    FuelFilterPicker.SelectedIndex = fuelIdx;
                    _lastFuelFilter = preferredFuel;
                });

                _loadedCatalogKey = reqKey;
                ApplyFuelFilterAndPopulateVariants(preferredFuel);

                if (_pendingCatalogLoad is { } nextAfter)
                {
                    next = nextAfter;
                    continue;
                }
                break;
            }
        }
        catch (Exception ex)
        {
            CatalogStatusLabel.Text = $"Could not load specs: {ex.Message}";
        }
        finally
        {
            _isLoadingVariants = false;
            FetchSpecsBtn.Text = "Fetch Specs";
            FetchSpecsBtn.IsEnabled = true;
        }
    }

    private static string? BuildCatalogKey(string? brand, string? model)
    {
        if (string.IsNullOrWhiteSpace(brand) || brand == CustomOption ||
            string.IsNullOrWhiteSpace(model) || model == CustomOption)
            return null;
        return $"{brand.Trim()}|{model.Trim()}";
    }

    private void OnFuelFilterSelected(object? sender, EventArgs e)
    {
        if (_suppressDepth > 0 || FuelFilterPicker.SelectedIndex < 0) return;
        var fuel = FuelFilterPicker.SelectedItem?.ToString() ?? AllFuelsOption;
        if (string.Equals(fuel, _lastFuelFilter, StringComparison.OrdinalIgnoreCase)) return;

        _lastFuelFilter = fuel;
        _userChangedFuelFilter = true;
        ApplyFuelFilterAndPopulateVariants(fuel);
    }

    private void ApplyFuelFilterAndPopulateVariants(string fuelFilter)
    {
        if (_selectedCatalogModel == null)
        {
            _currentVariants = [];
            WithSuppressedPickers(() => VariantPicker.ItemsSource = null);
            return;
        }

        _currentVariants = IndianCarCatalogService.FilterVariantsByFuel(_selectedCatalogModel, fuelFilter);
        WithSuppressedPickers(() =>
        {
            VariantPicker.ItemsSource = _currentVariants.Select(v => v.DisplayLabel).ToList();
            VariantPicker.SelectedIndex = -1;
        });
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
        if (_suppressDepth > 0 || _selectedCatalogModel == null) return;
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

    private async void OnPickBluetoothClicked(object? sender, EventArgs e)
    {
        var perm = await Permissions.RequestAsync<Permissions.Bluetooth>();
        if (perm != PermissionStatus.Granted)
        {
            await DisplayAlertAsync("Bluetooth Permission", "Allow Nearby Devices / Bluetooth permission to pick your vehicle's audio or headset.", "OK");
            return;
        }
#if ANDROID
        var devices = Platforms.Android.BluetoothDeviceHelper.GetPairedDevices(Platform.AppContext);
        if (devices.Count == 0)
        {
            await DisplayAlertAsync("No Paired Devices", "Pair your car stereo or helmet headset in Android Bluetooth Settings first.", "OK");
            return;
        }
        var labels = devices.Select(d => $"{d.Name} ({d.Address})").Append("Clear Device").ToArray();
        var picked = await DisplayActionSheetAsync("Choose Vehicle Bluetooth", "Cancel", null, labels);
        if (string.IsNullOrWhiteSpace(picked) || picked == "Cancel") return;
        if (picked == "Clear Device")
        {
            _btAddress = string.Empty;
            _btName = string.Empty;
            BtDeviceNameEntry.Text = string.Empty;
            AutoRecordBtSwitch.IsToggled = false;
            return;
        }
        var idx = Array.IndexOf(labels, picked);
        if (idx >= 0 && idx < devices.Count)
        {
            _btAddress = devices[idx].Address;
            _btName = devices[idx].Name;
            BtDeviceNameEntry.Text = _btName;
            AutoRecordBtSwitch.IsToggled = true;
        }
#endif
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
            v.BluetoothDeviceAddress = _btAddress;
            v.BluetoothDeviceName = _btName;
            v.AutoRecordOnBluetooth = AutoRecordBtSwitch.IsToggled && !string.IsNullOrWhiteSpace(_btAddress);
            v.AutoStopStandstillMinutes = int.TryParse(AutoStopMinEntry.Text?.Trim(), out var sm) ? Math.Clamp(sm, 2, 120) : 15;
            v.Notes = NotesEditor.Text?.Trim() ?? string.Empty;

            await _state.Database.SaveVehicleAsync(v);
            await _state.SyncBluetoothWatchListAsync();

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

#if ANDROID
            if (v.AutoRecordOnBluetooth && !string.IsNullOrWhiteSpace(v.BluetoothDeviceAddress))
            {
                var bgLocOk = Platforms.Android.TripRecordingService.HasBackgroundLocationPermission(Platform.AppContext);
                var batOk = Platforms.Android.TripRecordingService.IsBatteryUnrestricted(Platform.AppContext);
                var cdmOk = Platforms.Android.CompanionDeviceHelper.IsAddressAssociated(Platform.AppContext, v.BluetoothDeviceAddress);
                if (!bgLocOk || !batOk || !cdmOk)
                {
                    var setup = await DisplayAlertAsync(
                        "Enable Background Auto-Start",
                        $"To start recording automatically whenever {v.Name} connects—even with Car Pulse closed—finish the quick background checklist in Trip Settings.",
                        "Open Checklist",
                        "Later");
                    if (setup)
                    {
                        await Shell.Current.GoToAsync($"../{nameof(TripSettingsPage)}");
                        return;
                    }
                }
            }
#endif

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
