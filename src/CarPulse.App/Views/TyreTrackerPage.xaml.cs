using System.Globalization;
using CarPulse.App.Controls;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

public partial class TyreTrackerPage : ContentPage
{
    private const double PsiPerBar = 14.50377;
    private readonly AppStateService _state;
    private Vehicle? _vehicle;
    private VehicleSpecs? _specs;
    private string _loadedVehicleId = string.Empty;
    private bool _showBar;
    private bool _isSaving;

    public TyreTrackerPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
        ActionPicker.SelectedIndex = 0;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
        await MotionHelper.AnimateEntranceAsync(RootStack);
    }

    private string FmtPressure(double? psi)
    {
        if (!psi.HasValue) return "—";
        return _showBar ? $"{psi.Value / PsiPerBar:0.00} bar" : $"{psi.Value:0.#} psi";
    }

    private Color StatusColorFor(double? actualPsi, double? targetPsi)
    {
        if (!actualPsi.HasValue || !targetPsi.HasValue || targetPsi.Value <= 0)
            return Color.FromArgb("#94A3B8");
        var diff = Math.Abs(actualPsi.Value - targetPsi.Value);
        if (diff <= 2.0) return Color.FromArgb("#10B981");
        if (diff <= 4.0) return Color.FromArgb("#F59E0B");
        return Color.FromArgb("#F43F5E");
    }

    private async Task LoadAsync()
    {
        _vehicle = await _state.EnsureActiveVehicleAsync();
        _specs = await _state.Database.GetSpecsAsync(_vehicle.Id);
        var logs = await _state.Database.GetTyreLogsAsync(_vehicle.Id);
        var s = _state.Settings;
        var dLabel = UnitConverter.DistanceLabel(s.DistanceUnit);

        UnitBtn.Text = _showBar ? "BAR" : "PSI";
        var pUnit = _showBar ? "bar" : "PSI";
        FlEntry.Placeholder = $"FL {pUnit}";
        FrEntry.Placeholder = $"FR {pUnit}";
        RlEntry.Placeholder = $"RL {pUnit}";
        RrEntry.Placeholder = $"RR {pUnit}";
        SpareEntry.Placeholder = $"Spare {pUnit}";
        var latestOdo = await _state.Database.GetLatestOdometerKmAsync(_vehicle);
        if (_loadedVehicleId != _vehicle.Id)
        {
            _loadedVehicleId = _vehicle.Id;
            OdoEntry.Text = latestOdo > 0
                ? UnitConverter.FromKm(latestOdo, s.DistanceUnit).ToString("0", CultureInfo.InvariantCulture)
                : string.Empty;
        }
        else if (string.IsNullOrWhiteSpace(OdoEntry.Text) && latestOdo > 0)
        {
            OdoEntry.Text = UnitConverter.FromKm(latestOdo, s.DistanceUnit).ToString("0", CultureInfo.InvariantCulture);
        }

        RecommendedLabel.Text = _specs.RecommendedFrontPsi.HasValue || _specs.RecommendedRearPsi.HasValue
            ? $"Recommended: F {FmtPressure(_specs.RecommendedFrontPsi)} · R {FmtPressure(_specs.RecommendedRearPsi)} · Spare {FmtPressure(_specs.RecommendedSparePsi)}"
            : "Tip: set recommended cold PSI in Vehicle Specs for color-coded status.";

        var latestPressure = logs.FirstOrDefault(l => l.FrontLeftPsi.HasValue || l.FrontRightPsi.HasValue || l.RearLeftPsi.HasValue || l.RearRightPsi.HasValue);
        FlVal.Text = FmtPressure(latestPressure?.FrontLeftPsi);
        FrVal.Text = FmtPressure(latestPressure?.FrontRightPsi);
        RlVal.Text = FmtPressure(latestPressure?.RearLeftPsi);
        RrVal.Text = FmtPressure(latestPressure?.RearRightPsi);

        FlVal.TextColor = StatusColorFor(latestPressure?.FrontLeftPsi, _specs.RecommendedFrontPsi);
        FrVal.TextColor = StatusColorFor(latestPressure?.FrontRightPsi, _specs.RecommendedFrontPsi);
        RlVal.TextColor = StatusColorFor(latestPressure?.RearLeftPsi, _specs.RecommendedRearPsi);
        RrVal.TextColor = StatusColorFor(latestPressure?.RearRightPsi, _specs.RecommendedRearPsi);

        var lastRot = logs.FirstOrDefault(l => l.ActionType == "Rotation");
        var lastAlign = logs.FirstOrDefault(l => l.ActionType == "Alignment & Balancing");
        var meta = new List<string>();
        if (lastRot != null)
            meta.Add($"Last rotation: {lastRot.OccurredAtUtc.ToLocalTime().ToString(s.DateFormat)}" + (lastRot.OdometerKm.HasValue ? $" ({UnitConverter.FromKm(lastRot.OdometerKm.Value, s.DistanceUnit):N0} {dLabel})" : ""));
        if (lastAlign != null)
            meta.Add($"Alignment: {lastAlign.OccurredAtUtc.ToLocalTime().ToString(s.DateFormat)}");
        SummaryMetaLabel.Text = meta.Count > 0 ? string.Join(" · ", meta) : "No rotation or alignment logged yet";

        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        HistoryStack.Children.Clear();
        foreach (var l in logs)
        {
            var card = new Border
            {
                BackgroundColor = isDark ? Color.FromArgb("#101829") : Colors.White,
                Stroke = isDark ? Color.FromArgb("#22324C") : Color.FromArgb("#DCE5F2"),
                StrokeThickness = 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
                Padding = new Thickness(12)
            };

            var grid = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 8 };
            var col = new VerticalStackLayout { Spacing = 2 };
            col.Add(new Label { Text = $"{l.ActionType} · {l.OccurredAtUtc.ToLocalTime().ToString(s.DateFormat)}", FontFamily = "OpenSansSemibold", FontSize = 14 });
            var parts = new List<string>();
            if (l.OdometerKm.HasValue) parts.Add($"{UnitConverter.FromKm(l.OdometerKm.Value, s.DistanceUnit):N0} {dLabel}");
            if (l.FrontLeftPsi.HasValue || l.FrontRightPsi.HasValue || l.RearLeftPsi.HasValue || l.RearRightPsi.HasValue)
                parts.Add($"F:{FmtPressure(l.FrontLeftPsi)}/{FmtPressure(l.FrontRightPsi)} · R:{FmtPressure(l.RearLeftPsi)}/{FmtPressure(l.RearRightPsi)}");
            if (l.FrontLeftTreadMm.HasValue || l.FrontRightTreadMm.HasValue || l.RearLeftTreadMm.HasValue || l.RearRightTreadMm.HasValue)
            {
                string FmtTread(double? v) => v.HasValue ? $"{v.Value:0.#}" : "—";
                parts.Add($"Tread {FmtTread(l.FrontLeftTreadMm)}/{FmtTread(l.FrontRightTreadMm)}/{FmtTread(l.RearLeftTreadMm)}/{FmtTread(l.RearRightTreadMm)} mm");
            }
            if (!string.IsNullOrWhiteSpace(l.Notes)) parts.Add(l.Notes);
            col.Add(new Label { Text = string.Join(" · ", parts), FontSize = 11.5, TextColor = Color.FromArgb("#94A3B8") });
            grid.Add(col, 0, 0);

            var delBtn = new Button
            {
                Text = "Delete",
                FontSize = 11,
                Padding = new Thickness(10, 2),
                MinimumHeightRequest = 32,
                BackgroundColor = Color.FromArgb("#E11D48"),
                TextColor = Colors.White,
                VerticalOptions = LayoutOptions.Center
            };
            delBtn.Clicked += async (_, _) =>
            {
                var ok = await DisplayAlertAsync("Delete Tyre Log", $"Delete {l.ActionType} entry?", "Delete", "Cancel");
                if (!ok) return;
                await _state.Database.DeleteTyreLogAsync(l.Id);
                _state.NotifyDataChanged();
                await LoadAsync();
            };
            grid.Add(delBtn, 1, 0);

            card.Content = grid;
            HistoryStack.Children.Add(card);
        }
    }

    private async void OnToggleUnitClicked(object? sender, EventArgs e)
    {
        var wasBar = _showBar;
        _showBar = !_showBar;

        void ConvertEntry(Entry entry)
        {
            var val = ParseOpt(entry.Text);
            if (!val.HasValue) return;
            var converted = _showBar ? val.Value / PsiPerBar : val.Value * PsiPerBar;
            entry.Text = converted.ToString(_showBar ? "0.00" : "0.#", CultureInfo.InvariantCulture);
        }

        if (wasBar != _showBar)
        {
            ConvertEntry(FlEntry);
            ConvertEntry(FrEntry);
            ConvertEntry(RlEntry);
            ConvertEntry(RrEntry);
            ConvertEntry(SpareEntry);
        }

        await LoadAsync();
    }

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        if (_vehicle == null || _isSaving) return;
        _isSaving = true;
        try
        {
            double? ToPsi(string? text)
            {
                var v = ParseOpt(text);
                if (!v.HasValue) return null;
                return _showBar ? Math.Round(v.Value * PsiPerBar, 2) : v.Value;
            }

            var fl = ToPsi(FlEntry.Text);
            var fr = ToPsi(FrEntry.Text);
            var rl = ToPsi(RlEntry.Text);
            var rr = ToPsi(RrEntry.Text);
            var sp = ToPsi(SpareEntry.Text);
            var flt = ParseOpt(FlTread.Text);
            var frt = ParseOpt(FrTread.Text);
            var rlt = ParseOpt(RlTread.Text);
            var rrt = ParseOpt(RrTread.Text);
            var odoRaw = ParseOpt(OdoEntry.Text);
            var notes = NotesEntry.Text?.Trim() ?? "";

            if (fl is < 0 || fr is < 0 || rl is < 0 || rr is < 0 || sp is < 0 ||
                flt is < 0 || frt is < 0 || rlt is < 0 || rrt is < 0 || odoRaw is < 0)
            {
                await DisplayAlertAsync("Invalid Value", "Pressure, tread depth, and odometer cannot be negative.", "OK");
                return;
            }

            var hasMeasurement = fl.HasValue || fr.HasValue || rl.HasValue || rr.HasValue || sp.HasValue ||
                                 flt.HasValue || frt.HasValue || rlt.HasValue || rrt.HasValue ||
                                 !string.IsNullOrWhiteSpace(notes);
            var action = ActionPicker.SelectedItem?.ToString() ?? "Pressure Check";
            if (!hasMeasurement && action == "Pressure Check")
            {
                await DisplayAlertAsync("Nothing to Save", "Enter at least one pressure, tread reading, or note.", "OK");
                return;
            }

            var log = new TyreLog
            {
                VehicleId = _vehicle.Id,
                ActionType = action,
                OdometerKm = odoRaw.HasValue ? UnitConverter.ToKm(odoRaw.Value, _state.Settings.DistanceUnit) : null,
                FrontLeftPsi = fl,
                FrontRightPsi = fr,
                RearLeftPsi = rl,
                RearRightPsi = rr,
                SparePsi = sp,
                FrontLeftTreadMm = flt,
                FrontRightTreadMm = frt,
                RearLeftTreadMm = rlt,
                RearRightTreadMm = rrt,
                Notes = notes
            };
            await _state.Database.SaveTyreLogAsync(log);
            FlEntry.Text = FrEntry.Text = RlEntry.Text = RrEntry.Text = SpareEntry.Text = "";
            FlTread.Text = FrTread.Text = RlTread.Text = RrTread.Text = NotesEntry.Text = "";
            _state.NotifyDataChanged();
            await LoadAsync();
        }
        finally
        {
            _isSaving = false;
        }
    }

    private static double? ParseOpt(string? s) => NumberParser.ParseFlexibleDouble(s);
}
