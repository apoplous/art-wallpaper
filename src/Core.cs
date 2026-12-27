using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace ArtWallpaper
{
    public static class Lang
    {
        public static bool Greek;   // English unless the user picks Greek in the menu
        public static string T(string en, string el) { return Greek ? el : en; }
    }

    public class Artwork
    {
        public string Id = "", Title = "", Artist = "", Date = "", Source = "", PageUrl = "", ImageUrl = "";
        public string Caption()
        {
            var s = Title;
            if (Artist.Length > 0) s += " — " + Artist;
            if (Date.Length > 0) s += ", " + Date;
            return s;
        }
    }

    // The only place in the program that talks to the network.
    public static class Net
    {
        public static readonly string[] AllowedHosts = {
            "collectionapi.metmuseum.org", "images.metmuseum.org", "images2.metmuseum.org",
            "openaccess-api.clevelandart.org", "openaccess-cdn.clevelandart.org",
            "en.wikipedia.org", "upload.wikimedia.org" };
        public static Func<string, byte[]> Override; // used by tests only
        const int MaxBytes = 80 * 1024 * 1024;

        public static void CheckUrl(Uri u)
        {
            if (u.Scheme != "https" || Array.IndexOf(AllowedHosts, u.Host.ToLowerInvariant()) < 0)
                throw new InvalidOperationException(Lang.T("Address not allowed: ", "Μη επιτρεπτή διεύθυνση: ") + u.Scheme + "://" + u.Host);
        }

        public static byte[] Get(string url)
        {
            var u = new Uri(url);
            for (int hop = 0; hop < 5; hop++)
            {
                CheckUrl(u);
                if (Override != null) return Override(u.AbsoluteUri);
                var req = (HttpWebRequest)WebRequest.Create(u);
                req.UserAgent = "ArtWallpaper/1.4 (https://github.com/apoplous/art-wallpaper)";
                req.Accept = "application/json,image/*";
                req.AllowAutoRedirect = false;   // every redirect is checked against the list
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                req.Timeout = 30000;
                req.ReadWriteTimeout = 60000;
                using (var res = (HttpWebResponse)req.GetResponse())
                {
                    int code = (int)res.StatusCode;
                    if (code >= 300 && code < 400) { u = new Uri(u, res.Headers["Location"]); continue; }
                    using (var s = res.GetResponseStream())
                    using (var m = new MemoryStream())
                    {
                        var buf = new byte[65536]; int n;
                        while ((n = s.Read(buf, 0, buf.Length)) > 0)
                        {
                            m.Write(buf, 0, n);
                            if (m.Length > MaxBytes) throw new IOException(Lang.T("File too large", "Πολύ μεγάλο αρχείο"));
                        }
                        return m.ToArray();
                    }
                }
            }
            throw new IOException(Lang.T("Too many redirects", "Πάρα πολλές ανακατευθύνσεις"));
        }

        public static IDictionary<string, object> Json(string url)
        {
            var js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            return (IDictionary<string, object>)js.DeserializeObject(Encoding.UTF8.GetString(Get(url)));
        }

        public static string S(object o, string key)
        {
            var d = o as IDictionary<string, object>;
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return "";
            return Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
        }
        public static object O(object o, string key)
        {
            var d = o as IDictionary<string, object>;
            object v;
            return d != null && d.TryGetValue(key, out v) ? v : null;
        }
        public static List<object> L(object o)
        {
            var list = new List<object>();
            var e = o as IEnumerable;
            if (e != null && !(o is string)) foreach (var x in e) list.Add(x);
            return list;
        }
    }

    public class Period
    {
        public string Key, LabelEn, LabelEl;
        public string Label { get { return Lang.T(LabelEn, LabelEl); } }
        public string[] Artists;     // searched in the Met and Cleveland
        public string[] Famous;      // English Wikipedia article titles
    }

    public static class Catalog
    {
        static string[] A(string s) { return s.Split('|'); }
        static Period P(string key, string en, string el, string artists, string famous)
        {
            return new Period { Key = key, LabelEn = en, LabelEl = el, Artists = A(artists), Famous = A(famous) };
        }

        public static readonly Period[] Periods = {
            P("renaissance", "Renaissance", "Αναγέννηση",
              "Botticelli|Raphael|Titian|Bellini|Bruegel|Dürer|Cranach|Holbein|Veronese|Tintoretto|El Greco|Memling|Giorgione|Bronzino|Carpaccio|Mantegna",
              "The Birth of Venus|Primavera (Botticelli)|Mona Lisa|The School of Athens|The Arnolfini Portrait|Hunters in the Snow|The Tower of Babel (Bruegel)|Venus of Urbino|Lady with an Ermine|The Garden of Earthly Delights|Sistine Madonna|The Tempest (Giorgione)|The Ambassadors (Holbein)"),
            P("baroque", "Baroque and 18th century", "Μπαρόκ και 18ος αιώνας",
              "Rembrandt|Vermeer|Caravaggio|Rubens|Velázquez|Poussin|Claude Lorrain|Ruisdael|Frans Hals|La Tour|Canaletto|Guardi|Watteau|Chardin|Fragonard|Tiepolo",
              "The Night Watch|Girl with a Pearl Earring|The Milkmaid (Vermeer)|View of Delft|Las Meninas|The Calling of Saint Matthew|The Swing (Fragonard)|The Art of Painting|The Embarkation for Cythera"),
            P("c19", "19th century: Romanticism and Realism", "19ος αιώνας: ρομαντισμός και ρεαλισμός",
              "Turner|Constable|Friedrich|Delacroix|Goya|Corot|Courbet|Millet|Winslow Homer|Frederic Edwin Church|Thomas Cole|Aivazovsky|Ingres|Daubigny|Whistler|Sargent",
              "Wanderer above the Sea of Fog|The Fighting Temeraire|Liberty Leading the People|The Raft of the Medusa|The Hay Wain|The Gleaners|Ophelia (Millais)|The Ninth Wave|Whistler's Mother|The Great Wave off Kanagawa|Rain, Steam and Speed – The Great Western Railway"),
            P("impressionism", "Impressionism and Post-Impressionism", "Ιμπρεσιονισμός και μετα-ιμπρεσιονισμός",
              "Monet|Renoir|Degas|Pissarro|Sisley|Berthe Morisot|Mary Cassatt|Caillebotte|Cézanne|Van Gogh|Gauguin|Seurat|Signac|Toulouse-Lautrec|Boudin|Sorolla",
              "Impression, Sunrise|The Starry Night|Café Terrace at Night|Sunflowers (Van Gogh series)|Luncheon of the Boating Party|Bal du moulin de la Galette|A Sunday Afternoon on the Island of La Grande Jatte|Paris Street; Rainy Day|Wheatfield with Crows|The Card Players|The Floor Scrapers|Starry Night Over the Rhône"),
            P("modern", "Modern and abstract (to about 1930)", "Μοντέρνα και αφηρημένη (έως περίπου 1930)",
              "Klimt|Munch|Redon|Henri Rousseau|Vallotton|Hammershøi|Kandinsky|Paul Klee|Franz Marc|August Macke|Modigliani|Juan Gris|Vuillard|Bonnard|Odilon Redon|Marsden Hartley|Arthur Dove",
              "The Kiss (Klimt)|The Scream|Composition VII|Black Square|The Sleeping Gypsy|The Dream (Rousseau painting)|Senecio (Klee)|Broadway Boogie Woogie|Composition with Red, Blue and Yellow|Blue Horse I|The Tower of Blue Horses|Fate of the Animals|Dance (Matisse)|White on White|Victory Boogie Woogie|Portrait of Adele Bloch-Bauer I|Death and Life"),
        };
    }

    public class Sources
    {
        readonly Random rnd = new Random();

        T Pick<T>(IList<T> list) { return list[rnd.Next(list.Count)]; }

        // Returns null when this particular draw gives nothing usable; the caller simply tries again.
        public Artwork Draw(string source, Period p, HashSet<string> skip)
        {
            if (source == "met") return Met(Pick(p.Artists), skip);
            if (source == "cleveland") return Cleveland(Pick(p.Artists), skip);
            return Wiki(Pick(p.Famous), skip);
        }

        // Guards against "Workshop of ...", "After ..." and namesakes that only match loosely.
        public static bool ArtistMatches(string credited, string wanted)
        {
            var c = credited.ToLowerInvariant();
            foreach (var bad in new[] { "after ", "workshop", "follower", "imitator", "copy", "style of", "school of", "circle of", "manner of" })
                if (c.Contains(bad)) return false;
            return c.Contains(wanted.ToLowerInvariant());
        }

        public Artwork Met(string artist, HashSet<string> skip)
        {
            var r = Net.Json("https://collectionapi.metmuseum.org/public/collection/v1.1/search?hasImages=true&artistOrCulture=true&medium=Paintings&offset=0&limit=100&q=" + Uri.EscapeDataString(artist));
            var ids = Net.L(Net.O(r, "objectIDs"));
            for (int attempt = 0; attempt < 6 && ids.Count > 0; attempt++)
            {
                int i = rnd.Next(ids.Count);
                var id = Convert.ToString(ids[i]);
                ids.RemoveAt(i);
                if (skip.Contains("met:" + id)) continue;
                var o = Net.Json("https://collectionapi.metmuseum.org/public/collection/v1/objects/" + id);
                if (!Net.S(o, "isPublicDomain").Equals("true", StringComparison.OrdinalIgnoreCase)) continue;
                var img = Net.S(o, "primaryImage");
                var name = Net.S(o, "artistDisplayName");
                if (img.Length == 0 || !ArtistMatches((Net.S(o, "artistPrefix") + " " + name).Trim(), artist)) continue;
                return new Artwork { Id = "met:" + id, Title = Net.S(o, "title"), Artist = name, Date = Net.S(o, "objectDate"),
                    Source = "The Metropolitan Museum of Art", PageUrl = Net.S(o, "objectURL"), ImageUrl = img };
            }
            return null;
        }

        public Artwork Cleveland(string artist, HashSet<string> skip)
        {
            var r = Net.Json("https://openaccess-api.clevelandart.org/api/artworks/?cc0=1&has_image=1&type=Painting&limit=60&artists=" + Uri.EscapeDataString(artist));
            var list = new List<Artwork>();
            foreach (var o in Net.L(Net.O(r, "data")))
            {
                var images = Net.O(o, "images");
                var img = Net.S(Net.O(images, "print"), "url");
                if (img.Length == 0) img = Net.S(Net.O(images, "web"), "url");
                var creators = Net.L(Net.O(o, "creators"));
                var who = creators.Count > 0 ? Net.S(creators[0], "description") : "";
                var id = "cma:" + Net.S(o, "id");
                if (img.Length == 0 || skip.Contains(id) || !ArtistMatches(who, artist)) continue;
                int paren = who.IndexOf(" (", StringComparison.Ordinal);
                list.Add(new Artwork { Id = id, Title = Net.S(o, "title"), Artist = paren > 0 ? who.Substring(0, paren) : who,
                    Date = Net.S(o, "creation_date"), Source = "The Cleveland Museum of Art", PageUrl = Net.S(o, "url"), ImageUrl = img });
            }
            return list.Count == 0 ? null : Pick(list);
        }

        public Artwork Wiki(string article, HashSet<string> skip)
        {
            var id = "wiki:" + article;
            if (skip.Contains(id)) return null;
            var r = Net.Json("https://en.wikipedia.org/w/api.php?action=query&format=json&redirects=1&prop=pageimages&piprop=thumbnail&pithumbsize=3840&pilicense=free&titles=" + Uri.EscapeDataString(article));
            var pages = Net.O(Net.O(r, "query"), "pages") as IDictionary<string, object>;
            if (pages == null) return null;
            foreach (var page in pages.Values)
            {
                var img = Net.S(Net.O(page, "thumbnail"), "source");
                if (img.Length == 0) continue;
                var title = Net.S(page, "title");
                return new Artwork { Id = id, Title = title, Source = "Wikipedia / Wikimedia Commons",
                    PageUrl = "https://en.wikipedia.org/wiki/" + Uri.EscapeDataString(title.Replace(' ', '_')), ImageUrl = img };
            }
            return null;
        }
    }

    // Removes the autostart entry, the data folder and the program file.
    public static class Uninstaller
    {
        public static void Start(string dataDir, string exePath)
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                if (k != null) k.DeleteValue("ArtWallpaper", false);
            // A running exe cannot delete itself, so a hidden command does it a few seconds after we exit.
            // The paths travel as variables, so characters like & or % in a user name are harmless.
            var p = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                "/d /v:on /c \"ping 127.0.0.1 -n 4 >nul & del /f /q \"!AW_EXE!\" & rmdir /s /q \"!AW_DIR!\"\"");
            p.UseShellExecute = false;
            p.CreateNoWindow = true;
            p.WorkingDirectory = Environment.SystemDirectory;
            p.EnvironmentVariables["AW_EXE"] = exePath;
            p.EnvironmentVariables["AW_DIR"] = dataDir;
            System.Diagnostics.Process.Start(p);
        }
    }

    public static class Composer
    {
        // Whole painting, never cropped, on a dark background taken from its own colours.
        public static void Compose(byte[] data, Artwork art, int w, int h, bool caption, string outPath)
        {
            using (var ms = new MemoryStream(data))
            using (var src = Image.FromStream(ms))
            {
                if (Math.Max(src.Width, src.Height) < 700) throw new InvalidDataException(Lang.T("Image too small", "Πολύ μικρή εικόνα"));
                Color bg;
                using (var one = new Bitmap(8, 8))
                {
                    using (var g = Graphics.FromImage(one)) g.DrawImage(src, 0, 0, 8, 8);
                    int r = 0, gr = 0, b = 0;
                    for (int x = 0; x < 8; x++) for (int y = 0; y < 8; y++) { var c = one.GetPixel(x, y); r += c.R; gr += c.G; b += c.B; }
                    bg = Color.FromArgb(r / 64 * 28 / 100, gr / 64 * 28 / 100, b / 64 * 28 / 100);
                }
                using (var canvas = new Bitmap(w, h, PixelFormat.Format24bppRgb))
                {
                    using (var g = Graphics.FromImage(canvas))
                    {
                        g.Clear(bg);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        int side = (int)(w * 0.03), top = (int)(h * 0.04), bottom = (int)(h * 0.10); // room for taskbar and caption
                        double k = Math.Min((double)(w - 2 * side) / src.Width, (double)(h - top - bottom) / src.Height);
                        int dw = (int)(src.Width * k), dh = (int)(src.Height * k);
                        g.DrawImage(src, new Rectangle((w - dw) / 2, top + (h - top - bottom - dh) / 2, dw, dh));
                        if (caption)
                        {
                            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                            using (var f = new Font("Segoe UI", Math.Max(12, h / 75), GraphicsUnit.Pixel))
                            using (var br = new SolidBrush(Color.FromArgb(190, 235, 235, 235)))
                            using (var sf = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                                g.DrawString(art.Caption(), f, br, new RectangleF(side, h - bottom + h / 100f, w - 2 * side, h / 40f + 8), sf);
                        }
                    }
                    ImageCodecInfo jpg = null;
                    foreach (var c in ImageCodecInfo.GetImageEncoders()) if (c.MimeType == "image/jpeg") jpg = c;
                    using (var ep = new EncoderParameters(1))
                    {
                        ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 95L);
                        canvas.Save(outPath, jpg, ep);
                    }
                }
            }
        }
    }
}
