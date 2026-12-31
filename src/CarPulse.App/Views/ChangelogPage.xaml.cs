using CarPulse.App.Services;
using CarPulse.Core.Services;
using Microsoft.Maui.Controls.Shapes;

namespace CarPulse.App.Views;

public partial class ChangelogPage : ContentPage
{
    private readonly AppUpdateCoordinator _updater;
    private bool _loaded;

    public ChangelogPage(AppUpdateCoordinator updater)
    {
        InitializeComponent();
        _updater = updater;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        RenderRemoteUpdateCard();
        if (_loaded) return;
        _loaded = true;
        await LoadBundledChangelogAsync();
    }

    private void RenderRemoteUpdateCard()
    {
        var update = _updater.AvailableUpdate;
        var currentVer = AppInfo.Current.VersionString;
        if (update == null || !AppUpdateChecker.IsNewerVersion(currentVer, update.LatestVersion))
        {
            RemoteUpdateCard.IsVisible = false;
            return;
        }

        RemoteUpdateCard.IsVisible = true;
        RemoteTitleLabel.Text = $"Update available: v{update.LatestVersion}";
        RemoteSubLabel.Text = $"Installed: v{currentVer}";
        var notes = ChangelogParser.FormatReleaseNotes(update.ReleaseNotes, maxChars: 2000);
        RemoteNotesLabel.Text = string.IsNullOrWhiteSpace(notes)
            ? "No release notes provided for this version."
            : notes;
    }

    private async Task LoadBundledChangelogAsync()
    {
        var currentVer = AppInfo.Current.VersionString;
        HeaderLabel.Text = $"Version history (installed: v{currentVer})";
        VersionsStack.Children.Clear();

        string markdown;
        try
        {
            await using var stream = await FileSystem.OpenAppPackageFileAsync("CHANGELOG.md");
            using var reader = new StreamReader(stream);
            markdown = await reader.ReadToEndAsync();
        }
        catch
        {
            VersionsStack.Children.Add(new Label
            {
                Text = "Could not load version history.",
                Style = (Style)Application.Current!.Resources["MutedLabel"]
            });
            return;
        }

        var entries = ChangelogParser.Parse(markdown);
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var accent = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E");
        var textPrimary = isDark ? Color.FromArgb("#F8FAFC") : Color.FromArgb("#0B1324");
        var textSecondary = isDark ? Color.FromArgb("#CBD5E1") : Color.FromArgb("#475569");
        var pillBg = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4");

        foreach (var entry in entries)
        {
            var isCurrent = string.Equals(entry.Version, currentVer, StringComparison.OrdinalIgnoreCase);
            var card = new Border
            {
                Style = (Style)Application.Current!.Resources["Card"],
                Stroke = isCurrent ? accent : (isDark ? Color.FromArgb("#22324C") : Color.FromArgb("#DCE5F2")),
                StrokeThickness = isCurrent ? 1.5 : 1,
                Padding = new Thickness(14, 12)
            };

            var col = new VerticalStackLayout { Spacing = 6 };
            var head = new HorizontalStackLayout { Spacing = 8 };
            head.Add(new Label
            {
                Text = $"v{entry.Version}",
                FontFamily = "OpenSansSemibold",
                FontSize = 15,
                TextColor = isCurrent ? accent : textPrimary,
                VerticalOptions = LayoutOptions.Center
            });
            if (isCurrent)
            {
                head.Add(new Border
                {
                    BackgroundColor = accent.WithAlpha(isDark ? 0.25f : 0.16f),
                    StrokeThickness = 0,
                    StrokeShape = new RoundRectangle { CornerRadius = 8 },
                    Padding = new Thickness(8, 2),
                    VerticalOptions = LayoutOptions.Center,
                    Content = new Label { Text = "Current", FontSize = 10.5, FontFamily = "OpenSansSemibold", TextColor = accent }
                });
            }
            else
            {
                head.Add(new Border
                {
                    BackgroundColor = pillBg,
                    StrokeThickness = 0,
                    StrokeShape = new RoundRectangle { CornerRadius = 8 },
                    Padding = new Thickness(7, 2),
                    VerticalOptions = LayoutOptions.Center,
                    Content = new Label { Text = "Previous", FontSize = 10, TextColor = textSecondary }
                });
            }
            col.Add(head);

            foreach (var bullet in entry.Bullets)
            {
                var lbl = new Label { FontSize = 12.5, LineHeight = 1.2 };
                var fs = new FormattedString();
                fs.Spans.Add(new Span { Text = "• ", TextColor = accent, FontFamily = "OpenSansSemibold" });
                if (!string.IsNullOrWhiteSpace(bullet.Title))
                {
                    fs.Spans.Add(new Span { Text = $"{bullet.Title}: ", TextColor = textPrimary, FontFamily = "OpenSansSemibold" });
                }
                fs.Spans.Add(new Span { Text = bullet.Body, TextColor = textSecondary });
                lbl.FormattedText = fs;
                col.Add(lbl);
            }

            card.Content = col;
            VersionsStack.Children.Add(card);
        }
    }

    private async void OnUpdateNowClicked(object? sender, EventArgs e)
    {
        if (Shell.Current != null)
            await Shell.Current.GoToAsync($"{nameof(SettingsPage)}?startUpdate=1");
    }

    private void OnPostponeClicked(object? sender, EventArgs e)
    {
        _updater.PostponeUpdate();
        RenderRemoteUpdateCard();
    }
}
