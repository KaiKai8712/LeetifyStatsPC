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


        private static string SanitizeLogText(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return "";
            string s = Regex.Replace(msg, @"Bearer\s+[A-Za-z0-9\-_\.=]+", "Bearer [REDACTED]", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"eyJ[A-Za-z0-9\-_]{12,}\.[A-Za-z0-9\-_]{12,}\.[A-Za-z0-9\-_]{6,}", "[JWT_REDACTED]");
            s = Regex.Replace(s, @"(_leetify_key|apiKey|api_key)\s*[:=]\s*[^\s,;""']+", "$1=[REDACTED]", RegexOptions.IgnoreCase);
            return s.Replace("\r", " ").Replace("\n", " ");
        }

        private void LogError(string tag, Exception ex)
        {
            if (string.IsNullOrEmpty(errorLogPath)) return;
            try
            {
                lock (logLock)
                {
                    if (File.Exists(errorLogPath) && new FileInfo(errorLogPath).Length > 1024 * 1024)
                    {
                        string oldLog = errorLogPath + ".old";
                        try
                        {
                            if (File.Exists(oldLog)) File.Delete(oldLog);
                            File.Move(errorLogPath, oldLog);
                        }
                        catch { }
                    }
                    string detail = ex != null ? (ex.GetType().Name + ": " + SanitizeLogText(ex.Message)) : "Unknown error";
                    string line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] [" + tag + "] " + detail + Environment.NewLine;
                    File.AppendAllText(errorLogPath, line, new UTF8Encoding(false));
                }
            }
            catch { }
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return "";
            return d[key].ToString();
        }

        private static int GetInt(Dictionary<string, object> d, string key, int def)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
            int v;
            return int.TryParse(d[key].ToString(), out v) ? v : def;
        }

        private static long GetLong(Dictionary<string, object> d, string key, long def)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
            long v;
            return long.TryParse(d[key].ToString(), out v) ? v : def;
        }

        private static double GetDouble(Dictionary<string, object> d, string key, double def)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
            double v;
            return double.TryParse(d[key].ToString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : def;
        }

        private static void CopyDoubleIfPresent(Dictionary<string, object> src, string srcKey, Dictionary<string, object> dst, string dstKey)
        {
            if (src == null || dst == null || !src.ContainsKey(srcKey) || src[srcKey] == null) return;
            double v;
            if (double.TryParse(src[srcKey].ToString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out v))
            {
                dst[dstKey] = v;
            }
        }

        private static bool GetBool(Dictionary<string, object> d, string key, bool def)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
            bool v;
            return bool.TryParse(d[key].ToString(), out v) ? v : def;
        }

        private static object[] GetArray(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return null;
            return d[key] as object[];
        }
    }
}
