using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;

namespace Everlook_M
{
    [Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    public class MainActivity : MauiAppCompatActivity
    {
        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);

            // 使用深色主主题，避免白色状态栏背景
            this.SetTheme(Resource.Style.Maui_MainTheme);

            if (Window is not null)
            {
                Window.AddFlags(WindowManagerFlags.DrawsSystemBarBackgrounds);
                Window.ClearFlags(WindowManagerFlags.TranslucentStatus);
                // 设置状态栏与导航栏为纯黑
                Window.SetStatusBarColor(Android.Graphics.Color.Black);
                Window.SetNavigationBarColor(Android.Graphics.Color.Black);

                if (Build.VERSION.SdkInt >= BuildVersionCodes.M && Window.DecorView is not null)
                {
                    // 使用浅色文字图标? 对于黑色背景应使用亮色图标(取消 LightStatusBar)
                    var flags = SystemUiFlags.Visible;
                    Window.DecorView.SystemUiVisibility = (StatusBarVisibility)flags;
                }
            }
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            Everlook_M.AndroidAudioProbe.Dispose();
        }
    }
}
