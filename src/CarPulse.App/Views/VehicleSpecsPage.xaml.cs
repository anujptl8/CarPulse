using System.Globalization;
using CarPulse.App.Controls;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

public partial class VehicleSpecsPage : ContentPage
{
    private readonly AppStateService _state;
    private Vehicle? _vehicle;

    public VehicleSpecsPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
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

        await MotionHelper.AnimateEntranceAsync(RootStack);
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
