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


        private void OnSmtcSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args)
        {
            SafeFireAndForget(PushNowPlayingAsync, "Media.SessionChanged");
        }
        private void OnSmtcPropsChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args)
        {
            SafeFireAndForget(PushNowPlayingAsync, "Media.PropsChanged");
        }
        private void OnSmtcPlaybackChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args)
        {
            SafeFireAndForget(PushNowPlayingAsync, "Media.PlaybackChanged");
        }

        private static Task<T> AwaitWinRt<T>(IAsyncOperation<T> op)
        {
            TaskCompletionSource<T> tcs = new TaskCompletionSource<T>();
            op.Completed = delegate(IAsyncOperation<T> info, AsyncStatus status)
            {
                try
                {
                    if (status == AsyncStatus.Completed) tcs.TrySetResult(info.GetResults());
                    else if (status == AsyncStatus.Canceled) tcs.TrySetCanceled();
                    else tcs.TrySetException(info.ErrorCode ?? new Exception("WinRT operation failed"));
                }
                catch (Exception ex) { tcs.TrySetException(ex); }
            };
            return tcs.Task;
        }

        private static void SendMediaKey(string cmd)
        {
            byte vk = cmd == "next" ? (byte)0xB0 : (cmd == "prev" ? (byte)0xB1 : (byte)0xB3);
            keybd_event(vk, 0, 0, UIntPtr.Zero);
            keybd_event(vk, 0, 2, UIntPtr.Zero);
        }

        private async Task InitMediaAsync()
        {
            try
            {
                smtcManager = await AwaitWinRt(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
                smtcManager.CurrentSessionChanged += OnSmtcSessionChanged;
                await PushNowPlayingAsync();
            }
            catch (Exception ex)
            {
                LogError("InitMediaAsync", ex);
                smtcManager = null;
            }
        }

        private async Task<string> ReadMediaThumbnailDataUrlAsync(IRandomAccessStreamReference thumb)
        {
            if (thumb == null) return "";
            try
            {
                using (IRandomAccessStreamWithContentType st = await AwaitWinRt(thumb.OpenReadAsync()))
                {
                    uint maxBytes = 262144u;
                    uint len = (uint)Math.Min(st.Size, (ulong)maxBytes);
                    if (len == 0) return "";
                    using (DataReader dr = new DataReader(st.GetInputStreamAt(0)))
                    {
                        uint loaded = await AwaitWinRt(dr.LoadAsync(len));
                        byte[] buf = new byte[loaded];
                        dr.ReadBytes(buf);
                        string mime = (st.ContentType ?? "").StartsWith("image/", StringComparison.OrdinalIgnoreCase) ? st.ContentType : "image/png";
                        return "data:" + mime + ";base64," + Convert.ToBase64String(buf);
                    }
                }
            }
            catch (Exception ex)
            {
                LogError("ReadMediaThumbnailDataUrlAsync", ex);
                return "";
            }
        }

        private void OnSmtcMediaChanged(object sender, object e)
        {
            SafeFireAndForget(PushNowPlayingAsync, "Media.PropsChanged");
        }

        private async Task PushNowPlayingAsync()
        {
            try
            {
                GlobalSystemMediaTransportControlsSession ses = smtcManager != null ? smtcManager.GetCurrentSession() : null;
                if (ses != smtcHookedSession)
                {
                    if (smtcHookedSession != null && smtcHooked)
                    {
                        try
                        {
                            smtcHookedSession.MediaPropertiesChanged -= OnSmtcPropsChanged;
                            smtcHookedSession.PlaybackInfoChanged -= OnSmtcPlaybackChanged;
                        }
                        catch { }
                        smtcHooked = false;
                    }
                    smtcHookedSession = ses;
                    if (ses != null)
                    {
                        try
                        {
                            ses.MediaPropertiesChanged += OnSmtcPropsChanged;
                            ses.PlaybackInfoChanged += OnSmtcPlaybackChanged;
                            smtcHooked = true;
                        }
                        catch { }
                    }
                }
                if (ses == null)
                {
                    PostToDash(new Dictionary<string, object> { { "type", "media" }, { "active", false }, { "ytMusicOpen", false } });
                    return;
                }
                GlobalSystemMediaTransportControlsSessionMediaProperties props = await AwaitWinRt(ses.TryGetMediaPropertiesAsync());
                GlobalSystemMediaTransportControlsSessionPlaybackInfo pb = ses.GetPlaybackInfo();
                string art = await ReadMediaThumbnailDataUrlAsync(props != null ? props.Thumbnail : null);
                PostToDash(new Dictionary<string, object>
                {
                    { "type", "media" },
                    { "active", true },
                    { "app", ses.SourceAppUserModelId ?? "" },
                    { "title", props != null ? (props.Title ?? "") : "" },
                    { "artist", props != null ? (props.Artist ?? "") : "" },
                    { "art", art },
                    { "playing", pb != null && pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing },
                    { "ytMusicOpen", false }
                });
            }
            catch (Exception ex)
            {
                LogError("PushNowPlayingAsync", ex);
            }
        }

        private async Task HandleMediaCommandAsync(string cmd)
        {
            try
            {
                GlobalSystemMediaTransportControlsSession ses = smtcManager != null ? smtcManager.GetCurrentSession() : null;
                if (ses != null)
                {
                    if (cmd == "toggle") await AwaitWinRt(ses.TryTogglePlayPauseAsync());
                    else if (cmd == "next") await AwaitWinRt(ses.TrySkipNextAsync());
                    else if (cmd == "prev") await AwaitWinRt(ses.TrySkipPreviousAsync());
                    await Task.Delay(180);
                    await PushNowPlayingAsync();
                    return;
                }
                SendMediaKey(cmd);
            }
            catch (Exception ex)
            {
                LogError("HandleMediaCommandAsync", ex);
                SendMediaKey(cmd);
            }
        }
    }
}
