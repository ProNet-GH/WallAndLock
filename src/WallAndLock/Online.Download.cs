// WallAndLock - downloads for the online picture sources, and the checks every downloaded file has to pass.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static partial class Online
{
    const int MaxPicture = 40 * 1024 * 1024, MaxText = 8 * 1024 * 1024;
    const int MaxPixels = 120 * 1000 * 1000, LongestSide = 3840;

    // A picture that will never be usable (wrong type, too small, wrong shape): it is not tried again.
    class NotUsable : Exception { public NotUsable(string m) : base(m) { } }

    // Downloads a file: https only (also after a redirect), from public internet addresses only, with a size and a time
    // limit. Sends no cookies, no account and nothing about the user or the PC.
    static byte[] Get(string url, int max, string accept)
    {
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;   // TLS 1.2
        Uri u;
        if (!Uri.TryCreate(url, UriKind.Absolute, out u)) throw new InvalidOperationException("this is not a complete link");
        var watch = Stopwatch.StartNew();
        for (int hop = 0; hop < 6; hop++)
        {
            if (u.Scheme != Uri.UriSchemeHttps) throw new InvalidOperationException("only links that start with https:// are used");
            if (u.UserInfo.Length > 0) throw new InvalidOperationException("links with a name or password in them are not used");
            CheckPublic(u);
            var rq = (HttpWebRequest)WebRequest.Create(u);
            rq.UserAgent = "WallAndLock/" + Program.Version + " (+https://github.com/ProNet-GH/WallAndLock)";
            if (accept != null) rq.Accept = accept;
            rq.AllowAutoRedirect = false;
            rq.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            rq.Timeout = 20000; rq.ReadWriteTimeout = 20000;
            HttpWebResponse rs;
            try { rs = (HttpWebResponse)rq.GetResponse(); }
            catch (WebException ex)
            {
                var bad = ex.Response as HttpWebResponse;
                if (bad == null) throw new InvalidOperationException("could not reach " + u.Host + " (" + ex.Status + ")");
                int code = (int)bad.StatusCode;
                bad.Close();
                if (code == 404 || code == 410) throw new NotUsable(u.Host + " does not have this (any more)");
                throw new InvalidOperationException(u.Host + (code == 429 || code == 503 ? " is busy, trying again later" : " refused (code " + code + ")"));
            }
            using (rs)
            {
                int code = (int)rs.StatusCode;
                if (code >= 300 && code < 400)
                {
                    Uri to;
                    if (!Uri.TryCreate(u, rs.Headers["Location"] ?? "", out to)) throw new InvalidOperationException(u.Host + " sent WallAndLock nowhere");
                    u = to;
                    continue;
                }
                if (rs.ContentLength > max) throw new NotUsable("the file is too big");
                using (Stream s = rs.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    var buf = new byte[65536];
                    int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (ms.Length + n > max) throw new NotUsable("the file is too big");
                        if (watch.Elapsed.TotalSeconds > 180) throw new InvalidOperationException(u.Host + " is too slow");
                        ms.Write(buf, 0, n);
                    }
                    return ms.ToArray();
                }
            }
        }
        throw new InvalidOperationException("the link keeps sending WallAndLock somewhere else");
    }

    // A link or feed from the internet must not make WallAndLock ask devices in the home or company network.
    static void CheckPublic(Uri u)
    {
        IPAddress[] all;
        try { all = Dns.GetHostAddresses(u.DnsSafeHost); }
        catch (SocketException)
        {
            // Behind a company proxy only the proxy knows internet names.
            if (WebRequest.DefaultWebProxy != null && !WebRequest.DefaultWebProxy.IsBypassed(u)) return;
            throw new InvalidOperationException("could not find " + u.Host + " (no internet connection?)");
        }
        foreach (IPAddress a in all) if (!IsPublic(a)) throw new InvalidOperationException("links to your own network are not used");
    }

    public static bool IsPublic(IPAddress a)
    {
        if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
        byte[] b = a.GetAddressBytes();
        if (a.AddressFamily == AddressFamily.InterNetwork)
            return !(b[0] == 0 || b[0] == 10 || b[0] == 127 || b[0] >= 224 || (b[0] == 100 && b[1] >= 64 && b[1] < 128) ||
                     (b[0] == 169 && b[1] == 254) || (b[0] == 172 && b[1] >= 16 && b[1] < 32) || (b[0] == 192 && b[1] == 168));
        return !(IPAddress.IsLoopback(a) || a.Equals(IPAddress.IPv6Any) || a.IsIPv6LinkLocal || a.IsIPv6SiteLocal || a.IsIPv6Multicast || (b[0] & 0xFE) == 0xFC);
    }

    static string Digest(byte[] data)
    {
        using (SHA256 h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(data), 0, 16).Replace("-", "").ToLowerInvariant();
    }

    // "jpg" or "png" by what is really in the file (not by its name), else null.
    static string PictureType(byte[] d)
    {
        if (d.Length > 100 && d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF) return "jpg";
        if (d.Length > 100 && d[0] == 0x89 && d[1] == 'P' && d[2] == 'N' && d[3] == 'G' && d[4] == 13 && d[5] == 10) return "png";
        return null;
    }

    // Never keeps a downloaded file itself: the picture is opened with Windows' own JPG or PNG reader, made at most 3840
    // pixels long, and written as a new JPG. Anything hidden in the file (or its details, such as a place) is gone then.
    static void SavePicture(byte[] data, string dest, bool anyShape, bool wide, bool tall)
    {
        string type = PictureType(data);
        if (type == null) throw new NotUsable("this is not a .jpg or .png picture");
        BitmapSource pic;
        try
        {
            int w, h, turn = 0;
            using (var ms = new MemoryStream(data))
            {
                const BitmapCreateOptions o = BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile;
                BitmapDecoder d = type == "jpg" ? (BitmapDecoder)new JpegBitmapDecoder(ms, o, BitmapCacheOption.None) : new PngBitmapDecoder(ms, o, BitmapCacheOption.None);
                w = d.Frames[0].PixelWidth; h = d.Frames[0].PixelHeight;
                if (type == "jpg") turn = Turn(d.Frames[0]);
            }
            if ((long)w * h > MaxPixels) throw new NotUsable("the picture is too big");
            bool sideways = turn == 90 || turn == 270;
            double ratio = sideways ? (double)h / w : (double)w / h;
            if (Math.Max(w, h) < (anyShape ? 800 : 1400)) throw new NotUsable("the picture is too small");
            if (!anyShape && !(wide && ratio >= 1.2 && ratio <= 3) && !(tall && ratio <= 0.85 && ratio >= 0.33)) throw new NotUsable("the picture does not fit the shape of a screen");
            var b = new BitmapImage();
            using (var ms = new MemoryStream(data))
            {
                b.BeginInit();
                b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                b.CacheOption = BitmapCacheOption.OnLoad;
                if (w >= h && w > LongestSide) b.DecodePixelWidth = LongestSide;
                else if (h > w && h > LongestSide) b.DecodePixelHeight = LongestSide;
                b.StreamSource = ms;
                b.EndInit();
            }
            b.Freeze();
            pic = b;
            if (turn != 0) pic = new TransformedBitmap(pic, new RotateTransform(turn));
            // On white, so see-through parts of a .png do not turn black.
            if (type == "png") pic = OnWhite(pic);
            pic = new FormatConvertedBitmap(pic, PixelFormats.Bgr24, null, 0);
        }
        catch (NotUsable) { throw; }
        catch (Exception ex) { throw new NotUsable("the picture is damaged (" + ex.GetType().Name + ")"); }
        var enc = new JpegBitmapEncoder { QualityLevel = 92 };
        enc.Frames.Add(BitmapFrame.Create(pic, null, null, null));
        string tmp = dest + ".tmp";
        try
        {
            using (FileStream fs = File.Create(tmp)) enc.Save(fs);
            File.Move(tmp, dest);
        }
        catch { try { File.Delete(tmp); } catch { } throw; }
    }

    static BitmapSource OnWhite(BitmapSource p)
    {
        var v = new DrawingVisual();
        var r = new Rect(0, 0, p.PixelWidth, p.PixelHeight);
        using (DrawingContext c = v.RenderOpen()) { c.DrawRectangle(Brushes.White, null, r); c.DrawImage(p, r); }
        var t = new RenderTargetBitmap(p.PixelWidth, p.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        t.Render(v);
        return t;
    }

    // Cameras note how the photo was held; the new JPG has no such note, so it is turned for real.
    static int Turn(BitmapFrame f)
    {
        try
        {
            var m = f.Metadata as BitmapMetadata;
            object o = m == null ? null : m.GetQuery("/app1/ifd/{ushort=274}");
            int v = o == null ? 1 : Convert.ToInt32(o);
            return v == 3 ? 180 : v == 6 ? 90 : v == 8 ? 270 : 0;
        }
        catch { return 0; }
    }
}
