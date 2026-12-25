using Android.App;
using Android.Content;
using Android.Service.QuickSettings;

namespace CarPulse.App.Platforms.Android;

/// <summary>
/// Android 16 Quick Settings pull-down tile.
/// Tapping opens Car Pulse directly to Log Refuel.
/// </summary>
[Service(
    Name = "com.carpulse.app.CarPulseTileService",
    Label = "Car Pulse Refuel",
    Icon = "@drawable/ic_stat_carpulse",
    Exported = true,
    Permission = global::Android.Manifest.Permission.BindQuickSettingsTile)]
[IntentFilter(["android.service.quicksettings.action.QS_TILE"])]
public sealed class CarPulseTileService : TileService
{
    public override void OnStartListening()
    {
        base.OnStartListening();
        var tile = QsTile;
        if (tile != null)
        {
            tile.Label = "Refuel";
            tile.Subtitle = "Car Pulse";
            tile.State = TileState.Active;
            tile.UpdateTile();
        }
    }

    public override void OnClick()
    {
        base.OnClick();
        var intent = new Intent(this, typeof(MainActivity));
        intent.SetAction(Intent.ActionView);
        intent.SetData(global::Android.Net.Uri.Parse("carpulse://add-fuel"));
        intent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop);
        var pending = PendingIntent.GetActivity(
            this,
            5100,
            intent,
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        if (pending != null)
            StartActivityAndCollapse(pending);
    }
}
