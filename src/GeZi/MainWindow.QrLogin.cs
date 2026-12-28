// GeZi —— 多网盘下载器 (Multi-cloud downloader)

// MainWindow partial（2026-10-24）

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;   // ToggleButton（续传列表的真复选框）
using System.Windows.Data;                  // Binding（同上）
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;   // RenderTargetBitmap（主题切换的双快照）
using System.Windows.Threading;
using GeZi.Core.Api;
using GeZi.DownloadEngine;
using GeZi.Core.Models;
using GeZi.Core.Support;
using GeZi.Services;
using System.Text.RegularExpressions;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;
using SelectionMode = System.Windows.Controls.SelectionMode;
using MessageBox = System.Windows.MessageBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Run = System.Windows.Documents.Run;
using TextTrimming = System.Windows.TextTrimming;
using DiagClock = System.Diagnostics.Stopwatch;
using GeZi.Providers;
using GeZi.Providers.Quark;
using GeZi.Providers.Uc;
using GeZi.Providers.Aliyun;
using GeZi.Providers.Xunlei;
using GeZi.Providers.Shared;
using GeZi.Providers.Qr;
using ShapePath = System.Windows.Shapes.Path;   // 避免与 System.IO.Path 撞名

namespace GeZi
{
    public partial class MainWindow : Window
    {

        /// <summary>「识别二维码」——夸克分享有时只给二维码图片、不给链接。</summary>
        internal void OnScanQrClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var win = new ScanQrWindow(ApplyScannedText, Log)
                {
                    Owner = this,
                };
                win.ShowDialog();
            }
            catch (Exception ex)
            {
                Log("打开二维码识别窗口失败: " + ex.Message);
            }
        }

        /// <summary>把识别出来的文本落到界面上。</summary>
        private void ApplyScannedText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            text = text.Trim();

            try
            {
                _downloadPage.LinkBox.Text = text;
                _downloadPage.LinkBox.CaretIndex = text.Length;

                // 找分享链接并提码。
                var info = ShareUrlParser.Parse(text);
                bool looksLikeLink = !string.IsNullOrEmpty(info.PwdId);

                if (!looksLikeLink)
                {
                    // 非分享链接：只填不解析。
                    LogDetail("二维码识别为：" + text);
                    if (info.IsKouling)
                    {
                        AppDialog.Show(this,
                            "识别出的内容是一条夸克口令：\n\n" + text + "\n\n"
                            + "它不是分享链接，本工具无法直接解析。\n"
                            + "请到夸克 App 里打开它，进入分享页后点「分享」→「复制链接」，"
                            + "再把链接粘进来。",
                            "这是夸克口令", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    else
                    {
                        AppDialog.Show(this,
                            "二维码识别成功，但内容看起来不是分享链接：\n\n" + text + "\n\n" +
                            "已填进链接框，你可以自己确认一下。",
                            "识别结果", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    return;
                }

                // 分享链接→回填提取码。
                if (!string.IsNullOrEmpty(info.Passcode))
                    _downloadPage.PassBox.Text = info.Passcode;

                LogDetail("二维码识别出分享链接，开始解析…");
                OnParseClick(null, null);
            }
            catch (Exception ex)
            {
                LogDetail("处理识别结果失败: " + ex.Message);
            }
        }

        /// <summary>换目录时重置：停掉上一轮、清空待办、重置预算。</summary>
        private void ResetDirSizeScan()
        {
            try { _dirSizeCts?.Cancel(); } catch { /* Cancel 可能撞上已 Dispose 的令牌源；紧接着就 new 一个新的 CTS 并换代，旧一轮靠 _dirSizeGen 序号作废。 */ }
            _dirSizeCts = new CancellationTokenSource();
            _dirSizeQueue.Clear();
            _dirSizeBudget = DirSizeRequestBudget;
            // 旧循环因序号不符作废。
            _dirSizeGen++;
            _dirSizeCtx = null;
            _dirSizeRunning = false;
        }

        /// <summary>把当前「模式 + 账号 + 目录」拍成快照，供后台扫描比对。</summary>
        private DirSizeScanContext CaptureDirSizeContext()
        {
            return new DirSizeScanContext
            {
                Gen = _dirSizeGen,
                ShareMode = ShareMode,
                Kind = _panAccount.ActiveKind,
                PwdId = ShareMode ? (_share.PwdId ?? "") : "",
                Stoken = ShareMode ? (_share.Stoken ?? "") : "",
                AccountTag = ShareMode ? "" : DirCacheAccountTag,
            };
        }

        /// <summary>这一轮扫描的上下文是否仍然有效（模式/账号/分享都没换）。</summary>
        private bool IsDirSizeContextCurrent(DirSizeScanContext ctx)
        {
            if (ctx == null || ctx.Gen != _dirSizeGen) return false;
            if (ctx.ShareMode != ShareMode) return false;
            if (ctx.ShareMode)
            {
                return string.Equals(ctx.PwdId, _share.PwdId ?? "", StringComparison.Ordinal)
                    && string.Equals(ctx.Stoken, _share.Stoken ?? "", StringComparison.Ordinal);
            }
            return ctx.Kind == _panAccount.ActiveKind
                && string.Equals(ctx.AccountTag, DirCacheAccountTag, StringComparison.Ordinal);
        }

        /// <summary>把要算大小的目录**追加**进队列（已在缓存里的直接填上）。</summary>
        private void QueueDirSizeScan(IList<ShareFileItem> dirs)
        {
            if (dirs == null || dirs.Count == 0) return;
            foreach (var d in dirs)
            {
                if (d == null || string.IsNullOrEmpty(d.Fid)) continue;
                long cached;
                if (_dirSizeCache.TryGetValue(DirSizeKey(d.Fid), out cached))
                {
                    d.DirSize = cached;
                    continue;
                }
                if (!_dirSizeQueue.Contains(d)) _dirSizeQueue.Add(d);
            }
            if (_dirSizeRunning) return;
            var cts = _dirSizeCts;
            if (cts == null) return;
            // 分页复用上下文，仅模式变才重拍。
            if (_dirSizeCtx == null || !IsDirSizeContextCurrent(_dirSizeCtx))
                _dirSizeCtx = CaptureDirSizeContext();
            _dirSizeRunning = true;
            // 不 await。
            var ignored = DrainDirSizeQueueAsync(cts.Token, _dirSizeCtx);
        }

        // ---- 扫码登录 ----

        /// <summary>扫码登录窗口。null = 还没开过、或已经被用户关掉。</summary>
        private QrLoginWindow _qrWin;

        /// <summary>取（必要时新建并显示）扫码登录窗口。</summary>
        private QrLoginWindow EnsureQrWindow()
        {
            if (_qrWin != null) return _qrWin;

            var win = new QrLoginWindow { Owner = this };
            // 仅一按钮（GetBtn=RefreshBtn），只挂一次。
            win.RefreshBtn.Click += OnQrLogin;
            win.Closed += (s, e) =>
            {
                if (ReferenceEquals(_qrWin, win)) _qrWin = null;
                var cts = _qrFlowCts;
                _qrFlowCts = null;
                if (cts != null)
                {
                    try { cts.Cancel(); } catch { /* 已释放/已取消，忽略 */ }
                }
            };
            _qrWin = win;
            win.Show();
            return win;
        }

        private async void OnQrLogin(object sender, RoutedEventArgs e)
        {
            var win = EnsureQrWindow();
            if (win == null) return;

            // 🚨先取消上一流程。
            var cts = new CancellationTokenSource();
            var prevFlow = _qrFlowCts;
            _qrFlowCts = cts;
            if (prevFlow != null)
            {
                try { prevFlow.Cancel(); } catch { /* 已释放/已取消，忽略 */ }
            }

            // 仅一按钮（GetBtn），禁一次。
            win.RefreshBtn.IsEnabled = false;
            SetQrStatus("正在获取二维码…", "#333");

            // ⚠️不用 BeginBusy 转圈：
            try
            {
                using (var svc = new LoginQrService())
                {
                    var (ok, token, qrUrl, err) = await svc.GetQrCodeAsync();
                    if (!ok)
                    {
                        SetQrStatus(err, "#C0392B");
                        return;
                    }

                    // 直绘二维码，App 扫码。
                    ShowQrImage(qrUrl);

                    // ✅出码后放开按钮，可刷新换码。
                    win.RefreshBtn.IsEnabled = true;

                    // Progress<T>自动切UI；待扫→待确认→成功/过期。
                    var status = new Progress<QrPollResult>(r =>
                    {
                        switch (r.Stage)
                        {
                            case QrLoginStage.WaitingScan:
                                SetQrStatus("请用夸克 App 扫描二维码（等待扫码…）", "#333");
                                break;
                            case QrLoginStage.ScannedWaitConfirm:
                                SetQrStatus("已扫码，请在手机上点击「确认登录」", "#1B6FB8");
                                break;
                            case QrLoginStage.Expired:
                                SetQrStatus(DescribeExpired(r), "#C0392B");
                                // 焦点给「刷新」。
                                win.RefreshBtn.Focus();
                                break;
                            case QrLoginStage.GotTicket:
                                SetQrStatus("已确认，正在换取登录态…", "#1B6FB8");
                                break;
                        }
                    });

                    // 超时对齐 token 有效期（实测 ~180 秒）。
                    var poll = await svc.PollForTicketWithStatusAsync(token, 180, status, cts.Token);
                    if (poll.Stage == QrLoginStage.Expired)
                    {
                        // 过期：收图，提示刷新。
                        HideQrImage();
                        SetQrStatus(DescribeExpired(poll) + " 点「刷新二维码」可重新获取。", "#C0392B");
                        return;
                    }

                    var (cok, cookie, cerr) = await svc.ExchangeTicketAsync(poll.Ticket);
                    if (!cok)
                    {
                        SetQrStatus(cerr, "#C0392B");
                        return;
                    }
                    // 恒Quark，勿随_panAccount.ActiveKind。
                    await ApplyLoginAsync(cookie, PanKind.Quark);
                    SetQrStatus("登录成功", "#2E7D32");
                    HideQrImage();

                    // 成功自动收弹窗，稍等看清。
                    try
                    {
                        await Task.Delay(900);
                        if (ReferenceEquals(_qrWin, win)) win.Close();
                    }
                    catch { /* 用户已经手动关了，忽略 */ }
                }
            }
            catch (OperationCanceledException)
            {
                // 勿改文字/收码，免盖新码。
            }
            catch (Exception ex)
            {
                SetQrStatus("登录失败: " + ex.Message, "#C0392B");
            }
            finally
            {
                // 仅本流程可恢复按钮。
                if (ReferenceEquals(_qrFlowCts, cts))
                {
                    win.RefreshBtn.IsEnabled = true;
                }
            }
        }

        /// <summary>更新状态提示文本（含颜色与图标），并确保提示框可见。</summary>
        private void SetQrStatus(string text, string colorHex)
        {
            var win = _qrWin;
            if (win == null) return;
            win.QrStatusBox.Visibility = Visibility.Visible;
            win.QrStatusText.Text = text;

            var brush = ResolveStatusBrush(colorHex);
            var icon = PickStatusIcon(text, colorHex, out _);
            win.QrStatusIcon.Data = icon;
            win.QrStatusIcon.Stroke = brush;
            win.QrStatusText.Foreground = brush;
        }

        /// <summary>把二维码 URL 渲染成图像并显示在扫码弹窗里。</summary>
        private void ShowQrImage(string content)
        {
            var win = _qrWin;
            if (win == null) return;
            try
            {
                // 参考分辨率，非屏幕尺寸。
                int side = 264;
                var probe = QrEncoder.Encode(content);
                int modules = probe.GetLength(0) + 8;   // 含静默区
                int scale = Math.Max(1, side / modules);

                int w, h, stride;
                byte[] bgr = QrEncoder.EncodeToBgr(content, scale, 4, out w, out h, out stride);
                var bmp = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                var data = bmp.LockBits(
                    new System.Drawing.Rectangle(0, 0, w, h),
                    System.Drawing.Imaging.ImageLockMode.WriteOnly,
                    System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                try
                {
                    for (int y = 0; y < h; y++)
                    {
                        System.Runtime.InteropServices.Marshal.Copy(
                            bgr, y * stride, data.Scan0 + y * data.Stride, w * 3);
                    }
                }
                finally
                {
                    bmp.UnlockBits(data);
                }

                // Bitmap -> BitmapSource
                var ms = new MemoryStream();
                bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                ms.Position = 0;
                var decoder = System.Windows.Media.Imaging.BitmapFrame.Create(
                    ms, System.Windows.Media.Imaging.BitmapCreateOptions.None,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                win.QrImage.Source = decoder;
                win.QrImageBox.Visibility = Visibility.Visible;
                win.QrPlaceholderBox.Visibility = Visibility.Collapsed;
            }
            catch (Exception ex)
            {
                win.QrStatusText.Text = "二维码绘制失败: " + ex.Message;
                win.QrImageBox.Visibility = Visibility.Collapsed;
                win.QrPlaceholderBox.Visibility = Visibility.Visible;
            }
        }

        private void HideQrImage()
        {
            var win = _qrWin;
            if (win == null) return;
            win.QrImage.Source = null;
            win.QrImageBox.Visibility = Visibility.Collapsed;
            // 放回占位框，防高度跳。
            win.QrPlaceholderBox.Visibility = Visibility.Visible;
        }
    }
}
