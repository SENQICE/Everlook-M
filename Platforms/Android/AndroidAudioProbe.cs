using Android.Media;
using Android.Media.Audiofx;
using System;

namespace Everlook_M
{
 //读取系统混音输出RMS（可用性依设备/ROM），失败则返回 false
 internal static class AndroidAudioProbe
 {
 static Visualizer? _visualizer;
 static readonly object _lock = new();

 public static bool TryReadOutputRms(out double rms)
 {
 rms =0;
 try
 {
 lock (_lock)
 {
 if (_visualizer == null)
 {
 _visualizer = new Visualizer(0);
 var range = Visualizer.GetCaptureSizeRange();
 var capture = range != null && range.Length >1 ? range[1] :256;
 _visualizer.SetCaptureSize(capture);
 _visualizer.SetScalingMode(VisualizerScalingMode.AsPlayed);
 _visualizer.SetEnabled(true);
 }
 if (_visualizer == null) return false;
 if (!_visualizer.Enabled) _visualizer.SetEnabled(true);

 var size = _visualizer.CaptureSize;
 if (size <=0) return false;
 var buffer = new byte[size];
 var status = _visualizer.GetWaveForm(buffer);
 if (status != VisualizerStatus.Success) return false;

 double sum =0;
 int n =0;
 for (int i =0; i < buffer.Length; i++)
 {
 //0..255 中心在128
 double v = (buffer[i] -128) /128.0;
 sum += v * v;
 n++;
 }
 if (n ==0) return false;
 rms = Math.Sqrt(sum / n);
 return true;
 }
 }
 catch
 {
 return false;
 }
 }

 public static void Dispose()
 {
 lock (_lock)
 {
 try
 {
 if (_visualizer != null)
 {
 _visualizer.SetEnabled(false);
 _visualizer.Release();
 _visualizer.Dispose();
 _visualizer = null;
 }
 }
 catch { }
 }
 }
 }
}
