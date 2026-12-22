using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace ClockWidget
{
    // 등록한 웹사이트에서 사이트 아이콘을 한 번 받아 옴
    static class SiteIcon
    {
        const int MaxBytes = 1024 * 1024;

        public static bool IsWeb(string url) { return Regex.IsMatch(url, "^https?://", RegexOptions.IgnoreCase); }

        // 쓸 수 있는 아이콘이 없으면 null
        public static byte[] Download(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            Uri page = new Uri(url);
            List<Uri> candidates = new List<Uri>();
            try
            {
                Uri final;
                string html = Encoding.UTF8.GetString(Get(page, out final));
                string touch = null, icon = null;
                foreach (Match m in Regex.Matches(html, "<link\\b[^>]*>", RegexOptions.IgnoreCase))
                {
                    string rel = Attribute(m.Value, "rel").ToLowerInvariant(), href = Attribute(m.Value, "href");
                    if (href == "" || href.StartsWith("data:") || Regex.IsMatch(href, @"\.svg(\?|$)", RegexOptions.IgnoreCase)) continue;
                    if (rel.StartsWith("apple-touch-icon")) touch = touch ?? href;
                    else if (rel == "icon" || rel == "shortcut icon") icon = icon ?? href;
                }
                foreach (string href in new string[] { touch, icon })
                {
                    Uri u;
                    if (href != null && Uri.TryCreate(final, WebUtility.HtmlDecode(href), out u) && IsWeb(u.AbsoluteUri)) candidates.Add(u);
                }
            }
            catch (WebException) { }
            catch (IOException) { }
            candidates.Add(new Uri(page, "/favicon.ico"));

            foreach (Uri u in candidates)
            {
                try
                {
                    Uri final;
                    byte[] data = Get(u, out final);
                    ShellIcon.FromImage(data);      // 그림이 맞는지 확인
                    return data;
                }
                catch (Exception) { }
            }
            return null;
        }

        static string Attribute(string tag, string name)
        {
            Match m = Regex.Match(tag, "\\b" + name + "\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s>]+))", RegexOptions.IgnoreCase);
            return m.Success ? (m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value).Trim() : "";
        }

        static byte[] Get(Uri uri, out Uri final)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(uri);
            request.Timeout = request.ReadWriteTimeout = 8000;
            request.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) ClockWidget";
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (WebResponse response = request.GetResponse())
            using (Stream stream = response.GetResponseStream())
            {
                final = response.ResponseUri;
                MemoryStream data = new MemoryStream();
                byte[] buffer = new byte[16384];
                int n;
                while (data.Length < MaxBytes && (n = stream.Read(buffer, 0, buffer.Length)) > 0) data.Write(buffer, 0, n);
                return data.ToArray();
            }
        }
    }
}
