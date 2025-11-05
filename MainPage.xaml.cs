using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Primitives;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Networking; // for Connectivity, NetworkAccess
using Microsoft.Maui.Devices; // for DeviceDisplay
using Microsoft.Maui.Layouts; // for AbsoluteLayoutFlags
using System;
using System.Threading.Tasks;
using System.Diagnostics;

namespace Everlook_M
{
    public partial class MainPage : ContentPage
    {
        System.Timers.Timer? _sleepTimer;
        DateTime? _sleepUntil;
        bool _isPlaying;

        //连接中标记：共享给所有平台，避免 CS0103
        bool _isConnecting = false;

        // 电台列表和当前索引
        readonly (string Image, string Stream)[] _stations = new[]
        {
            ("toppic.png", "https://sgradio.turtle-music.org/stream"),
            ("jpradio.png", "https://mtist.as.smartstream.ne.jp/30050/livestream/playlist.m3u8"),
            ("drp3radio.png", "https://live-icy.dr.dk/A/A03H.mp3"),
            // 可在此添加更多电台，如 ("other.png", "http://other/stream.m3u8")
        };
        int _currentStationIndex =0;

        //预定与睡眠相关字段（补齐缺失，修复 CS0103）
        System.Timers.Timer? _scheduleTimer;
        DateTime? _scheduleAt;
        int _scheduledPlayMinutes =0; //预定触发后播放时长（分钟，0不限）

        string? _sleepCountdownText;
        string? _scheduleCountdownText;
        System.Timers.Timer? _countdownToggleTimer;
        bool _displaySleepCountdown = true;

        // Add at fields section
        bool _isRetuning = false;

        // 新增：HLS失败重试计数（修复 CS0103）
        int _failRetry =0;
        const int FailRetryMax =3;

        // 新机制：状态驱动缓冲判定所需字段
        DateTime _lastProgressAt = DateTime.MinValue; // 最近一次监测到 Position 推进的时间
        DateTime? _bufferingSince = null; //进入 Buffering 的起始时间（兼容老逻辑，不再用于触发）
        const int BufferingTimeoutSec =25; // MP3/ICY 持续缓冲阈值
        const int StalledTimeoutSec =20; // MP3/ICY Playing 下进度未推进阈值
        const int HlsBufferingTimeoutSec =45; // HLS 使用更长阈值
        const bool UsePositionStallForMp3 = false; // 默认忽略 MP3 的 Position 停滞判定

        // 连续缓冲累计判定
        DateTime? _bufferingSampleStart = null; // 连续Buffering开始时间
        DateTime? _playingSince = null; // 连续Playing开始时间
        const int BufferingMinSampleSec =3; // 小于该时长的短促缓冲忽略
        const int PlayStableResetSec =2; // 连续播放超过该时长则重置缓冲累计

        // 重连控制：热身窗口、冷却与退避
        DateTime? _warmUpUntil = null; // 播放活跃后热身期内不判定卡死
        DateTime? _reconnCooldownUntil = null; // 成功后冷却时间内不触发重连
        DateTime _lastReconnectAt = DateTime.MinValue; // 上次重连触发时间（去抖）
        int _reconnectAttempts =0; // 连续重连计数（退避）
        const int WarmUpSeconds =8;
        const int ReconnectCooldownSec =30;
        const int ReconnectDebounceSec =15;
        const int BackoffBaseSec =2; //2,4,8,16,30s...
        const int BackoffMaxSec =30;

        // 根据当前电台流判断是否 HLS(.m3u8)
        bool IsHlsCurrent()
        {
            try
            {
                var url = _stations[_currentStationIndex].Stream;
                return url?.IndexOf(".m3u8", StringComparison.OrdinalIgnoreCase) >=0;
            }
            catch { return false; }
        }

        public MainPage()
        {
            InitializeComponent();
            // 将背景画刷在代码中绑定，避免 XAML 编译器时序问题
            this.SetDynamicResource(VisualElement.BackgroundProperty, "BlackGradient");
            _isPlaying = false;
            UpdateStatus("准备就绪");
            UpdateNotification("Welcome to Everlook Radio!");
            SetPlayShape();
        }

        void UpdateStatus(string text) => MainThread.BeginInvokeOnMainThread(() => StatusLabel.Text = text);

        void SetPlayShape()
        {
            if (PlayPauseImage == null) return;
            PlayPauseImage.Source = "play.png";
            PlayPauseImage.Rotation =0;
            PlayPauseImage.Opacity =1;
            PlayPauseImage.IsVisible = true;
            //允许点击
            PlayPauseImage.IsEnabled = true;
        }

        void SetStopShape()
        {
            if (PlayPauseImage == null) return;
            PlayPauseImage.Source = "stop.png";
            PlayPauseImage.Rotation =0;
            PlayPauseImage.Opacity =1;
            PlayPauseImage.IsVisible = true;
            //允许点击（停止图标可继续点击以播放/暂停）
            PlayPauseImage.IsEnabled = true;
        }

        void SetLoadingShape()
        {
            if (PlayPauseImage == null) return;
            PlayPauseImage.Source = "load.png";
            PlayPauseImage.Rotation =0;
            PlayPauseImage.Opacity =1;
            PlayPauseImage.IsVisible = true;
            // 禁用点击，在连接/重连中不可点击
            PlayPauseImage.IsEnabled = false;
            PlayPauseImage.Opacity = 0.5;
            _isConnecting = true;
            StartLoadingAnimation();
        }

        CancellationTokenSource? _loadingAnimToken;

        void StartLoadingAnimation()
        {
            _loadingAnimToken?.Cancel();
            _loadingAnimToken = new CancellationTokenSource();
            var token = _loadingAnimToken.Token;
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                try
                {
                    if (PlayPauseImage == null) return;
                    PlayPauseImage.Rotation =0;
                    while (!token.IsCancellationRequested && PlayPauseImage != null)
                    {
                        await PlayPauseImage.RotateTo(360,800, Easing.Linear);
                        if (token.IsCancellationRequested || PlayPauseImage == null) break;
                        PlayPauseImage.Rotation =0;
                    }
                }
                catch { /* ignore */ }
            });
        }

        void StopLoadingAnimation()
        {
            _loadingAnimToken?.Cancel();
            _loadingAnimToken = null;
            if (PlayPauseImage != null)
            {
                PlayPauseImage.Rotation =0;
                PlayPauseImage.CancelAnimations();
            }
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            // Set initial icon and make sure button visible
            try
            {
                TopPicImage.Source = _stations[_currentStationIndex].Image;
                if (PlayPauseImage != null)
                {
                    PlayPauseImage.Source = "play.png";
                    PlayPauseImage.Rotation =0;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("OnAppearing error: " + ex);
            }

            //订阅方向变化
            DeviceDisplay.MainDisplayInfoChanged += OnDisplayInfoChanged;
            // 初次进入时也调整一次
            AdjustForOrientation(DeviceDisplay.MainDisplayInfo);
        }

        protected override void OnDisappearing()
        {
            base.OnDisappearing();
            DeviceDisplay.MainDisplayInfoChanged -= OnDisplayInfoChanged;
        }

        void OnDisplayInfoChanged(object? sender, DisplayInfoChangedEventArgs e)
        {
            AdjustForOrientation(e.DisplayInfo);
        }

        void AdjustForOrientation(DisplayInfo info)
        {
            var isLandscape = info.Orientation == DisplayOrientation.Landscape;
            if (PlayOverlay == null || TopPicImage == null) return;

            // Reset any Grid placement first
            Grid.SetColumn(TopPicImage,0);
            Grid.SetColumnSpan(TopPicImage, isLandscape ?1 :2);

            if (!isLandscape)
            {
                //竖屏：恢复原中心位置
                AbsoluteLayout.SetLayoutBounds(PlayOverlay, new Rect(0.5,0.5,180,180));
                AbsoluteLayout.SetLayoutFlags(PlayOverlay, AbsoluteLayoutFlags.PositionProportional);
                TopPicImage.Margin = new Thickness(0,38,0,0);
                TopPicImage.HorizontalOptions = LayoutOptions.Center;
                TopPicImage.VerticalOptions = LayoutOptions.Start;
                TopPicImage.HeightRequest =180;
                return;
            }

            // 横屏（车机模式需求）：
            //1) TopPic 缩小到原来的2/3，并放在左侧横线（左列）上方中间
            TopPicImage.Margin = new Thickness(0,10,0,0);
            TopPicImage.HorizontalOptions = LayoutOptions.Center;
            TopPicImage.VerticalOptions = LayoutOptions.Start;
            TopPicImage.HeightRequest =120; //180 的2/3

            //2) 播放按钮向右移动3 个位置，再向上1 个位置，近似为右侧正中间
            // 使用比例坐标：屏幕横向分三部分，按钮在右侧上方空位的中间
            //取右列靠中上方，大致 (0.83,0.33)
            AbsoluteLayout.SetLayoutBounds(PlayOverlay, new Rect(0.83,0.33,180,180));
            AbsoluteLayout.SetLayoutFlags(PlayOverlay, AbsoluteLayoutFlags.PositionProportional);
        }

        // Update UpdateStation to fully reset and avoid spinner during retune
        void UpdateStation()
        {
            _isRetuning = true;
            var station = _stations[_currentStationIndex];
            TopPicImage.Source = station.Image;
            try { Player.Stop(); } catch { }
            Player.Source = null;
            StopStreamCheck();
            StopLoadingAnimation();
            _isConnecting = false;
            _isPlaying = false;
            SetPlayShape();
            PlayPauseImage.IsEnabled = true;
            _playingTcs?.TrySetCanceled();
            UpdateStatus($"已切换到电台 {_currentStationIndex +1}");
            UpdateNotification($"已切换到电台 {_currentStationIndex +1}");
            SleepCountdownLabel.Text = "";
        }

        void OnTopPicSwipedLeft(object sender, SwipedEventArgs e)
        {
            if (_stations.Length <=1) return;
            _currentStationIndex = (_currentStationIndex +1) % _stations.Length;
            UpdateStation();
        }

        void OnTopPicSwipedRight(object sender, SwipedEventArgs e)
        {
            if (_stations.Length <=1) return;
            _currentStationIndex = (_currentStationIndex -1 + _stations.Length) % _stations.Length;
            UpdateStation();
        }

        // 新增：标记是否由重连触发
        bool _wasReconnecting = false;
        // 播放开始信号（由 MediaElement StateChanged: Playing触发）
        TaskCompletionSource<bool>? _playingTcs;

        // Clear retuning flag when user begins a new play
        async void OnPlayStopTapped(object sender, EventArgs e)
        {
            if (Player == null)
            {
                UpdateStatus("播放器未初始化");
                return;
            }

            if (!_isPlaying && !_isConnecting)
            {
                _isRetuning = false;
                //进入加载态：load.png + 转圈
                _isConnecting = true;
                _wasReconnecting = false;
                SetLoadingShape();
                UpdateStatus("正在连接...");
                UpdateNotification("正在连接...");

                await Task.Yield();
                await Task.Delay(50);
                try
                {
                    Player.Volume = (double)VolumeSlider.Value;
                    var streamUrl = _stations[_currentStationIndex].Stream;
                    Player.Source = MediaSource.FromUri(new Uri(streamUrl));
                    Player.Play();

                    _playingTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    _ = Task.Run(async () =>
                    {
                        var completed = await Task.WhenAny(_playingTcs.Task, Task.Delay(TimeSpan.FromSeconds(15)));
                        if (completed == _playingTcs.Task && _playingTcs.Task.Result)
                        {
                            MainThread.BeginInvokeOnMainThread(() => OnPlaybackBecameActive(_wasReconnecting));
                        }
                    });

                    StartStreamCheck();
                }
                catch (Exception ex)
                {
                    _isConnecting = false;
                    UpdateStatus("播放失败");
                    UpdateNotification("播放失败");
                    System.Diagnostics.Debug.WriteLine(ex);
                    StopLoadingAnimation();
                    SetPlayShape();
                }
            }
            else if (_isConnecting)
            {
                //连接中，忽略点击
                return;
            }
            else
            {
                // 停止：结束数据流
                StopPlayback();
            }
        }

        // 自动重连相关字段
        TimeSpan _lastPosition = TimeSpan.Zero;
        int _noProgressCount =0;
        System.Timers.Timer? _streamCheckTimer;
        const int MaxNoProgressCount =3; // 连续3次无进度
        const int StreamCheckIntervalMs =5000; //5秒

        void StartStreamCheck()
        {
            StopStreamCheck();
            _lastPosition = Player?.Position ?? TimeSpan.Zero;
            _lastProgressAt = DateTime.UtcNow; // 初始化最近进度推进时间
            _noProgressCount =0;
            _streamCheckTimer = new System.Timers.Timer(StreamCheckIntervalMs); // 每5秒检测
            _streamCheckTimer.Elapsed += (s, e) => MainThread.BeginInvokeOnMainThread(CheckStreamProgress);
            _streamCheckTimer.Start();
        }

        void StopStreamCheck()
        {
            _streamCheckTimer?.Stop();
            _streamCheckTimer?.Dispose();
            _streamCheckTimer = null;
        }

        void CheckStreamProgress()
        {
            // 新机制：状态驱动 + 时间阈值（连续缓冲累计）
            if (Player == null) { StopStreamCheck(); return; }

            var now = DateTime.UtcNow;
            var state = Player.CurrentState;
            var pos = Player.Position;
            var isHls = IsHlsCurrent();
            var bufThreshold = isHls ? HlsBufferingTimeoutSec : BufferingTimeoutSec;

            //记录连续Playing开始时间
            if (state == MediaElementState.Playing)
            {
                if (_playingSince == null) _playingSince = now;
            }
            else
            {
                _playingSince = null;
            }

            //进入播放活跃（Position 推进）
            if (pos > _lastPosition)
            {
                _lastPosition = pos;
                _lastProgressAt = now;
                if (_isConnecting || _wasReconnecting || !_isPlaying)
                {
                    OnPlaybackBecameActive(_wasReconnecting);
                }
            }

            //仍在连接中：等待进入活跃
            if (_isConnecting)
                return;

            if (!_isPlaying)
            {
                StopStreamCheck();
                return;
            }

            // 音频优先：若静音计时已开始，则优先等待静音看门狗的判定，暂缓其他判定
            if (_silenceSince.HasValue)
            {
                return;
            }

            // 连续播放达到稳定阈值，清零缓冲累计
            if (_playingSince.HasValue && (now - _playingSince.Value).TotalSeconds >= PlayStableResetSec)
            {
                _bufferingSampleStart = null;
            }

            // Buffering/Opening -> 累计连续缓冲
            if (state == MediaElementState.Buffering || state == MediaElementState.Opening)
            {
                _bufferingSampleStart ??= now; //起点
                var dur = now - _bufferingSampleStart.Value;
                if (dur.TotalSeconds >= bufThreshold && dur.TotalSeconds >= BufferingMinSampleSec)
                {
                    _bufferingSampleStart = null; // 重置，以便下一轮统计
                    TriggerReconnect("正在缓冲...");
                }
                return;
            }
            else
            {
                // 离开缓冲时若未达到最小时长，忽略并清零累计
                _bufferingSampleStart = null;
            }

            // 对非HLS可选的Position停滞判定（默认关闭）
            if (!isHls && UsePositionStallForMp3 && state == MediaElementState.Playing)
            {
                if ((now - _lastProgressAt).TotalSeconds >= StalledTimeoutSec)
                {
                    TriggerReconnect("正在缓冲...");
                    return;
                }
            }
        }

        //统一的重连入口
        void TriggerReconnect(string message)
        {
            // 热身期内不重连
            if (_warmUpUntil > DateTime.UtcNow) return;
            // 冷却期内不重连
            if (_reconnCooldownUntil > DateTime.UtcNow) return;
            // 去抖：距离上次重连过短
            if ((DateTime.UtcNow - _lastReconnectAt).TotalSeconds < ReconnectDebounceSec) return;

            _lastReconnectAt = DateTime.UtcNow;
            _wasReconnecting = true;
            _isConnecting = true;
            UpdateStatus(message);
            UpdateNotification(message);
            SleepCountdownLabel.Text = message;
            SetLoadingShape();
            try
            {
                Player.Stop();
                Player.Source = null;
                var streamUrl = _stations[_currentStationIndex].Stream;
                Player.Source = MediaSource.FromUri(new Uri(streamUrl));
                Player.Play();
                _isPlaying = false; // 等待再次变为活跃
                _lastPosition = TimeSpan.Zero;
                _lastProgressAt = DateTime.UtcNow;
            }
            catch { }
            _noProgressCount =0;
        }

        void OnMediaOpened(object sender, EventArgs e)
        {
            Debug.WriteLine("MediaOpened event fired");
        }

        // 捕获更详细的错误并尝试自动恢复（HLS优先）
        void OnMediaFailed(object sender, MediaFailedEventArgs e)
        {
            _isConnecting = false;
            _isPlaying = false;
            var err = e?.ErrorMessage;
            Debug.WriteLine($"MediaFailed: {err}");
            UpdateStatus(string.IsNullOrWhiteSpace(err) ? "连接失败" : $"连接失败：{err}");
            UpdateNotification("暂停");
            SetPlayShape();
            StopLoadingAnimation();
            SleepCountdownLabel.Text = string.Empty;
            StopStreamCheck();
            StopSilenceMonitor();

            // HLS 自动重试
            _ = TryRecoverFromFailureAsync(err);
        }

        async Task TryRecoverFromFailureAsync(string? reason)
        {
            // 无网络则不重试
            try { if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet) return; } catch { }
            if (!IsHlsCurrent()) return;
            if (_failRetry >= FailRetryMax) { Debug.WriteLine("Recover: reached max retries"); return; }
            _failRetry++;
            var backoff = Math.Min(BackoffBaseSec * (1 << (_failRetry -1)), BackoffMaxSec);
            UpdateStatus($"连接异常，重试({_failRetry}/{FailRetryMax})...");
            UpdateNotification($"重试({_failRetry})");
            SetLoadingShape();
            await Task.Delay(TimeSpan.FromSeconds(backoff));
            try
            {
                var url = _stations[_currentStationIndex].Stream;
                Player.Source = MediaSource.FromUri(new Uri(url));
                _wasReconnecting = true;
                _isConnecting = true;
                Player.Play();
                StartStreamCheck();
            }
            catch (Exception ex)
            {
                Debug.WriteLine("Recover failed: " + ex.Message);
            }
        }

        // Ensure after becoming active we reset retry counter
        void OnPlaybackBecameActive(bool fromReconnect)
        {
            _isConnecting = false;
            _isPlaying = true;
            _wasReconnecting = false;
            _failRetry =0; // reset failure retry counter
            StopLoadingAnimation();
            SetStopShape();
            PlayPauseImage.IsEnabled = true;
            SleepCountdownLabel.Text = string.Empty;
            _lastPosition = Player?.Position ?? TimeSpan.Zero;
            _lastProgressAt = DateTime.UtcNow;
            _bufferingSince = null;
            // 播放按钮为 STOP 时状态文字显示“正在播放”
            UpdateStatus("正在播放");
            UpdateNotification("正在播放");
            //进入热身窗口
            _warmUpUntil = DateTime.UtcNow.AddSeconds(WarmUpSeconds);
            // 重置重连退避与设置冷却窗口
            _reconnectAttempts =0;
            _reconnCooldownUntil = DateTime.UtcNow.AddSeconds(ReconnectCooldownSec);
            // 启动静音监控
            StartSilenceMonitor();
        }

        private void OnVolumeChanged(object sender, ValueChangedEventArgs e)
        {
            if (Player != null)
                Player.Volume = e.NewValue;
        }
        // 在共享代码中声明可选的平台通知更新方法：
        // Android 下有实现，其它平台无实现时，调用将被编译器移除。
        partial void UpdateNotification(string state);

        // Adjust event handler signatures to match MAUI EventHandler patterns
        private void OnSleepClicked(object sender, EventArgs e)
        {
            _ = HandleSleepClickedAsync();
        }

        // 更新睡眠倒计时文本并触发显示
        void UpdateSleepCountdown()
        {
            if (_sleepUntil is null)
            {
                _sleepCountdownText = string.Empty;
                UpdateCountdownDisplay();
                return;
            }
            var remaining = _sleepUntil.Value - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                _sleepTimer?.Stop();
                _sleepTimer?.Dispose();
                _sleepTimer = null;
                _sleepUntil = null;
                _sleepCountdownText = string.Empty;
                if (_isPlaying)
                {
                    Player.Pause();
                    _isPlaying = false;
                    UpdateStatus("睡眠暂停");
                    UpdateNotification("睡眠暂停");
                    SetPlayShape();
                }
                UpdateCountdownDisplay();
                return;
            }
            _sleepCountdownText = $"睡眠倒计时：{(int)remaining.TotalMinutes:D2}:{remaining.Seconds:D2}";
            UpdateCountdownDisplay();
        }

        private async Task HandleSleepClickedAsync()
        {
            // 使用系统原生弹窗（DisplayActionSheet）
            string? action = await DisplayActionSheet("睡眠定时", "取消睡眠", null, "10分钟", "20分钟", "30分钟", "1小时", "自定义");
            if (string.IsNullOrEmpty(action) || action == "取消睡眠")
            {
                _sleepTimer?.Stop();
                _sleepTimer?.Dispose();
                _sleepTimer = null;
                _sleepUntil = null;
                SleepCountdownLabel.Text = string.Empty;
                ShowTemporaryStatus("已取消睡眠");
                return;
            }

            TimeSpan duration = action switch
            {
                "10分钟" => TimeSpan.FromMinutes(10),
                "20分钟" => TimeSpan.FromMinutes(20),
                "30分钟" => TimeSpan.FromMinutes(30),
                "1小时" => TimeSpan.FromHours(1),
                "自定义" => await PromptCustom(),
                _ => TimeSpan.Zero
            };
            if (duration <= TimeSpan.Zero)
                return;

            _sleepUntil = DateTime.UtcNow + duration;
            _sleepTimer?.Stop();
            _sleepTimer?.Dispose();
            _sleepTimer = new System.Timers.Timer(500);
            _sleepTimer.Elapsed += (s, _) => MainThread.BeginInvokeOnMainThread(() => UpdateSleepCountdown_Internal());
            _sleepTimer.Start();
            UpdateSleepCountdown_Internal();
        }

        private void OnScheduleClicked(object sender, EventArgs e)
        {
            _ = HandleScheduleClickedAsync();
        }

        private async Task HandleScheduleClickedAsync()
        {
            // 增加取消预定入口
            string? manage = await DisplayActionSheet("预定模式", "关闭", null, "设置预定", "取消预定");
            if (string.IsNullOrEmpty(manage) || manage == "关闭") return;
            if (manage == "取消预定") { CancelSchedule(); return; }

            //设置预定
            string? hourStr = await DisplayPromptAsync("预定模式", "输入小时(0-23)", initialValue: DateTime.Now.Hour.ToString());
            if (!int.TryParse(hourStr, out int hour) || hour <0 || hour >23) return;
            string? minuteStr = await DisplayPromptAsync("预定模式", "输入分钟(0-59)", initialValue: DateTime.Now.Minute.ToString());
            if (!int.TryParse(minuteStr, out int minute) || minute <0 || minute >59) return;
            //选择播放时长（分钟，0 不限时）
            string? durStr = await DisplayPromptAsync("预定模式", "播放时长(分钟，0不限)", initialValue: "0");
            if (!int.TryParse(durStr, out _scheduledPlayMinutes) || _scheduledPlayMinutes <0)
            {
                _scheduledPlayMinutes =0;
            }

            var nowLocal = DateTime.Now;
            var targetLocal = new DateTime(nowLocal.Year, nowLocal.Month, nowLocal.Day, hour, minute,0);
            if (targetLocal <= nowLocal) targetLocal = targetLocal.AddDays(1); // 已过，则约到明天
            _scheduleAt = targetLocal.ToUniversalTime();

            _scheduleTimer?.Stop();
            _scheduleTimer?.Dispose();
            _scheduleTimer = new System.Timers.Timer(1000);
            _scheduleTimer.Elapsed += (s, _) => MainThread.BeginInvokeOnMainThread(() => CheckSchedule());
            _scheduleTimer.Start();

            UpdateStatus($"已预定：{targetLocal:HH:mm}");
            UpdateNotification($"已预定：{targetLocal:HH:mm}");
            _scheduleCountdownText = $"预定 {targetLocal:HH:mm} 倒计时：--:--";
            UpdateCountdownDisplay();
        }

        // 异步获取自定义睡眠分钟数
        async Task<TimeSpan> PromptCustom()
        {
            string? minutesStr = await DisplayPromptAsync("自定义", "输入分钟数", initialValue: "15");
            if (int.TryParse(minutesStr, out int mins) && mins >0)
                return TimeSpan.FromMinutes(mins);
            return TimeSpan.Zero;
        }

        // 更新睡眠倒计时文本并触发显示（重复定义改名以消除冲突）
        void UpdateSleepCountdown_Internal()
        {
            if (_sleepUntil is null)
            {
                _sleepCountdownText = string.Empty;
                UpdateCountdownDisplay();
                return;
            }
            var remaining = _sleepUntil.Value - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                _sleepTimer?.Stop();
                _sleepTimer?.Dispose();
                _sleepTimer = null;
                _sleepUntil = null;
                _sleepCountdownText = string.Empty;
                if (_isPlaying)
                {
                    Player.Pause();
                    _isPlaying = false;
                    UpdateStatus("睡眠暂停");
                    UpdateNotification("睡眠暂停");
                    SetPlayShape();
                }
                UpdateCountdownDisplay();
                return;
            }
            _sleepCountdownText = $"睡眠倒计时：{(int)remaining.TotalMinutes:D2}:{remaining.Seconds:D2}";
            UpdateCountdownDisplay();
        }

        //预定检查逻辑：到点自动播放
        void CheckSchedule()
        {
            if (_scheduleAt is null)
            {
                _scheduleCountdownText = string.Empty;
                UpdateCountdownDisplay();
                return;
            }
            var remaining = _scheduleAt.Value - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                _scheduleTimer?.Stop();
                _scheduleTimer?.Dispose();
                _scheduleTimer = null;
                var startedAtLocal = _scheduleAt.Value.ToLocalTime();
                _scheduleAt = null;
                _scheduleCountdownText = string.Empty;
                if (!_isPlaying)
                {
                    try
                    {
                        SetLoadingShape();
                        UpdateStatus($"预定到时（{startedAtLocal:HH:mm}），正在播放...");
                        var streamUrl = _stations[_currentStationIndex].Stream;
                        Player.Source = MediaSource.FromUri(new Uri(streamUrl));
                        Player.Play();
                        if (_scheduledPlayMinutes >0)
                        {
                            _sleepUntil = DateTime.UtcNow + TimeSpan.FromMinutes(_scheduledPlayMinutes);
                            _sleepTimer?.Stop();
                            _sleepTimer?.Dispose();
                            _sleepTimer = new System.Timers.Timer(500);
                            _sleepTimer.Elapsed += (s, _) => MainThread.BeginInvokeOnMainThread(() => UpdateSleepCountdown_Internal());
                            _sleepTimer.Start();
                            UpdateSleepCountdown_Internal();
                            UpdateNotification($"已启动睡眠{_scheduledPlayMinutes}分钟");
                            _scheduledPlayMinutes =0;
                        }
                    }
                    catch { SetPlayShape(); }
                }
                UpdateCountdownDisplay();
                return;
            }
            var targetLocal = _scheduleAt.Value.ToLocalTime();
            _scheduleCountdownText = $"预定 {targetLocal:HH:mm} 倒计时：{(int)remaining.TotalMinutes:D2}:{remaining.Seconds:D2}";
            UpdateCountdownDisplay();
        }

        // 倒计时显示复用与切换
        void EnsureCountdownToggleTimer()
        {
            if (_sleepUntil != null && _scheduleAt != null)
            {
                if (_countdownToggleTimer == null)
                {
                    _countdownToggleTimer = new System.Timers.Timer(5000);
                    _countdownToggleTimer.Elapsed += (s, e) => MainThread.BeginInvokeOnMainThread(() =>
                    {
                        _displaySleepCountdown = !_displaySleepCountdown;
                        UpdateCountdownDisplay();
                    });
                    _countdownToggleTimer.Start();
                }
            }
            else
            {
                StopCountdownToggleTimer();
            }
        }

        void StopCountdownToggleTimer()
        {
            _countdownToggleTimer?.Stop();
            _countdownToggleTimer?.Dispose();
            _countdownToggleTimer = null;
            _displaySleepCountdown = true;
        }

        void UpdateCountdownDisplay()
        {
            if (_sleepUntil == null && _scheduleAt == null)
            {
                SleepCountdownLabel.Text = string.Empty;
                StopCountdownToggleTimer();
                return;
            }
            if (_sleepUntil != null && _scheduleAt != null)
            {
                EnsureCountdownToggleTimer();
                SleepCountdownLabel.Text = _displaySleepCountdown ? (_sleepCountdownText ?? string.Empty)
                : (_scheduleCountdownText ?? string.Empty);
                return;
            }
            StopCountdownToggleTimer();
            SleepCountdownLabel.Text = _sleepUntil != null
            ? (_sleepCountdownText ?? string.Empty)

            : (_scheduleCountdownText ?? string.Empty);
        }

        // MediaElement 状态变化：使用正确签名匹配 XAML事件绑定
        private void OnMediaStateChanged(object sender, MediaStateChangedEventArgs e)
        {
            try
            {
                if (_isRetuning) return;
                var state = e.NewState; // CommunityToolkit.Maui.Core.Primitives.MediaElementState
                if (state == MediaElementState.Playing)
                {
                    _bufferingSince = null; // 离开缓冲
                    // 播放器报告已播放：若处于连接/重连或尚未标记播放，则立即切到 STOP 并停止转圈
                    if (_isConnecting || _wasReconnecting || !_isPlaying)
                    {
                        OnPlaybackBecameActive(_wasReconnecting);
                    }
                    _playingTcs?.TrySetResult(true);
                }
                else if (state == MediaElementState.Buffering || state == MediaElementState.Opening)
                {
                    _bufferingSince ??= DateTime.UtcNow; //记录缓冲开始时间
                }
                else if (state == MediaElementState.Stopped || state == MediaElementState.Paused)
                {
                    _playingTcs?.TrySetCanceled();
                }
                //其它状态忽略
            }
            catch { }
        }

        // 根据播放器当前状态恢复状态文案
        void UpdateStatusToCurrent()
        {
            var state = Player?.CurrentState ?? MediaElementState.None;
            string text = state switch
            {
                MediaElementState.Playing => "正在播放",
                MediaElementState.Buffering or MediaElementState.Opening => "正在缓冲...",
                MediaElementState.Paused => "暂停",
                MediaElementState.Stopped => "已停止",
                _ => _isConnecting ? "正在连接..." : (_isPlaying ? "正在播放" : "已停止")
            };
            UpdateStatus(text);
            UpdateNotification(text);
        }

        // 显示临时状态，延时后恢复为当前状态（仅当期间未被其它状态覆盖）
        void ShowTemporaryStatus(string text, int milliseconds =5000)
        {
            UpdateStatus(text);
            UpdateNotification(text);
            var expected = text;
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(milliseconds);
                    MainThread.BeginInvokeOnMainThread(() =>
                    {
                        if (StatusLabel != null && StatusLabel.Text == expected)
                        {
                            UpdateStatusToCurrent();
                        }
                    });
                }
                catch { }
            });
        }

        //取消预定：清理并提示
        void CancelSchedule()
        {
            _scheduleTimer?.Stop();
            _scheduleTimer?.Dispose();
            _scheduleTimer = null;
            _scheduleAt = null;
            _scheduleCountdownText = string.Empty;
            UpdateCountdownDisplay();
            ShowTemporaryStatus("已取消预定");
        }

        // 停止播放并清理状态（供按钮和内部复用）
        void StopPlayback()
        {
            try
            {
                Player.Stop();
                Player.Source = null;
            }
            catch { }

            _isPlaying = false;
            _isConnecting = false;
            _failRetry =0; // 重置失败重试计数

            StopStreamCheck();
            StopLoadingAnimation();
            SetPlayShape();
            UpdateStatus("已停止");
            UpdateNotification("已停止");
            SleepCountdownLabel.Text = string.Empty;
            // 停止静音监控
            StopSilenceMonitor();
        }

        // 静音监控（音频看门狗）
        System.Timers.Timer? _silenceTimer;
        DateTime? _silenceSince;
        const double SilenceRmsThreshold =0.01; //近似无声阈值（0~1）
        const int SilenceTimeoutSec =10; // 连续无声超时
        const int SilenceSampleIntervalMs =1000; //1秒采样

        void StartSilenceMonitor()
        {
         StopSilenceMonitor();
         _silenceSince = null;
         _silenceTimer = new System.Timers.Timer(SilenceSampleIntervalMs);
         _silenceTimer.Elapsed += (s, e) => MainThread.BeginInvokeOnMainThread(CheckSilence);
         _silenceTimer.Start();
        }

        void StopSilenceMonitor()
        {
         _silenceTimer?.Stop();
         _silenceTimer?.Dispose();
         _silenceTimer = null;
         _silenceSince = null;
        }

        void CheckSilence()
        {
         if (!_isPlaying || _isConnecting) return;
         // 热身窗口内不判定
         if (_warmUpUntil.HasValue && DateTime.UtcNow < _warmUpUntil.Value) return;

         // 播放器音量过低时忽略（用户主动静音）
         if (Player?.Volume <=0.05) { _silenceSince = null; return; }

         double rms;
         bool ok = false;
#if ANDROID
         ok = AndroidAudioProbe.TryReadOutputRms(out rms);
#else
         rms =1.0; //其它平台默认视为有声，避免误判
#endif
         if (!ok) return; // 平台不支持或读取失败则跳过

         if (rms < SilenceRmsThreshold)
         {
         _silenceSince ??= DateTime.UtcNow;
         var dur = DateTime.UtcNow - _silenceSince.Value;
         if (dur.TotalSeconds >= SilenceTimeoutSec)
         {
         _silenceSince = null;
         TriggerReconnect("音频中断，正在重连...");
         }
         }
         else
         {
         _silenceSince = null; // 一旦恢复有声立即清零
         }
        }

        void OnMediaEnded(object sender, EventArgs e)
        {
            _isPlaying = false;
            UpdateStatus("暂停");
            UpdateNotification("暂停");
            SetPlayShape();
            StopLoadingAnimation();
            StopStreamCheck();
            // 停止静音监控
            StopSilenceMonitor();
        }
    }
}