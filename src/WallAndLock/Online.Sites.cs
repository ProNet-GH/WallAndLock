// WallAndLock - online picture sources: asks each site for pictures that are free to use.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml;

static partial class Online
{
    // One picture a site offers.
    class Item
    {
        public string Id = "", Url = "", Title = "", Maker = "", License = "", Page = "";
        public byte[] Data;                  // already downloaded (own link to a picture)
        public Func<Item, bool> Complete;    // asks the site for the details; false = not free to use or no picture
    }

    static readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());

    static void Shuffle<T>(List<T> l)
    {
        for (int i = l.Count - 1; i > 0; i--) { int j = rnd.Next(i + 1); T t = l[i]; l[i] = l[j]; l[j] = t; }
    }

    // ---------- reading the answers (JSON) ----------

    static object Json(string url)
    {
        var js = new JavaScriptSerializer();
        js.MaxJsonLength = MaxText; js.RecursionLimit = 60;
        try { return js.DeserializeObject(Encoding.UTF8.GetString(Get(url, MaxText, null))); }
        catch (ArgumentException) { throw new InvalidOperationException("the site gave an answer WallAndLock does not understand"); }
    }

    // Follows names through nested objects: At(x, "collection", "items"). Null when something is missing.
    static object At(object o, params string[] names)
    {
        foreach (string n in names)
        {
            var d = o as Dictionary<string, object>;
            if (d == null || !d.TryGetValue(n, out o)) return null;
        }
        return o;
    }
    static string Str(object o, params string[] names) { return Convert.ToString(At(o, names) ?? ""); }
    static object[] Arr(object o, params string[] names) { return At(o, names) as object[] ?? new object[0]; }
    static int Int(object o, params string[] names) { int v; return int.TryParse(Str(o, names), out v) ? v : 0; }

    static string Esc(string s) { return Uri.EscapeDataString(s); }

    // Text out of a piece of HTML (Commons gives makers' names as links).
    static string Plain(string html) { return WebUtility.HtmlDecode(Regex.Replace(html ?? "", "<[^>]*>", " ")).Trim(); }

    // ---------- NASA image and video library (images.nasa.gov) ----------
    // NASA's own pictures are not copyrighted. The library also holds pictures of others; those are left out.

    static readonly Regex notNasas = new Regex(@"copyright|©|\(c\)|all rights|permission|logo\b|insignia|getty|reuters|associated press", RegexOptions.IgnoreCase);
    // Space and Earth only. The library is also full of photos of people at events and at work; those are not wanted as a
    // background. So: the series with pictures from telescopes, probes and the space station, and no words about people.
    static readonly Regex nasaSeries = new Regex(@"^(PIA\d|GSFC_2017|iss\d{3}e|hubble|carina|art\d|as\d\d-|SL\d)", RegexOptions.IgnoreCase);
    static readonly Regex people = new Regex(@"\b(crew|astronauts?|cosmonauts?|engineers?|technicians?|scientists?|employees?|students?|child(ren)?|kids|visitors?|guests?|" +
        @"attend\w*|participants?|poses?|posing|portrait of|administrator|ceremony|conference|festival|museum|team|staff|spacewalk|cupola|clean ?room|laboratory building|" +
        @"artist'?s?|illustration|diagram|chart|graph|plot|logo|poster|mosaic of|annotated|labeled|spectr(um|a)|calibration|" +
        @"maps?|mapped|albedo|topograph\w*|elevations?|thickness|temperatures?|thermal|color-?coded|insets?|panels?|arrows?|scale bar|ellipses?|gravity|montage|visuali[sz]\w*|three.dimensional|seasonal|compar\w*|" +
        @"simulat\w*|animation|abundance|concentration|(left|right)(most|-hand)?|side by side|stereo|anaglyph|versions?)\b", RegexOptions.IgnoreCase);
    static readonly Dictionary<string, int> nasaPages = new Dictionary<string, int>();

    static List<Item> NasaItems(string topic)
    {
        int pages;
        if (!nasaPages.TryGetValue(topic, out pages)) pages = 1;
        object r = Json("https://images-api.nasa.gov/search?media_type=image&page_size=100&page=" + (rnd.Next(pages) + 1) + "&q=" + Esc(topic));
        nasaPages[topic] = Math.Max(1, Math.Min(10, Int(r, "collection", "metadata", "total_hits") / 100));
        var l = new List<Item>();
        foreach (object o in Arr(r, "collection", "items"))
        {
            object[] data = Arr(o, "data");
            if (data.Length == 0) continue;
            object d = data[0];
            string id = Str(d, "nasa_id"), maker = Str(d, "secondary_creator"), by = Str(d, "photographer");
            if (notNasas.IsMatch(Str(d, "title") + " " + Str(d, "description") + " " + maker + " " + by + " " + string.Join(" ", Array.ConvertAll(Arr(d, "keywords"), x => Convert.ToString(x))))) continue;
            if (!nasaSeries.IsMatch(id) || people.IsMatch(Str(d, "title") + " " + Str(d, "description"))) continue;
            if (maker.Length > 0 && maker.IndexOf("NASA", StringComparison.OrdinalIgnoreCase) < 0) continue;
            // The smallest size that fills a big screen, else the largest there is.
            string url = null; int w = 0;
            foreach (object k in Arr(o, "links"))
            {
                string u = Str(k, "href").Replace("http://", "https://").Replace(" ", "%20"); int kw = Int(k, "width");
                if (!u.StartsWith("https://images-assets.nasa.gov/", StringComparison.OrdinalIgnoreCase)) continue;
                if (!Regex.IsMatch(u, @"\.(jpe?g|png)$", RegexOptions.IgnoreCase) || kw < 1600 || Int(k, "size") > MaxPicture) continue;
                if (url == null || (w < 2560 ? kw > w : kw >= 2560 && kw < w)) { url = u; w = kw; }
            }
            if (url == null || id.Length == 0) continue;
            l.Add(new Item { Id = "nasa:" + id, Url = url, Title = Str(d, "title"), License = "Not copyrighted (NASA)",
                             Maker = maker.Length > 0 ? maker : by.Length > 0 ? "NASA/" + by : "NASA", Page = "https://images.nasa.gov/details/" + Esc(id) });
        }
        Shuffle(l);
        return l;
    }

    // ---------- Wikimedia Commons ----------
    // Only "featured pictures" (chosen by the community as the best), and only with a license that lets everybody use them.

    static readonly Regex freeLicense = new Regex(@"^(public domain|pd\b.*|cc0\b.*|cc[ -]by([ -]sa)?([ -]\d.*)?)$", RegexOptions.IgnoreCase);

    static List<Item> CommonsItems(string topic)
    {
        string q = topic.Replace("\"", " ") + " filetype:bitmap incategory:\"Featured pictures on Wikimedia Commons\" -nude -nudity -naked -erotic";
        string url = "https://commons.wikimedia.org/w/api.php?action=query&format=json&formatversion=2&maxlag=5&generator=search&gsrnamespace=6&gsrlimit=50" +
                     "&prop=imageinfo&iiprop=url%7Csize%7Cmime%7Cextmetadata&iiurlwidth=3840" +
                     "&iiextmetadatafilter=LicenseShortName%7CArtist%7CObjectName%7CRestrictions%7CNonFree&gsrsearch=" + Esc(q);
        object r = null;
        for (int i = 0; i < 4; i++)   // the search is often "too busy" for a moment
        {
            if (i > 0) System.Threading.Thread.Sleep(4000);
            r = Json(url + "&gsroffset=" + rnd.Next(4) * 50);
            if (At(r, "error") == null) break;
        }
        if (At(r, "error") == null && Arr(r, "query", "pages").Length == 0) r = Json(url);   // fewer pictures than that
        if (At(r, "error") != null) throw new InvalidOperationException("the site is busy, trying again later");
        var l = new List<Item>();
        foreach (object p in Arr(r, "query", "pages"))
        {
            object[] ii = Arr(p, "imageinfo");
            if (ii.Length == 0) continue;
            object i = ii[0];
            string mime = Str(i, "mime"), lic = Plain(Str(i, "extmetadata", "LicenseShortName", "value")), maker = Plain(Str(i, "extmetadata", "Artist", "value"));
            if ((mime != "image/jpeg" && mime != "image/png") || Int(i, "width") < 1600) continue;
            if (!freeLicense.IsMatch(lic) || Str(i, "extmetadata", "NonFree", "value").Length > 0 || Str(i, "extmetadata", "Restrictions", "value").Length > 0) continue;
            if (maker.Length == 0 && lic.StartsWith("cc", StringComparison.OrdinalIgnoreCase) && !lic.StartsWith("cc0", StringComparison.OrdinalIgnoreCase)) continue;   // its maker must be named
            string title = Str(p, "title");
            string pic = Int(i, "width") > 3840 ? Str(i, "thumburl") : Str(i, "url");
            if (!pic.StartsWith("https://upload.wikimedia.org/", StringComparison.OrdinalIgnoreCase)) continue;
            if (title.StartsWith("File:")) title = Path.GetFileNameWithoutExtension(title.Substring(5));
            l.Add(new Item { Id = "commons:" + Str(p, "pageid"), Url = pic, Title = title, Maker = maker, License = lic, Page = Str(i, "descriptionurl") });
        }
        Shuffle(l);
        return l;
    }

    // ---------- The Metropolitan Museum of Art: paintings in the public domain ----------

    static readonly Regex notForAll = new Regex(@"nudes?|naked|venus|bath(er|ing|sheba)|nymph|bacch|leda|danae|susanna|diana|cupid|putt[io]|satyr|eve\b|crucifi|martyr|behead|death|dead|corpse|skull|suffering|battle", RegexOptions.IgnoreCase);

    static List<Item> MetItems(string topic)
    {
        const string api = "https://collectionapi.metmuseum.org/public/collection/";
        // European paintings (11) or American ones (1); other departments have mostly scrolls, fans and book pages.
        object r = Json(api + "v1.1/search?hasImages=true&isPublicDomain=true&medium=Paintings&departmentId=" + (rnd.Next(2) == 0 ? 11 : 1) + "&q=" + Esc(topic));
        var l = new List<Item>();
        foreach (object o in Arr(r, "objectIDs"))
        {
            string id = Convert.ToString(o);
            l.Add(new Item { Id = "met:" + id, License = "Public domain (The Met Open Access)", Complete = delegate(Item it)
            {
                object d = Json(api + "v1/objects/" + Esc(id));
                it.Url = Str(d, "primaryImage").Replace(" ", "%20");
                it.Title = Str(d, "title"); it.Maker = Str(d, "artistDisplayName"); it.Page = Str(d, "objectURL");
                if (it.Maker.Length == 0) it.Maker = "Unknown maker";
                // Old paintings show nudes and cruelty too; the museum's own tags tell.
                string about = it.Title + " " + Str(d, "objectName");
                foreach (object t in Arr(d, "tags")) about += " " + Str(t, "term");
                if (notForAll.IsMatch(about) || (Str(d, "classification") + Str(d, "objectName")).IndexOf("Painting", StringComparison.OrdinalIgnoreCase) < 0) return false;
                return At(d, "isPublicDomain") as bool? == true && it.Url.StartsWith("https://images.metmuseum.org/", StringComparison.OrdinalIgnoreCase);
            } });
        }
        Shuffle(l);
        return l;
    }

    // ---------- own link: a picture, or a feed (RSS/Atom) with pictures ----------

    static List<Item> LinkItems(string link)
    {
        byte[] data = Get(link, MaxPicture, null);
        var l = new List<Item>();
        string host = new Uri(link).Host;
        if (PictureType(data) != null)
        {
            // The id holds the content, so a link that gives a new picture every time (or every day) is noticed.
            l.Add(new Item { Id = "link:" + Digest(data), Data = data, Title = "Picture from " + host, Page = "https://" + host + "/" });
            return l;
        }
        if (data.Length > MaxText || Encoding.ASCII.GetString(data, 0, Math.Min(data.Length, 2000)).IndexOf("<html", StringComparison.OrdinalIgnoreCase) >= 0)
            throw new InvalidOperationException("this link opens a web page, not a picture. Use a link that ends in .jpg or .png, or the link of an RSS feed with pictures");
        var doc = new XmlDocument { XmlResolver = null };
        try
        {
            var set = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, MaxCharactersInDocument = MaxText };
            using (XmlReader x = XmlReader.Create(new MemoryStream(data), set)) doc.Load(x);
        }
        catch (XmlException) { throw new InvalidOperationException("this link is not a .jpg or .png picture and not a feed"); }
        foreach (XmlNode e in doc.SelectNodes("//*[local-name()='item' or local-name()='entry']"))
        {
            string title = "", page = "", pic = null, html = "";
            foreach (XmlNode n in e.ChildNodes)
            {
                string name = n.LocalName;
                if (name == "title" && title.Length == 0) title = Plain(n.InnerText);
                else if (name == "link")
                {
                    if (Attr(n, "rel") == "enclosure") { if (pic == null && Attr(n, "type").StartsWith("image/")) pic = Attr(n, "href"); }
                    else if (page.Length == 0) page = Attr(n, "href").Length > 0 ? Attr(n, "href") : n.InnerText.Trim();
                }
                else if (name == "enclosure") { if (pic == null && Attr(n, "type").StartsWith("image/")) pic = Attr(n, "url"); }
                else if (name == "description" || name == "summary" || name == "content" || name == "encoded")
                    html += n.NamespaceURI.Contains("mrss") ? "" : n.InnerText;
            }
            // Media RSS: the largest picture.
            int best = -1;
            foreach (XmlNode n in e.SelectNodes(".//*[local-name()='content' and @url]"))
            {
                int w; int.TryParse(Attr(n, "width"), out w);
                if ((Attr(n, "medium") == "image" || Attr(n, "type").StartsWith("image/")) && w > best) { best = w; pic = Attr(n, "url"); }
            }
            if (pic == null)
            {
                Match m = Regex.Match(html, "<img[^>]+src\\s*=\\s*[\"']([^\"']+)", RegexOptions.IgnoreCase);
                if (m.Success) pic = WebUtility.HtmlDecode(m.Groups[1].Value);
            }
            Uri u;
            if (pic == null || !Uri.TryCreate(new Uri(link), pic, out u) || u.Scheme != Uri.UriSchemeHttps) continue;
            l.Add(new Item { Id = "link:" + u.AbsoluteUri, Url = u.AbsoluteUri, Title = title.Length > 0 ? title : "Picture from " + host, Page = page });
        }
        if (l.Count == 0) throw new InvalidOperationException("this feed holds no pictures with an https link");
        return l;   // newest first, as the feed gives them
    }

    static string Attr(XmlNode n, string name)
    {
        XmlNode a = n.Attributes == null ? null : n.Attributes.GetNamedItem(name);
        return a == null ? "" : a.Value.Trim();
    }
}
