using Android.Content;
using Android.Hardware.Biometrics;
using Android.OS;

namespace CarPulse.App.Platforms.Android;

public static class BiometricLockService
{
    private static CancellationSignal? _activeCancel;

    public const int AllowedAuthenticators =
        (int)(BiometricManagerAuthenticators.BiometricStrong | BiometricManagerAuthenticators.DeviceCredential);

    public static bool CanAuthenticate(Context context)
    {
        if (context.GetSystemService(Context.BiometricService) is not BiometricManager mgr)
            return false;
        return mgr.CanAuthenticate(AllowedAuthenticators) == (int)BiometricCode.Success;
    }

    public static void CancelActive()
    {
        try { _activeCancel?.Cancel(); } catch { }
        _activeCancel = null;
    }

    public static Task<(bool Success, string Message)> AuthenticateAsync(string title = "Unlock Car Pulse")
    {
        var activity = MainActivity.Current;
        if (activity == null)
            return Task.FromResult((false, "Activity unavailable."));

        CancelActive();
        var tcs = new TaskCompletionSource<(bool, string)>();
        var cancel = new CancellationSignal();
        _activeCancel = cancel;

        var prompt = new BiometricPrompt.Builder(activity)
            .SetTitle(title)
            .SetSubtitle("Use fingerprint or device lock")
            .SetAllowedAuthenticators(AllowedAuthenticators)
            .Build();

        prompt.Authenticate(cancel, activity.MainExecutor!, new AuthCallback(tcs));
        return tcs.Task;
    }

    private sealed class AuthCallback(TaskCompletionSource<(bool, string)> tcs) : BiometricPrompt.AuthenticationCallback
    {
        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult? result) =>
            tcs.TrySetResult((true, string.Empty));

        public override void OnAuthenticationError(BiometricErrorCode errorCode, Java.Lang.ICharSequence? errString) =>
            tcs.TrySetResult((false, errString?.ToString() ?? "Authentication cancelled."));

        public override void OnAuthenticationFailed()
        {
            // Keep waiting; user can retry on ultrasonic sensor
        }
    }
}
