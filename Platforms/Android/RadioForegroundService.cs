using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidX.Core.App;

namespace Everlook_M
{
 [Service(ForegroundServiceType = Android.Content.PM.ForegroundService.TypeMediaPlayback)]
 public class RadioForegroundService : Service
 {
 public const int NotificationId =1001;
 public const string ChannelId = "everlook_radio_channel";

 public override IBinder? OnBind(Intent? intent) => null;

 public override void OnCreate()
 {
 base.OnCreate();
 if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
 {
 var channel = new NotificationChannel(ChannelId, "Everlook Radio", NotificationImportance.Low)
 {
 Description = "Playback status"
 };
 var mgr = (NotificationManager?)GetSystemService(NotificationService);
 mgr?.CreateNotificationChannel(channel);
 }
 }

 public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
 {
 var state = intent?.GetStringExtra("state") ?? "欢迎使用 Everlook Radio";

 // 点击通知返回应用主界面，而非应用信息页
 var launchIntent = new Intent(this, typeof(MainActivity))
 .AddFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
 var pendingIntent = PendingIntent.GetActivity(this,0, launchIntent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);

 var builder = new NotificationCompat.Builder(this, ChannelId)
 .SetSmallIcon(Resource.Mipmap.appicon) // 使用应用图标
 .SetContentTitle("Everlook Radio") // 标题固定
 .SetContentText(state) // 内容显示播放状态
 .SetStyle(new NotificationCompat.BigTextStyle().BigText(state))
 .SetOngoing(true)
 .SetOnlyAlertOnce(true)
 .SetContentIntent(pendingIntent)
 .SetCategory(NotificationCompat.CategoryService)
 .SetVisibility((int)NotificationVisibility.Public)
 .SetForegroundServiceBehavior(NotificationCompat.ForegroundServiceImmediate); // 使用 AndroidX 常量

 var notification = builder.Build();
 StartForeground(NotificationId, notification);
 return StartCommandResult.Sticky;
 }

 public static void Update(Context ctx, string state)
 {
 var intent = new Intent(ctx, typeof(RadioForegroundService));
 intent.PutExtra("state", state);
 if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
 ctx.StartForegroundService(intent);
 else
 ctx.StartService(intent);
 }
 }
}
