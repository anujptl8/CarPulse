using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Widget;

namespace CarPulse.App.Platforms.Android;

[BroadcastReceiver(Label = "Car Pulse Widget", Exported = true)]
[IntentFilter(["android.appwidget.action.APPWIDGET_UPDATE"])]
[MetaData("android.appwidget.provider", Resource = "@xml/carpulse_widget_info")]
public sealed class CarPulseWidgetProvider : AppWidgetProvider
{
    public const string PrefVehicle = "cp_widget_vehicle";
    public const string PrefEff = "cp_widget_eff";
    public const string PrefSub = "cp_widget_sub";

    public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
    {
        if (context == null || appWidgetManager == null || appWidgetIds == null) return;
        foreach (var id in appWidgetIds)
            UpdateWidget(context, appWidgetManager, id);
    }

    public static void RefreshAll(Context context, string vehicleName, string efficiencyText, string subText)
    {
        Preferences.Default.Set(PrefVehicle, vehicleName);
        Preferences.Default.Set(PrefEff, efficiencyText);
        Preferences.Default.Set(PrefSub, subText);

        var mgr = AppWidgetManager.GetInstance(context);
        if (mgr == null) return;
        var component = new ComponentName(context, Java.Lang.Class.FromType(typeof(CarPulseWidgetProvider)));
        var ids = mgr.GetAppWidgetIds(component);
        if (ids == null || ids.Length == 0) return;

        foreach (var id in ids)
            UpdateWidget(context, mgr, id);
    }

    private static void UpdateWidget(Context context, AppWidgetManager mgr, int widgetId)
    {
        var views = new RemoteViews(context.PackageName, Resource.Layout.carpulse_widget);
        views.SetTextViewText(Resource.Id.widget_vehicle, Preferences.Default.Get(PrefVehicle, "Car Pulse"));
        views.SetTextViewText(Resource.Id.widget_efficiency, Preferences.Default.Get(PrefEff, "—"));
        views.SetTextViewText(Resource.Id.widget_sub, Preferences.Default.Get(PrefSub, "Tap + Refuel to log"));

        var openIntent = new Intent(context, typeof(MainActivity));
        openIntent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop);
        var openPending = PendingIntent.GetActivity(context, 100, openIntent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        if (openPending != null)
            views.SetOnClickPendingIntent(Resource.Id.widget_root, openPending);

        var addFuelIntent = new Intent(context, typeof(MainActivity));
        addFuelIntent.SetAction(Intent.ActionView);
        addFuelIntent.SetData(global::Android.Net.Uri.Parse("carpulse://add-fuel"));
        addFuelIntent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop);
        var addFuelPending = PendingIntent.GetActivity(context, 101, addFuelIntent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        if (addFuelPending != null)
            views.SetOnClickPendingIntent(Resource.Id.widget_add_fuel, addFuelPending);

        mgr.UpdateAppWidget(widgetId, views);
    }
}
