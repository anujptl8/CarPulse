using CarPulse.App.Controls;
using CarPulse.App.Services;
using CarPulse.Core.Models;

namespace CarPulse.App.Views;

public partial class DocumentVaultPage : ContentPage
{
    private readonly AppStateService _state;
    private Vehicle? _vehicle;
    private string _pickedPath = string.Empty;
    private string _pickedMime = string.Empty;
    private bool _isSaving;

    public DocumentVaultPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
        TypePicker.SelectedIndex = 0;
        ExpiryPicker.Date = DateTime.Today.AddYears(1);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
        await MotionHelper.AnimateEntranceAsync(RootStack);
    }

    private void OnExpiryToggled(object? sender, ToggledEventArgs e) => ExpiryBox.IsVisible = e.Value;

    private async void OnAttachClicked(object? sender, EventArgs e)
    {
        try
        {
            var picked = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "Select photo or PDF document",
                FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
                {
                    { DevicePlatform.Android, ["image/*", "application/pdf"] }
                })
            });
            if (picked == null) return;

            Directory.CreateDirectory(_state.Attachments.VaultDirectory);
            var ext = Path.GetExtension(picked.FileName);
            if (string.IsNullOrWhiteSpace(ext)) ext = ".bin";
            var dest = Path.Combine(_state.Attachments.VaultDirectory, $"doc_{Guid.NewGuid():N}{ext}");
            await using var src = await picked.OpenReadAsync();
            await using var dst = File.Create(dest);
            await src.CopyToAsync(dst);

            var previousPath = _pickedPath;
            _pickedPath = dest;
            if (!string.IsNullOrWhiteSpace(previousPath) && previousPath != dest)
                _state.Attachments.TryDeleteVaultFile(previousPath);
            _pickedMime = picked.ContentType ?? (ext.Equals(".pdf", StringComparison.OrdinalIgnoreCase) ? "application/pdf" : "image/*");
            AttachStatusLabel.Text = $"Attached: {picked.FileName}";
            AttachStatusLabel.IsVisible = true;
            ClearAttachBtn.IsVisible = true;
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Attach Failed", ex.Message, "OK");
        }
    }

    private void OnClearAttachClicked(object? sender, EventArgs e)
    {
        _state.Attachments.TryDeleteVaultFile(_pickedPath);
        _pickedPath = _pickedMime = string.Empty;
        AttachStatusLabel.IsVisible = false;
        ClearAttachBtn.IsVisible = false;
    }

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        if (_vehicle == null || _isSaving) return;
        _isSaving = true;
        try
        {
            var docType = TypePicker.SelectedItem?.ToString() ?? "Other";
            var title = string.IsNullOrWhiteSpace(TitleEntry.Text) ? docType : TitleEntry.Text.Trim();
            var doc = new VehicleDocument
            {
                VehicleId = _vehicle.Id,
                DocType = docType,
                Title = title,
                DocumentNumber = NumberEntry.Text?.Trim() ?? string.Empty,
                Issuer = IssuerEntry.Text?.Trim() ?? string.Empty,
                ExpiryDateUtc = ExpirySwitch.IsToggled
                    ? DateTime.SpecifyKind((ExpiryPicker.Date ?? DateTime.Today).Date, DateTimeKind.Local).ToUniversalTime()
                    : null,
                LocalFilePath = _pickedPath,
                MimeType = _pickedMime
            };

            await _state.Database.SaveDocumentAsync(doc);
            TitleEntry.Text = NumberEntry.Text = IssuerEntry.Text = string.Empty;
            _pickedPath = _pickedMime = string.Empty;
            AttachStatusLabel.IsVisible = false;
            ClearAttachBtn.IsVisible = false;
            ExpirySwitch.IsToggled = false;
            _state.NotifyDataChanged();
            await LoadAsync();
        }
        finally
        {
            _isSaving = false;
        }
    }

    private async Task LoadAsync()
    {
        _vehicle = await _state.EnsureActiveVehicleAsync();
        var docs = await _state.Database.GetDocumentsAsync(_vehicle.Id);
        var s = _state.Settings;
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;

        DocsStack.Children.Clear();

        // Surface any legacy expiry dates previously entered in Vehicle Profile so zero data is ever hidden.
        var legacyItems = new List<(string DocType, string Title, DateTime ExpiryUtc)>();
        if (_vehicle.InsuranceExpiryUtc.HasValue) legacyItems.Add(("Insurance", "Insurance Policy", _vehicle.InsuranceExpiryUtc.Value));
        if (_vehicle.RegistrationExpiryUtc.HasValue) legacyItems.Add(("RC", "Registration (RC)", _vehicle.RegistrationExpiryUtc.Value));
        if (_vehicle.EmissionExpiryUtc.HasValue) legacyItems.Add(("PUC", "PUC / Emission", _vehicle.EmissionExpiryUtc.Value));
        foreach (var leg in legacyItems)
        {
            if (docs.Any(x => string.Equals(x.DocType, leg.DocType, StringComparison.OrdinalIgnoreCase) && x.ExpiryDateUtc.HasValue))
                continue;
            var legCard = new Border
            {
                BackgroundColor = isDark ? Color.FromArgb("#172338") : Color.FromArgb("#EEF6FF"),
                Stroke = Color.FromArgb("#38BDF8"),
                StrokeThickness = 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
                Padding = new Thickness(12)
            };
            var legRow = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 8 };
            legRow.Add(new Label
            {
                Text = $"Saved in profile: {leg.Title} ({leg.ExpiryUtc.ToLocalTime().ToString(s.DateFormat)})",
                FontSize = 12,
                VerticalOptions = LayoutOptions.Center
            }, 0, 0);
            var moveBtn = new Button { Text = "Move to Vault", FontSize = 11, MinimumHeightRequest = 32, Padding = new Thickness(10, 4), BackgroundColor = Color.FromArgb("#0284C7"), TextColor = Colors.White };
            moveBtn.Clicked += async (_, _) =>
            {
                await _state.Database.SaveDocumentAsync(new VehicleDocument
                {
                    VehicleId = _vehicle.Id,
                    DocType = leg.DocType,
                    Title = leg.Title,
                    ExpiryDateUtc = leg.ExpiryUtc
                });
                if (leg.DocType == "Insurance") _vehicle.InsuranceExpiryUtc = null;
                if (leg.DocType == "RC") _vehicle.RegistrationExpiryUtc = null;
                if (leg.DocType == "PUC") _vehicle.EmissionExpiryUtc = null;
                await _state.Database.SaveVehicleAsync(_vehicle);
                _state.NotifyDataChanged();
                await LoadAsync();
            };
            legRow.Add(moveBtn, 1, 0);
            legCard.Content = legRow;
            DocsStack.Children.Add(legCard);
        }

        if (docs.Count == 0)
        {
            DocsStack.Children.Add(new Label
            {
                Text = "Vault is empty. Save RC, Insurance, PUC, License, or warranty cards here for instant offline access.",
                Style = (Style)Application.Current!.Resources["MutedLabel"],
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(14, 24)
            });
            return;
        }

        foreach (var d in docs)
        {
            Color badgeColor = Color.FromArgb("#10B981");
            string statusText = "No expiry";
            if (d.ExpiryDateUtc.HasValue)
            {
                var days = (d.ExpiryDateUtc.Value.ToLocalTime().Date - DateTime.Today).Days;
                if (days < 0) { badgeColor = Color.FromArgb("#F43F5E"); statusText = $"Expired {Math.Abs(days)}d ago"; }
                else if (days <= s.ReminderDueSoonDays) { badgeColor = Color.FromArgb("#F59E0B"); statusText = $"Expires in {days}d"; }
                else { badgeColor = Color.FromArgb("#10B981"); statusText = $"Valid · {d.ExpiryDateUtc.Value.ToLocalTime().ToString(s.DateFormat)}"; }
            }

            var card = new Border
            {
                BackgroundColor = isDark ? Color.FromArgb("#101829") : Colors.White,
                Stroke = d.ExpiryDateUtc.HasValue ? badgeColor.WithAlpha(0.6f) : (isDark ? Color.FromArgb("#22324C") : Color.FromArgb("#DCE5F2")),
                StrokeThickness = 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
                Padding = new Thickness(12)
            };

            var col = new VerticalStackLayout { Spacing = 8 };
            var head = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 8 };
            var info = new VerticalStackLayout { Spacing = 2 };
            info.Add(new Label { Text = $"{d.DocType} · {d.Title}", FontFamily = "OpenSansSemibold", FontSize = 15 });
            var sub = string.Join(" · ", new[] { d.DocumentNumber, d.Issuer }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (!string.IsNullOrWhiteSpace(sub)) info.Add(new Label { Text = sub, FontSize = 12, TextColor = Color.FromArgb("#94A3B8") });
            head.Add(info, 0, 0);
            head.Add(new Border
            {
                BackgroundColor = badgeColor.WithAlpha(0.2f),
                StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 },
                Padding = new Thickness(8, 3),
                VerticalOptions = LayoutOptions.Start,
                Content = new Label { Text = statusText, TextColor = badgeColor, FontSize = 11, FontFamily = "OpenSansSemibold" }
            }, 1, 0);
            col.Add(head);

            if (!string.IsNullOrWhiteSpace(d.LocalFilePath) && File.Exists(d.LocalFilePath) && IsImageFile(d.LocalFilePath))
            {
                col.Add(new Image { Source = ImageSource.FromFile(d.LocalFilePath), HeightRequest = 130, Aspect = Aspect.AspectFill });
            }

            var actions = new HorizontalStackLayout { Spacing = 8 };
            if (!string.IsNullOrWhiteSpace(d.LocalFilePath) && File.Exists(d.LocalFilePath))
            {
                var openBtn = new Button { Text = "Open File", FontSize = 12, MinimumHeightRequest = 34, Padding = new Thickness(12, 4), BackgroundColor = Color.FromArgb("#0D9488"), TextColor = Colors.White };
                openBtn.Clicked += async (_, _) =>
                {
                    try { await Launcher.Default.OpenAsync(new OpenFileRequest(d.Title, new ReadOnlyFile(d.LocalFilePath))); }
                    catch (Exception ex) { await DisplayAlertAsync("Cannot Open", ex.Message, "OK"); }
                };
                actions.Add(openBtn);
            }
            if (d.ExpiryDateUtc.HasValue)
            {
                var remBtn = new Button
                {
                    Text = "+ Reminder",
                    FontSize = 12,
                    MinimumHeightRequest = 34,
                    Padding = new Thickness(12, 4),
                    BackgroundColor = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4"),
                    BorderColor = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE"),
                    BorderWidth = 1,
                    TextColor = isDark ? Colors.White : Color.FromArgb("#0B1324")
                };
                remBtn.Clicked += async (_, _) =>
                {
                    await _state.Database.SaveReminderAsync(new Reminder
                    {
                        VehicleId = _vehicle.Id,
                        Title = $"{d.DocType}: {d.Title} Expiry",
                        NextDueDateUtc = d.ExpiryDateUtc,
                        IntervalMonths = 12,
                        IsRecurring = true,
                        IsEnabled = true
                    });
                    _state.NotifyDataChanged();
                    await DisplayAlertAsync("Reminder Added", $"Added expiry reminder for {d.Title}.", "OK");
                };
                actions.Add(remBtn);
            }
            var delBtn = new Button { Text = "Delete", FontSize = 12, MinimumHeightRequest = 34, Padding = new Thickness(12, 4), BackgroundColor = Color.FromArgb("#E11D48"), TextColor = Colors.White };
            delBtn.Clicked += async (_, _) =>
            {
                var ok = await DisplayAlertAsync("Delete Document", $"Delete '{d.Title}' and its attached file?", "Delete", "Cancel");
                if (!ok) return;
                _state.Attachments.TryDeleteVaultFile(d.LocalFilePath);
                await _state.Database.DeleteDocumentAsync(d.Id);
                _state.NotifyDataChanged();
                await LoadAsync();
            };
            actions.Add(delBtn);
            col.Add(actions);

            card.Content = col;
            DocsStack.Children.Add(card);
        }
    }

    private static bool IsImageFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".jpg" or ".jpeg" or ".png" or ".webp" or ".gif" or ".bmp" or ".heic" or ".heif";
    }
}
