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
        if (!Uri.TryCreate(url, UriKind.Absolute, out u)) throw new InvalidOperationException(Texts.Get("why.noLink"));
        var watch = Stopwatch.StartNew();
        for (int hop = 0; hop < 6; hop++)
        {
            if (u.Scheme != Uri.UriSchemeHttps) throw new InvalidOperationException(Texts.Get("why.notHttps"));
            if (u.UserInfo.Length > 0) throw new InvalidOperationException(Texts.Get("why.hasLogin"));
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
                if (bad == null) throw new InvalidOperationException(Texts.Get("why.notReached", u.Host, ex.Status));
                int code = (int)bad.StatusCode;
                bad.Close();
                if (code == 404 || code == 410) throw new NotUsable(Texts.Get("why.gone", u.Host));
                throw new InvalidOperationException(Texts.Get(code == 429 || code == 503 ? "why.busy" : "why.refused", u.Host, code));
            }
            using (rs)
            {
                int code = (int)rs.StatusCode;
                if (code >= 300 && code < 400)
                {
                    Uri to;
                    if (!Uri.TryCreate(u, rs.Headers["Location"] ?? "", out to)) throw new InvalidOperationException(Texts.Get("why.nowhere", u.Host));
                    u = to;
                    continue;
                }
                if (rs.ContentLength > max) throw new NotUsable(Texts.Get("why.fileTooBig"));
                using (Stream s = rs.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    var buf = new byte[65536];
                    int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (ms.Length + n > max) throw new NotUsable(Texts.Get("why.fileTooBig"));
                        if (watch.Elapsed.TotalSeconds > 180) throw new InvalidOperationException(Texts.Get("why.slow", u.Host));
                        ms.Write(buf, 0, n);
                    }
                    return ms.ToArray();
                }
            }
        }
        throw new InvalidOperationException(Texts.Get("why.elsewhere"));
    }

    // A link or feed from the internet must not make WallAndLock ask devices in the home or company network.
    static void CheckPublic(Uri u)
    {
        // A name that can't be checked is not used (also behind a proxy: the address must be known to be public).
        IPAddress[] all;
        try { all = Dns.GetHostAddresses(u.DnsSafeHost); }
        catch (SocketException) { throw new InvalidOperationException(Texts.Get("why.notFound", u.Host)); }
        if (all.Length == 0) throw new InvalidOperationException(Texts.Get("why.notFound", u.Host));
        foreach (IPAddress a in all) if (!IsPublic(a)) throw new InvalidOperationException(Texts.Get("why.ownNetwork"));
    }

    public static bool IsPublic(IPAddress a)
    {
        if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
        byte[] b = a.GetAddressBytes();
        if (a.AddressFamily == AddressFamily.InterNetwork) return IsPublicV4(b, 0);
        if (a.AddressFamily != AddressFamily.InterNetworkV6) return false;
        if (IPAddress.IsLoopback(a) || a.IsIPv6LinkLocal || a.IsIPv6SiteLocal || a.IsIPv6Multicast || (b[0] & 0xFE) == 0xFC) return false;
        bool zero12 = true;
        for (int i = 0; i < 12; i++) if (b[i] != 0) { zero12 = false; break; }
        if (zero12) return false;                                                         // ::, ::1 and old ::a.b.c.d forms
        if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0 && b[3] == 0) return false;         // 2001::/32 Teredo tunnel
        if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0D && b[3] == 0xB8) return false;   // 2001:db8::/32 examples
        if (b[0] == 0x01 && b[1] == 0 && b[2] == 0 && b[3] == 0 && b[4] == 0 && b[5] == 0 && b[6] == 0 && b[7] == 0) return false;   // 100::/64 discard
        if (b[0] == 0x20 && b[1] == 0x02) return IsPublicV4(b, 2);                       // 2002::/16 6to4 carries an IPv4 address
        if (b[0] == 0 && b[1] == 0x64 && b[2] == 0xFF && b[3] == 0x9B) return IsPublicV4(b, 12);   // 64:ff9b::/96 NAT64
        return true;
    }

    // The 4 bytes at b[i]: false for private, local, shared, test, reserved and multicast ranges.
    static bool IsPublicV4(byte[] b, int i)
    {
        int x = b[i], y = b[i + 1], z = b[i + 2];
        return !(x == 0 || x == 10 || x == 127 || x >= 224 || (x == 100 && y >= 64 && y < 128) || (x == 169 && y == 254) ||
                 (x == 172 && y >= 16 && y < 32) || (x == 192 && y == 168) || (x == 192 && y == 0 && (z == 0 || z == 2)) ||
                 (x == 198 && (y == 18 || y == 19)) || (x == 198 && y == 51 && z == 100) || (x == 203 && y == 0 && z == 113));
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
        if (type == null) throw new NotUsable(Texts.Get("why.notPicture"));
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
            if ((long)w * h > MaxPixels) throw new NotUsable(Texts.Get("why.tooBig"));
            bool sideways = turn == 90 || turn == 270;
            double ratio = sideways ? (double)h / w : (double)w / h;
            if (Math.Max(w, h) < (anyShape ? 800 : 1400)) throw new NotUsable(Texts.Get("why.tooSmall"));
            if (!anyShape && !(wide && ratio >= 1.2 && ratio <= 3) && !(tall && ratio <= 0.85 && ratio >= 0.33)) throw new NotUsable(Texts.Get("why.shape"));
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
        catch (Exception ex) { throw new NotUsable(Texts.Get("why.damaged", ex.GetType().Name)); }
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
