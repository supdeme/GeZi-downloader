using System;
using System.Threading;

namespace GeZi.DownloadEngine.Framework;

public class Bandwidth
{
    private const double OneSecond = 1000; // millisecond
    private long _count;
    private int _lastSecondCheckpoint;
    private long _lastTransferredBytesCount;
    private int _speedRetrieveTime;
    public double Speed { get; private set; }
    public double AverageSpeed { get; private set; }
    public long BandwidthLimit { get; set; }

    /// <summary>界面用的**平滑速度**（最近 2 秒滑动窗口平均；2026-12-26 从 5 秒缩短，5 秒滞后太明显）。</summary>
    private readonly double[] _speedWindow = new double[2];
    private int _speedWindowCount;
    private int _speedWindowIndex;
    public double SmoothedSpeed { get; private set; }

    public Bandwidth()
    {
        BandwidthLimit = long.MaxValue;
        Reset();
    }

    /// <summary>把一个 1 秒采样喂进滑动窗口，重算平滑值。</summary>
    private void PushSpeedSample(double sample)
    {
        _speedWindow[_speedWindowIndex] = sample;
        _speedWindowIndex = (_speedWindowIndex + 1) % _speedWindow.Length;
        if (_speedWindowCount < _speedWindow.Length) _speedWindowCount++;
        double sum = 0;
        for (int i = 0; i < _speedWindowCount; i++) sum += _speedWindow[i];
        SmoothedSpeed = _speedWindowCount > 0 ? sum / _speedWindowCount : 0;
    }

    public void CalculateSpeed(long receivedBytesCount)
    {
        // 无符号差值：Environment.TickCount 是 int，约 24.9 天回绕成负数。
        int elapsedTime = unchecked((int)((uint)Environment.TickCount - (uint)_lastSecondCheckpoint)) + 1;
        receivedBytesCount = Interlocked.Add(ref _lastTransferredBytesCount, receivedBytesCount);
        double momentSpeed = receivedBytesCount * OneSecond / elapsedTime; // B/s

        if (OneSecond < elapsedTime)
        {
            Speed = momentSpeed;
            AverageSpeed = ((AverageSpeed * _count) + Speed) / (_count + 1);
            _count++;
            // 每个 1 秒检查点喂一次滑动窗口（2 秒平均），界面读 SmoothedSpeed。
            PushSpeedSample(momentSpeed);
            SecondCheckpoint();
        }

        if (momentSpeed >= BandwidthLimit)
        {
            var expectedTime = receivedBytesCount * OneSecond / BandwidthLimit;
            Interlocked.Add(ref _speedRetrieveTime, (int)expectedTime - elapsedTime);
        }
    }

    public int PopSpeedRetrieveTime()
    {
        return Interlocked.Exchange(ref _speedRetrieveTime, 0);
    }

    public void Reset()
    {
        SecondCheckpoint();
        _count = 0;
        Speed = 0;
        AverageSpeed = 0;
        for (int i = 0; i < _speedWindow.Length; i++) _speedWindow[i] = 0;
        _speedWindowCount = 0;
        _speedWindowIndex = 0;
        SmoothedSpeed = 0;
    }

    private void SecondCheckpoint()
    {
        Interlocked.Exchange(ref _lastSecondCheckpoint, Environment.TickCount);
        Interlocked.Exchange(ref _lastTransferredBytesCount, 0);
    }
}
