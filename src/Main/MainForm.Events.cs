using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace LeetifyStatsPC
{
    public partial class MainForm
    {


        private void SafeFireAndForget(Func<Task> work, string tag)
        {
            if (work == null || this.IsDisposed) return;
            try
            {
                this.BeginInvoke(new Action(async delegate
                {
                    try { await work(); }
                    catch (Exception ex) { LogError(tag, ex); }
                }));
            }
            catch (Exception ex) { LogError(tag + ".Invoke", ex); }
        }

        private static int GetSystemIdleSeconds()
        {
            try
            {
                LASTINPUTINFO li = new LASTINPUTINFO();
                li.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
                if (!GetLastInputInfo(ref li)) return 0;
                uint diff = (uint)Environment.TickCount - li.dwTime;
                return (int)(diff / 1000u);
            }
            catch { return 0; }
        }

        private void IdleWatchTick()
        {
            if (this.IsDisposed) return;
            bool idle = GetSystemIdleSeconds() >= IDLE_AFTER_SEC
                        || this.WindowState == FormWindowState.Minimized
                        || !this.Visible;
            if (idle && !isAppIdle)
            {
                isAppIdle = true;
                idleSinceUtc = DateTime.UtcNow;
                SetWebViewsSuspended(true);
                PushSyncStateToDash();
            }
            else if (idle && isAppIdle)
            {
                if (!string.IsNullOrEmpty(capturedBearerToken) && idleSinceUtc > DateTime.MinValue &&
                    (DateTime.UtcNow - idleSinceUtc).TotalSeconds >= BEARER_CLEAR_IDLE_SEC)
                {
                    capturedBearerToken = "";
                }
            }
            else if (!idle && isAppIdle)
            {
                isAppIdle = false;
                idleSinceUtc = DateTime.MinValue;
                SetWebViewsSuspended(false);
                PushSyncStateToDash();
                if (autoSyncEnabled && currentSplitMode == 1 && !string.IsNullOrEmpty(currentSteam64) &&
                    !gsiAutoRefreshStoppedForMatch && !gsiMatchActive && !gsiAwaitingFinishedMatch &&
                    (DateTime.UtcNow - lastSyncCompletedUtc).TotalMinutes >= 10)
                {
                    SafeFireAndForget(delegate { return SyncUserAsync(false, false); }, "IdleResumeSync");
                }
            }
        }

        private async Task AutoSyncTickAsync()
        {
            if (isAppIdle || !autoSyncEnabled || currentSplitMode != 1 || isSyncing || isLoggingInMode) return;
            if (string.IsNullOrEmpty(currentSteam64) || !string.IsNullOrEmpty(viewingFriendSid)) return;
            if (gsiAutoRefreshStoppedForMatch || gsiMatchActive || gsiAwaitingFinishedMatch) return;
            int rem;
            if (IsRateLimited(out rem)) return;
            try
            {
                SetStatus("自動同步最新對局紀錄中...");
                await SyncUserAsync(false, false);
            }
            catch (Exception ex) { LogError("AutoSyncTickAsync", ex); }
        }
    }
}
