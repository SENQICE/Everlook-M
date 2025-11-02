using Android.Content;
using Microsoft.Maui;
using Microsoft.Maui.ApplicationModel;
using System;
using System.Threading.Tasks;

namespace Everlook_M;

public partial class MainPage
{
    partial void UpdateNotification(string state)
    {
#if ANDROID
        var ctx = Microsoft.Maui.ApplicationModel.Platform.AppContext;
        Everlook_M.RadioForegroundService.Update(ctx, state);
#endif
    }
}
