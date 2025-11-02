using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Controls;
using System;
using System.Threading.Tasks;

namespace Everlook_M
{
    public partial class SleepTimerPopup : Popup
    {
        public string? Result { get; private set; }
        public bool IsOpen { get; private set; }

        public event EventHandler<string?>? OptionSelected;
        private readonly TaskCompletionSource<string?> _tcs;

        public SleepTimerPopup()
        {
            InitializeComponent();
            _tcs = new TaskCompletionSource<string?>();
        }

        public Task<string?> WaitForResultAsync() => _tcs.Task;

        void OnOptionClicked(object sender, EventArgs e)
        {
            if (sender is Button btn)
            {
                Result = btn.Text;
                OptionSelected?.Invoke(this, Result);
                _tcs.TrySetResult(Result);
                this.IsOpen = false; //关闭弹窗（使用 Popup 基类的 IsOpen）
            }
        }

        void OnCancelClicked(object sender, EventArgs e)
        {
            Result = "取消睡眠";
            OptionSelected?.Invoke(this, Result);
            _tcs.TrySetResult(Result);
            this.IsOpen = false; //关闭弹窗（使用 Popup 基类的 IsOpen）
        }
    }
}