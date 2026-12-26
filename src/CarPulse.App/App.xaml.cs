using CarPulse.App.Services;

namespace CarPulse.App;

public partial class App : Application
{
    private readonly AppStateService _state;
    private readonly AppUpdateCoordinator _updater;
    private static Window? _mainWindow;
    private static AppShell? _shell;
    private static bool _isPrompting;

    public static bool IsLocked => _mainWindow?.Page is LockPage;

    public App(AppStateService state, AppUpdateCoordinator updater)
    {
        InitializeComponent();
        _state = state;
        _updater = updater;
        AppStateService.ApplyTheme(_state.Settings.ThemeMode);
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        if (_state.Settings.AppLockEnabled && Platforms.Android.BiometricLockService.CanAuthenticate(Platform.AppContext))
        {
            _mainWindow = new Window(new LockPage(OnUnlocked));
            _ = PromptUnlockAsync();
        }
        else
        {
            _shell = new AppShell(_state);
            _mainWindow = new Window(_shell);
            _ = _state.SyncWidgetAndRemindersAsync();
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            await Task.Delay(120);
            var page = Shell.Current?.CurrentPage;
            if (page != null && !IsLocked)
                try { await _updater.MaybeShowPopupAsync(page); } catch { }
        });
        }
        _mainWindow.Resumed += OnWindowResumed;
        return _mainWindow;
    }

    private void OnWindowResumed(object? sender, EventArgs e)
    {
        if (IsLocked) return;
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                var page = Shell.Current?.CurrentPage;
                if (page != null)
                    await _updater.MaybeShowPopupAsync(page);
            }
            catch { }
        });
    }

    private void OnUnlocked()
    {
        // Reuse the existing AppShell instance to preserve navigation stack, unsaved form inputs, and avoid leaks.
        _shell ??= new AppShell(_state);
        if (_mainWindow != null)
            _mainWindow.Page = _shell;

        _ = _state.SyncWidgetAndRemindersAsync();
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            await Task.Delay(120);
            var page = Shell.Current?.CurrentPage;
            if (page != null && !IsLocked)
                try { await _updater.MaybeShowPopupAsync(page); } catch { }
        });

        var route = MainActivity.ConsumePendingDeepLink();
        if (route != null)
        {
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                await Task.Delay(120);
                if (Shell.Current != null && !IsLocked)
                    await Shell.Current.GoToAsync(route);
            });
        }
    }

    public static void TriggerUnlockPrompt()
    {
        if (_mainWindow == null || Current is not App app) return;
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (_mainWindow.Page is AppShell existing)
                _shell = existing;

            if (_mainWindow.Page is not LockPage)
                _mainWindow.Page = new LockPage(app.OnUnlocked);

            await PromptUnlockAsync();
        });
    }

    private static async Task PromptUnlockAsync()
    {
        if (_isPrompting || _mainWindow?.Page is not LockPage lockPage) return;
        _isPrompting = true;
        try
        {
            // Let the window attach on cold start before invoking BiometricPrompt
            await Task.Delay(250);
            var (ok, msg) = await Platforms.Android.BiometricLockService.AuthenticateAsync("Unlock Car Pulse");
            if (ok)
                lockPage.Unlock();
            else
                lockPage.ShowError(msg);
        }
        finally
        {
            _isPrompting = false;
        }
    }

    private sealed class LockPage : ContentPage
    {
        private readonly Action _onUnlocked;
        private readonly Label _statusLabel;

        public LockPage(Action onUnlocked)
        {
            _onUnlocked = onUnlocked;
            BackgroundColor = Color.FromArgb("#0B1220");

            _statusLabel = new Label
            {
                Text = "Locked for privacy",
                TextColor = Color.FromArgb("#94A3B8"),
                FontSize = 13,
                HorizontalTextAlignment = TextAlignment.Center
            };

            var unlockBtn = new Button
            {
                Text = "Unlock with Fingerprint / PIN",
                BackgroundColor = Color.FromArgb("#0D9488"),
                TextColor = Colors.White,
                CornerRadius = 12,
                Padding = new Thickness(20, 12),
                HorizontalOptions = LayoutOptions.Center
            };
            unlockBtn.Clicked += async (_, _) => await PromptUnlockAsync();

            Content = new VerticalStackLayout
            {
                VerticalOptions = LayoutOptions.Center,
                HorizontalOptions = LayoutOptions.Center,
                Spacing = 14,
                Padding = new Thickness(28),
                Children =
                {
                    new Label { Text = "🔒", FontSize = 48, HorizontalTextAlignment = TextAlignment.Center },
                    new Label { Text = "Car Pulse", TextColor = Colors.White, FontSize = 26, FontFamily = "OpenSansSemibold", HorizontalTextAlignment = TextAlignment.Center },
                    _statusLabel,
                    unlockBtn
                }
            };
        }

        public void Unlock() => MainThread.BeginInvokeOnMainThread(_onUnlocked);
        public void ShowError(string msg) => MainThread.BeginInvokeOnMainThread(() => _statusLabel.Text = msg);
    }
}
