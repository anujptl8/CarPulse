using Android.App;
using Android.Content;
using Android.Provider;
using CarPulse.Core.Services;

namespace CarPulse.App.Platforms.Android;

public static class ApkUpdaterService
{
    public static bool CanInstallPackages(Context context) =>
        context.PackageManager?.CanRequestPackageInstalls() ?? false;

    public static void OpenUnknownSourcesSettings(Context context)
    {
        var intent = new Intent(Settings.ActionManageUnknownAppSources);
        intent.SetData(global::Android.Net.Uri.Parse($"package:{context.PackageName}"));
        intent.AddFlags(ActivityFlags.NewTask);
        context.StartActivity(intent);
    }

    public static (bool Started, bool NeedsInstallPermission, string Error) LaunchApkInstaller(Context context, string apkPath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(apkPath) || !File.Exists(apkPath))
                return (false, false, "Downloaded APK file was not found.");

            if (!CanInstallPackages(context))
                return (false, true, "Allow Car Pulse to install unknown apps, then tap Install Now.");

            var file = new Java.IO.File(apkPath);
            var uri = global::AndroidX.Core.Content.FileProvider.GetUriForFile(context, $"{context.PackageName}.fileProvider", file);
            if (uri == null)
                return (false, false, "Unable to share the downloaded APK with the Android installer.");

            var intent = new Intent(Intent.ActionView);
            intent.SetDataAndType(uri, "application/vnd.android.package-archive");
            intent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.NewTask);
            context.StartActivity(intent);
            return (true, false, string.Empty);
        }
        catch (Exception ex)
        {
            return (false, false, ex.Message);
        }
    }

    public static (bool Enqueued, string Error) EnqueueSystemDownload(Context context, string downloadUrl, string assetName, string version)
    {
        try
        {
            if (!AppUpdateChecker.IsTrustedDownloadUrl(downloadUrl))
                return (false, "Untrusted update download URL.");

            if (context.GetSystemService(Context.DownloadService) is not DownloadManager mgr)
                return (false, "System download manager is unavailable.");

            var safeName = AppUpdateChecker.SanitizeAssetFileName(assetName);
            var req = new DownloadManager.Request(global::Android.Net.Uri.Parse(downloadUrl));
            req.SetTitle($"Car Pulse v{version}");
            req.SetDescription("Downloading update package");
            req.SetMimeType("application/vnd.android.package-archive");
            req.SetNotificationVisibility(DownloadVisibility.VisibleNotifyCompleted);
            req.SetDestinationInExternalPublicDir(global::Android.OS.Environment.DirectoryDownloads, safeName);
            mgr.Enqueue(req);
            return (true, string.Empty);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }
}
