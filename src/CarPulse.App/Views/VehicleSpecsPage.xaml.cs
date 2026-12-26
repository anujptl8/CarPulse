using System.Globalization;
using CarPulse.App.Controls;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;
using Microsoft.Maui.Controls.Shapes;

namespace CarPulse.App.Views;

public partial class VehicleSpecsPage : ContentPage
{
    private static readonly HttpClient ManualsHttp = new() { Timeout = TimeSpan.FromSeconds(15) };

    private readonly AppStateService _state;
    private readonly CarCatalogClient _catalogClient;
    private Vehicle? _vehicle;

    static VehicleSpecsPage()
    {
        ManualsHttp.DefaultRequestHeaders.UserAgent.ParseAdd("CarPulse-App");
    }

    public VehicleSpecsPage(AppStateService state, CarCatalogClient catalogClient)
    {
        InitializeComponent();
        _state = state;
        _catalogClient = catalogClient;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _vehicle = await _state.EnsureActiveVehicleAsync();
        VehicleTitleLabel.Text = $"{_vehicle.Name} · Glovebox Specs";
        var s = await _state.Database.GetSpecsAsync(_vehicle.Id);

        OilGradeEntry.Text = s.EngineOilGrade;
        OilCapEntry.Text = s.OilCapacity;
        CoolantEntry.Text = s.CoolantSpec;
        BrakeFluidEntry.Text = s.BrakeFluidSpec;
        GearOilEntry.Text = s.GearboxOilSpec;
        BatteryEntry.Text = s.BatterySpec;
        TyreSizeEntry.Text = s.TyreSize;
        FrontPsiEntry.Text = s.RecommendedFrontPsi?.ToString("0.#", CultureInfo.InvariantCulture) ?? "";
        RearPsiEntry.Text = s.RecommendedRearPsi?.ToString("0.#", CultureInfo.InvariantCulture) ?? "";
        SparePsiEntry.Text = s.RecommendedSparePsi?.ToString("0.#", CultureInfo.InvariantCulture) ?? "";
        WipersEntry.Text = s.WiperSizes;
        BulbsEntry.Text = s.BulbTypes;
        AdvisorNameEntry.Text = s.ServiceAdvisorName;
        AdvisorPhoneEntry.Text = s.ServiceAdvisorPhone;
        RsaPhoneEntry.Text = s.RoadsideAssistancePhone;
        InsPolicyEntry.Text = s.InsurancePolicyNumber;
        InsHelpEntry.Text = s.InsuranceHelpline;
        NotesEntry.Text = s.Notes;

        UpdateManualsCardHeader();
        await MotionHelper.AnimateEntranceAsync(RootStack);
    }

    private void UpdateManualsCardHeader()
    {
        if (_vehicle == null) return;
        var label = VehicleManualService.BuildVehicleQueryLabel(_vehicle);
        ManualsSubtitleLabel.Text = $"Manuals & guides for {label}. Links open in your browser.";

        var portal = VehicleManualService.GetOfficialPortalUrl(_vehicle.Make);
        OfficialPortalBtn.IsVisible = !string.IsNullOrWhiteSpace(portal);
        if (!string.IsNullOrWhiteSpace(portal))
            OfficialPortalBtn.Text = $"Open {_vehicle.Make} Official Manuals";
    }

    private async void OnFetchSpecsOnlineClicked(object? sender, EventArgs e)
    {
        if (_vehicle == null || !FetchSpecsOnlineBtn.IsEnabled) return;

        if (string.IsNullOrWhiteSpace(_vehicle.Make) || string.IsNullOrWhiteSpace(_vehicle.Model))
        {
            await DisplayAlertAsync(
                "Make & Model Missing",
                "Set your vehicle's Make and Model in My Garage → Edit first so Car Pulse knows which specs to fetch.",
                "OK");
            return;
        }

        FetchSpecsOnlineBtn.IsEnabled = false;
        FetchSpecsOnlineBtn.Text = "Fetching…";
        FetchStatusLabel.IsVisible = true;
        FetchStatusLabel.Text = $"Looking up specs for {_vehicle.Make} {_vehicle.Model}…";

        try
        {
            var (dataset, status, _) = await _catalogClient.LoadOrFetchAsync();
            if (dataset == null || dataset.Models.Count == 0)
            {
                FetchStatusLabel.Text = status;
                return;
            }

            var (model, inferredTrim) = IndianCarCatalogService.ResolveCatalogModel(dataset, _vehicle.Make, _vehicle.Model);

            if (model == null || model.Variants.Count == 0)
            {
                FetchStatusLabel.Text = $"No catalog specs found for {_vehicle.Make} {_vehicle.Model}. Enter them manually or check the manual links below.";
                return;
            }

            var fuelName = _vehicle.PrimaryFuelType.ToString();
            var candidates = IndianCarCatalogService.FilterVariantsByFuel(model, fuelName);
            if (candidates.Count == 0) candidates = model.Variants;

            var variantHint = !string.IsNullOrWhiteSpace(_vehicle.Variant) ? _vehicle.Variant : inferredTrim;
            var picked = IndianCarCatalogService.FindBestVariantMatch(candidates, variantHint, _vehicle.Transmission);

            if (picked == null && candidates.Count == 1)
            {
                picked = candidates[0];
            }
            else if (picked == null)
            {
                var labels = candidates.Take(25).Select(v => v.DisplayLabel).ToArray();
                var choice = await DisplayActionSheetAsync($"Choose {model.Name} Variant", "Cancel", null, labels);
                if (string.IsNullOrWhiteSpace(choice) || choice == "Cancel")
                {
                    FetchStatusLabel.Text = "Cancelled. No fields were changed.";
                    return;
                }
                var idx = Array.IndexOf(labels, choice);
                if (idx >= 0) picked = candidates[idx];
            }

            if (picked == null) return;

            var filledFields = new List<string>();
            if (!string.IsNullOrWhiteSpace(picked.TyreSize))
            {
                var curTyre = TyreSizeEntry.Text?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(curTyre))
                {
                    TyreSizeEntry.Text = picked.TyreSize;
                    filledFields.Add($"Tyre size ({picked.TyreSize})");
                }
                else if (!string.Equals(curTyre, picked.TyreSize, StringComparison.OrdinalIgnoreCase))
                {
                    var replace = await DisplayAlertAsync("Replace Tyre Size?", $"Current: {curTyre}\nFetched: {picked.TyreSize}", "Replace", "Keep Current");
                    if (replace)
                    {
                        TyreSizeEntry.Text = picked.TyreSize;
                        filledFields.Add($"Tyre size ({picked.TyreSize})");
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(picked.BatterySpec) && string.IsNullOrWhiteSpace(BatteryEntry.Text))
            {
                BatteryEntry.Text = picked.BatterySpec;
                filledFields.Add($"Battery ({picked.BatterySpec})");
            }

            var summary = IndianCarCatalogService.BuildSpecsSummary(model, picked);
            var existingNotes = NotesEntry.Text?.Trim() ?? string.Empty;
            var block = $"[Fetched — verify with manual] {model.Brand} {model.Name} {picked.TrimName}: {summary}";

            if (string.IsNullOrWhiteSpace(existingNotes))
            {
                NotesEntry.Text = block;
                filledFields.Add("Notes summary");
            }
            else if (!existingNotes.Contains(summary, StringComparison.OrdinalIgnoreCase))
            {
                var append = await DisplayAlertAsync(
                    "Add Fetched Specs to Notes?",
                    $"{summary}\n\nNote: Public catalogs don't include oil grade, oil capacity, coolant, brake fluid, gearbox oil, wiper sizes, bulb types, or tyre PSI—verify those from your manual.",
                    "Append to Notes",
                    "Cancel");
                if (append)
                {
                    NotesEntry.Text = $"{existingNotes}\n\n{block}";
                    filledFields.Add("Notes summary");
                }
            }

            var filledText = filledFields.Count > 0 ? $"Filled: {string.Join(", ", filledFields)}. " : string.Empty;
            FetchStatusLabel.Text = $"{filledText}Loaded {model.Name} {picked.TrimName} ({dataset.Attribution}). Oil grade/capacity, coolant, brake fluid, gearbox oil, cold PSI, wipers & bulbs aren't in public datasets—verify from the manual below, then tap Save Cheat Sheet.";
        }
        catch (Exception ex)
        {
            FetchStatusLabel.Text = $"Could not fetch specs: {ex.Message}";
        }
        finally
        {
            FetchSpecsOnlineBtn.Text = "Fetch Specs Online";
            FetchSpecsOnlineBtn.IsEnabled = true;
        }
    }

    private async void OnOpenOfficialPortalClicked(object? sender, EventArgs e)
    {
        var url = VehicleManualService.GetOfficialPortalUrl(_vehicle?.Make);
        if (VehicleManualService.IsSafeHttpsUrl(url))
            await OpenExternalUrlAsync(url!);
    }

    private async void OnSearchWebManualClicked(object? sender, EventArgs e)
    {
        if (_vehicle == null) return;
        var url = VehicleManualService.BuildWebManualSearchUrl(_vehicle);
        await OpenExternalUrlAsync(url);
    }

    private async void OnSearchArchiveManualsClicked(object? sender, EventArgs e)
    {
        if (_vehicle == null || !SearchManualsBtn.IsEnabled) return;

        if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
        {
            ManualsStatusLabel.IsVisible = true;
            ManualsStatusLabel.Text = "No internet connection. Connect and try again.";
            return;
        }

        SearchManualsBtn.IsEnabled = false;
        SearchManualsBtn.Text = "Searching…";
        ManualsStatusLabel.IsVisible = true;
        ManualsStatusLabel.Text = $"Searching online archives for {VehicleManualService.BuildVehicleQueryLabel(_vehicle)} manuals…";
        ManualsResultsStack.Children.Clear();

        try
        {
            var url = VehicleManualService.BuildArchiveOrgSearchUrl(_vehicle);
            using var resp = await ManualsHttp.GetAsync(url);
            if (!resp.IsSuccessStatusCode)
            {
                ManualsStatusLabel.Text = $"Archive search unavailable (HTTP {(int)resp.StatusCode}). Try \"Search Manual PDF\" or the official brand portal above.";
                return;
            }

            var json = await resp.Content.ReadAsStringAsync();
            var items = VehicleManualService.ParseArchiveOrgResults(json);

            if (items.Count == 0)
            {
                ManualsStatusLabel.Text = "No hosted manual found in Internet Archive for this model. Use the Official Brand Portal or \"Search Manual PDF\" above.";
                return;
            }

            ManualsStatusLabel.Text = $"Found {items.Count} manual(s):";
            var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
            var rowBg = isDark ? Color.FromArgb("#172338") : Color.FromArgb("#F1F5F9");
            var rowBorder = isDark ? Color.FromArgb("#334B6E") : Color.FromArgb("#CBD5E1");
            var mutedCol = isDark ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569");

            foreach (var m in items)
            {
                var row = new Border
                {
                    BackgroundColor = rowBg,
                    Stroke = rowBorder,
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = 10 },
                    Padding = new Thickness(10, 8)
                };
                var g = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 8 };
                var info = new VerticalStackLayout { Spacing = 1, VerticalOptions = LayoutOptions.Center };
                info.Add(new Label { Text = m.Title, FontFamily = "OpenSansSemibold", FontSize = 12.5, LineBreakMode = LineBreakMode.TailTruncation });
                info.Add(new Label { Text = m.Subtitle, FontSize = 10.5, TextColor = mutedCol });
                g.Add(info, 0, 0);

                var openBtn = new Button
                {
                    Text = "Open",
                    FontSize = 11.5,
                    Padding = new Thickness(12, 4),
                    MinimumHeightRequest = 32,
                    CornerRadius = 8,
                    BackgroundColor = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E"),
                    TextColor = isDark ? Color.FromArgb("#041E1D") : Colors.White,
                    VerticalOptions = LayoutOptions.Center
                };
                openBtn.Clicked += async (_, _) => await OpenExternalUrlAsync(m.Url);
                g.Add(openBtn, 1, 0);
                row.Content = g;
                ManualsResultsStack.Children.Add(row);
            }
        }
        catch (Exception ex)
        {
            ManualsStatusLabel.Text = $"Could not search archives: {ex.Message}";
        }
        finally
        {
            SearchManualsBtn.Text = "Find Online Manuals";
            SearchManualsBtn.IsEnabled = true;
        }
    }

    private async Task OpenExternalUrlAsync(string url)
    {
        if (!VehicleManualService.IsSafeHttpsUrl(url)) return;
        try
        {
            await Launcher.Default.OpenAsync(new Uri(url));
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Cannot Open Link", ex.Message, "OK");
        }
    }

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        if (_vehicle == null) return;
        var specs = new VehicleSpecs
        {
            VehicleId = _vehicle.Id,
            EngineOilGrade = OilGradeEntry.Text?.Trim() ?? "",
            OilCapacity = OilCapEntry.Text?.Trim() ?? "",
            CoolantSpec = CoolantEntry.Text?.Trim() ?? "",
            BrakeFluidSpec = BrakeFluidEntry.Text?.Trim() ?? "",
            GearboxOilSpec = GearOilEntry.Text?.Trim() ?? "",
            BatterySpec = BatteryEntry.Text?.Trim() ?? "",
            TyreSize = TyreSizeEntry.Text?.Trim() ?? "",
            RecommendedFrontPsi = ParseOpt(FrontPsiEntry.Text),
            RecommendedRearPsi = ParseOpt(RearPsiEntry.Text),
            RecommendedSparePsi = ParseOpt(SparePsiEntry.Text),
            WiperSizes = WipersEntry.Text?.Trim() ?? "",
            BulbTypes = BulbsEntry.Text?.Trim() ?? "",
            ServiceAdvisorName = AdvisorNameEntry.Text?.Trim() ?? "",
            ServiceAdvisorPhone = AdvisorPhoneEntry.Text?.Trim() ?? "",
            RoadsideAssistancePhone = RsaPhoneEntry.Text?.Trim() ?? "",
            InsurancePolicyNumber = InsPolicyEntry.Text?.Trim() ?? "",
            InsuranceHelpline = InsHelpEntry.Text?.Trim() ?? "",
            Notes = NotesEntry.Text?.Trim() ?? ""
        };
        await _state.Database.SaveSpecsAsync(specs);
        _state.NotifyDataChanged();
        await DisplayAlertAsync("Saved", "Vehicle cheat sheet saved offline.", "OK");
    }

    private void OnCallAdvisorClicked(object? sender, EventArgs e) => TryCall(AdvisorPhoneEntry.Text);
    private void OnCallRsaClicked(object? sender, EventArgs e) => TryCall(RsaPhoneEntry.Text);

    private static void TryCall(string? number)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(number) && PhoneDialer.Default.IsSupported)
                PhoneDialer.Default.Open(number.Trim());
        }
        catch { }
    }

    private static double? ParseOpt(string? s) => NumberParser.ParseFlexibleDouble(s);
}
