using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

namespace Kadraki
{
    public static class Lang
    {
        public static bool Greek;   // English unless the user picks Greek in the menu
        public static string T(string en, string el) { return Greek ? el : en; }
    }

    public class Artwork
    {
        public string Id = "", Title = "", Artist = "", Date = "", Source = "", PageUrl = "", ImageUrl = "";
        public string TitleEl = "", ArtistEl = "";               // when a Greek source gives them
        public string StoryEn = "", StoryEl = "";                // Wikipedia articles, for the story
        public string ShownTitle() { return Lang.T(Title, string.IsNullOrEmpty(TitleEl) ? Title : TitleEl); }
        public string Caption()
        {
            var s = ShownTitle();
            var by = Lang.T(Artist, string.IsNullOrEmpty(ArtistEl) ? Artist : ArtistEl);
            if (by.Length > 0) s += " — " + by;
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
            "en.wikipedia.org", "el.wikipedia.org", "commons.wikimedia.org", "upload.wikimedia.org", "thumb.wikimedia.org",
            "data.rijksmuseum.nl", "id.rijksmuseum.nl", "iiif.micr.io" };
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
                req.UserAgent = "Kadraki/1.16 (https://github.com/apoplous/art-wallpaper)";
                req.Accept = "application/json,image/*,*/*;q=0.5";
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
    }

    public static class Catalog
    {
        static string[] A(string s) { return s.Split('|'); }
        static Period P(string key, string en, string el, string artists)
        {
            return new Period { Key = key, LabelEn = en, LabelEl = el, Artists = A(artists) };
        }

        public static readonly Dictionary<string, string[]> Dutch = new Dictionary<string, string[]> {
            { "renaissance", A("Lucas van Leyden|Jan van Scorel|Maarten van Heemskerck|Cornelis Cornelisz. van Haarlem") },
            { "baroque", A("Rembrandt van Rijn|Johannes Vermeer|Frans Hals|Jan Havicksz. Steen|Jacob van Ruisdael|Pieter de Hooch|Judith Leyster|Hendrick Avercamp|Aelbert Cuyp|Meindert Hobbema|Paulus Potter|Gerard ter Borch|Gabriël Metsu|Willem Claesz. Heda|Rachel Ruysch|Adriaen Coorte|Jan van Goyen|Emanuel de Witte|Pieter Jansz. Saenredam|Nicolaes Maes|Willem van de Velde|Jan Asselijn|Cornelis Troost") },
            { "c19", A("George Hendrik Breitner|Jozef Israëls|Anton Mauve|Jacob Maris|Johan Barthold Jongkind|Willem Roelofs|Johannes Bosboom|Wijnand Nuijen") },
            { "impressionism", A("Vincent van Gogh|Isaac Israels|Willem Maris") },
            { "modern", A("Jan Toorop|Piet Mondriaan") },
        };

        public static readonly Period[] Periods = {
            P("renaissance", "Renaissance", "Αναγέννηση",
              "Botticelli|Raphael|Titian|Giovanni Bellini|Bruegel|Dürer|Cranach|Holbein|Veronese|Tintoretto|El Greco|Memling|Giorgione|Bronzino|Carpaccio|Mantegna|Leonardo da Vinci|Perugino|Ghirlandaio|Filippo Lippi|Fra Angelico|Correggio|Lorenzo Lotto|Parmigianino|Andrea del Sarto|Gerard David|Rogier van der Weyden|Jan van Eyck|Patinir"),
            P("baroque", "Baroque and 18th century", "Μπαρόκ και 18ος αιώνας",
              "Rembrandt|Vermeer|Caravaggio|Rubens|Velázquez|Poussin|Claude Lorrain|Ruisdael|Frans Hals|La Tour|Canaletto|Guardi|Watteau|Chardin|Fragonard|Tiepolo|Murillo|Zurbarán|Ribera|Van Dyck|Artemisia Gentileschi|Guido Reni|Cuyp|Hobbema|Jan Steen|Pieter de Hooch|Boucher|Vigée Le Brun|Gainsborough|Reynolds|Hogarth|Longhi"),
            P("c19", "19th century: Romanticism and Realism", "19ος αιώνας: ρομαντισμός και ρεαλισμός",
              "Joseph Mallord William Turner|John Constable|Caspar David Friedrich|Delacroix|Goya|Corot|Courbet|Jean-François Millet|Winslow Homer|Frederic Edwin Church|Thomas Cole|Aivazovsky|Ingres|Daubigny|Whistler|Sargent|Théodore Rousseau|Manet|Bierstadt|Asher B. Durand|John Frederick Kensett|Fantin-Latour|Bouguereau|Gérôme|Rosa Bonheur|Jongkind|Eakins|John Martin"),
            P("impressionism", "Impressionism and Post-Impressionism", "Ιμπρεσιονισμός και μετα-ιμπρεσιονισμός",
              "Monet|Renoir|Degas|Pissarro|Sisley|Berthe Morisot|Mary Cassatt|Caillebotte|Cézanne|Van Gogh|Gauguin|Seurat|Signac|Toulouse-Lautrec|Boudin|Sorolla|Guillaumin|Childe Hassam|Theodore Robinson|John Henry Twachtman|William Merritt Chase|Henri Edmond Cross|Émile Bernard"),
            P("modern", "Modern and abstract (to about 1930)", "Μοντέρνα και αφηρημένη (έως περίπου 1930)",
              "Klimt|Munch|Henri Rousseau|Vallotton|Hammershøi|Kandinsky|Paul Klee|Franz Marc|August Macke|Modigliani|Juan Gris|Vuillard|Bonnard|Odilon Redon|Marsden Hartley|Arthur Dove|Matisse|Derain|Vlaminck|Robert Delaunay|Kirchner|Jawlensky|Lyonel Feininger|Charles Demuth"),
        };
    }

    public class Sources
    {
        readonly Random rnd = new Random();

        public static int Pixels = 3840;   // longest side to ask for; the app lowers it for smaller screens

        // The connection test may draw while the wallpaper thread does, and Random is not made for that.
        T Pick<T>(IList<T> list) { lock (rnd) return list[rnd.Next(list.Count)]; }

        // The famous ("m") and the Greek works, by the marks in the last field of a line in Data.cs.
        // Key "" with forEveryone gives every work that was chosen by hand and suits any company; "x" marks those that do not.
        public static List<string> Room(string key, bool forEveryone = false)
        {
            var ids = new List<string>();
            foreach (var e in Works.Famous) { var f = e.Split('|'); if (key != "greek" && f[4].Contains(key) && f[4].Length > 0 && !(forEveryone && f[4].Contains("x"))) ids.Add("wiki:" + f[1]); }
            foreach (var e in Works.More) { var f = e.Split('|'); if (key != "greek" && f[5].Contains(key) && f[5].Length > 0 && !(forEveryone && f[5].Contains("x"))) ids.Add("file:" + f[1]); }
            foreach (var e in Works.Greek) { var f = e.Split('|'); if ((key == "greek" || f[5].Contains(key)) && !(forEveryone && f[5].Contains("x"))) ids.Add("greek:" + f[0]); }
            return ids;
        }

        // Something not shown yet or, when all have been, one of those shown longest ago.
        public string PickFresh(List<string> ids, List<string> recent, ICollection<string> skip)
        {
            var left = ids.FindAll(i => !skip.Contains(i));
            if (left.Count == 0) return null;
            var fresh = left.FindAll(i => !recent.Contains(i));
            if (fresh.Count > 0) return Pick(fresh);
            left.Sort((a, b) => recent.LastIndexOf(a).CompareTo(recent.LastIndexOf(b)));
            return Pick(left.GetRange(0, (left.Count + 1) / 2));
        }

        static readonly HashSet<string> nothing = new HashSet<string>();
        public Artwork ById(string id)
        {
            var name = id.Substring(id.IndexOf(':') + 1);
            if (id.StartsWith("greek:"))
            {
                foreach (var e in Works.Greek) if (e.StartsWith(name + "|")) return GreekWork(e, nothing);
                return null;
            }
            if (id.StartsWith("file:"))
            {
                foreach (var e in Works.More) if (e.IndexOf("|" + name + "|", StringComparison.Ordinal) == 1) return FamousWork(e, nothing);
                return null;
            }
            foreach (var e in Works.Famous) if (e.IndexOf("|" + name + "|", StringComparison.Ordinal) == 1) return FamousWork(e, nothing);
            return null;
        }

        Artwork FamousWork(string line, HashSet<string> skip)
        {
            var f = line.Split('|');
            if (f.Length == 6) return CommonsWork("file:" + f[1], f[1], f[2], f[2], f[3], f[3], f[4], skip);
            var art = Wiki(f[1], skip);
            if (art != null) { art.Artist = f[2]; art.Date = f[3]; }
            return art;
        }

        static List<string>[] byPeriod;
        static List<string> Famous(int period)
        {
            if (byPeriod == null)
            {
                var lists = new List<string>[Catalog.Periods.Length];
                for (int i = 0; i < lists.Length; i++) lists[i] = new List<string>();
                foreach (var e in Works.Famous) lists[e[0] - '0'].Add(e);
                foreach (var e in Works.More) lists[e[0] - '0'].Add(e);
                byPeriod = lists;
            }
            return byPeriod[period];
        }

        // Each source is drawn in proportion to the size of its collection
        // (the two large museum figures are estimates).
        public static int Weight(string source)
        {
            if (source == "met") return 1000;
            if (source == "cleveland") return 500;
            if (source == "rijks") return 450;
            if (source == "greek") return Works.Greek.Length;
            return Works.Famous.Length + Works.More.Length;
        }

        public string PickSource(IList<string> enabled)
        {
            int total = 0;
            foreach (var s in enabled) total += Weight(s);
            int n; lock (rnd) n = rnd.Next(total);
            foreach (var s in enabled) { n -= Weight(s); if (n < 0) return s; }
            return enabled[enabled.Count - 1];
        }

        // Returns null when this particular draw gives nothing usable; the caller simply tries again.
        public Artwork Draw(string source, Period p, HashSet<string> skip)
        {
            if (source == "met") return Met(Pick(p.Artists), skip);
            if (source == "cleveland") return Cleveland(Pick(p.Artists), skip);
            if (source == "rijks")
            {
                string[] dutch;
                return Catalog.Dutch.TryGetValue(p.Key, out dutch) ? Rijks(Pick(dutch), skip) : null;
            }
            if (source == "greek")
            {
                var left = new List<string>();
                foreach (var e in Works.Greek) if (!skip.Contains("greek:" + e.Split('|')[0])) left.Add(e);
                return left.Count == 0 ? null : GreekWork(Pick(left), skip);
            }
            return FamousWork(Pick(Famous(Array.IndexOf(Catalog.Periods, p))), skip);
        }

        static string Simple(string s)
        {
            var b = new StringBuilder();
            foreach (var ch in s.Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) b.Append(ch == '-' ? ' ' : char.ToLowerInvariant(ch));
            return b.ToString().Trim();
        }

        // Guards against "Workshop of ...", "After ..." and namesakes: the wanted name must end the credited one,
        // so "Raphael" no longer accepts "Raphaelle Peale", nor "Friedrich" a "Friedrich Nerly".
        public static bool ArtistMatches(string credited, string wanted)
        {
            var c = Simple(credited); var w = Simple(wanted);
            foreach (var bad in new[] { "after ", "attributed", "workshop", "follower", "imitator", "copy", "style of", "school of", "circle of", "manner of" })
                if (c.Contains(bad)) return false;
            foreach (var stop in new[] { " (", "," }) { int i = c.IndexOf(stop, StringComparison.Ordinal); if (i > 0) c = c.Substring(0, i); }
            foreach (var tail in new[] { " the elder", " the younger", " van rijn", " y lucientes" }) if (c.EndsWith(tail)) c = c.Substring(0, c.Length - tail.Length);
            return c == w || c.EndsWith(" " + w);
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

        public Artwork Rijks(string artist, HashSet<string> skip)
        {
            var r = Net.Json("https://data.rijksmuseum.nl/search/collection?type=painting&imageAvailable=true&creator=" + Uri.EscapeDataString(artist));
            var items = Net.L(Net.O(r, "orderedItems"));
            for (int attempt = 0; attempt < 4 && items.Count > 0; attempt++)
            {
                int i = rnd.Next(items.Count);
                var url = Net.S(items[i], "id");
                items.RemoveAt(i);
                var id = "rijks:" + url.Substring(url.LastIndexOf('/') + 1);
                if (skip.Contains(id)) continue;
                var art = ParseRijks(Net.Get(url + "?_profile=edm"));
                if (art == null) continue;
                art.Id = id; art.Artist = artist;
                return art;
            }
            return null;
        }

        static Artwork ParseRijks(byte[] xml)
        {
            const string Edm = "http://www.europeana.eu/schemas/edm/", Dc = "http://purl.org/dc/elements/1.1/",
                         Terms = "http://purl.org/dc/terms/", Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
            var doc = new System.Xml.XmlDocument();
            doc.XmlResolver = null;
            using (var m = new MemoryStream(xml)) doc.Load(m);
            Func<string, string, string> link = (ns, name) =>
            {
                var n = doc.GetElementsByTagName(name, ns);
                return n.Count == 0 ? "" : ((System.Xml.XmlElement)n[0]).GetAttribute("resource", Rdf);
            };
            Func<string, string, string> text = (ns, name) =>
            {
                string any = "";
                foreach (System.Xml.XmlElement e in doc.GetElementsByTagName(name, ns))
                {
                    if (e.GetAttribute("xml:lang") == "en") return e.InnerText;
                    if (any.Length == 0) any = e.InnerText;
                }
                return any;
            };
            var img = link(Edm, "isShownBy");
            var rights = link(Edm, "rights");
            if (img.Length == 0 || !(rights.Contains("publicdomain"))) return null;
            // ask the image server for at most that many pixels a side; the originals can be enormous
            img = img.Replace("/full/max/", "/full/!" + Pixels + "," + Pixels + "/");
            return new Artwork { Title = text(Dc, "title"), Date = text(Terms, "created"), Source = "Rijksmuseum",
                PageUrl = link(Edm, "isShownAt"), ImageUrl = img };
        }

        public Artwork GreekWork(string entry, HashSet<string> skip)
        {
            var f = entry.Split('|');
            return CommonsWork("greek:" + f[0], f[0], f[1], f[2], f[3], f[4], null, skip);
        }

        Artwork CommonsWork(string id, string file, string artist, string artistEl, string title, string titleEl, string date, HashSet<string> skip)
        {
            if (skip.Contains(id)) return null;
            var r = Net.Json("https://commons.wikimedia.org/w/api.php?action=query&format=json&prop=imageinfo&iiprop=url%7Cextmetadata&iiurlwidth=" + Pixels + "&iiextmetadatafilter=LicenseShortName&titles=" + Uri.EscapeDataString("File:" + file));
            var pages = Net.O(Net.O(r, "query"), "pages") as IDictionary<string, object>;
            if (pages == null) return null;
            foreach (var page in pages.Values)
            {
                var info = Net.L(Net.O(page, "imageinfo"));
                if (info.Count == 0) continue;
                var licence = Net.S(Net.O(Net.O(info[0], "extmetadata"), "LicenseShortName"), "value");
                if (licence != "Public domain" && licence != "CC0") continue;
                return new Artwork { Id = id, Artist = artist, ArtistEl = artistEl, Title = title, TitleEl = titleEl, Date = date ?? "", StoryEn = artist, StoryEl = artistEl, Source = "Wikimedia Commons",
                    PageUrl = Net.S(info[0], "descriptionurl"), ImageUrl = Net.S(info[0], "thumburl") };
            }
            return null;
        }

        // "The Milkmaid (Vermeer)" -> "The Milkmaid"
        static string Plain(string s) { return System.Text.RegularExpressions.Regex.Replace(s, @" \([^)]*\)$", ""); }

        // First lines of the Wikipedia article: Greek when the menu is Greek and the article exists. Null if there is none.
        public static string[] Story(Artwork a)
        {
            var tries = new List<string[]> { new[] { "en", a.StoryEn }, new[] { "el", a.StoryEl } };
            if (Lang.Greek) tries.Reverse();
            foreach (var t in tries)
            {
                if (string.IsNullOrEmpty(t[1])) continue;
                var r = Net.Json("https://" + t[0] + ".wikipedia.org/w/api.php?action=query&format=json&redirects=1&prop=extracts&exintro=1&explaintext=1&titles=" + Uri.EscapeDataString(t[1]));
                var pages = Net.O(Net.O(r, "query"), "pages") as IDictionary<string, object>;
                if (pages == null) continue;
                foreach (var p in pages.Values)
                {
                    var text = Net.S(p, "extract").Trim();
                    if (text.Length > 0) return new[] { Shorten(text), "https://" + t[0] + ".wikipedia.org/?curid=" + Net.S(p, "pageid") };
                }
            }
            return null;
        }

        public static string Shorten(string s)
        {
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\s*\n+\s*", " ");
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\(\s*[;,]?\s*\)", "").Replace("  ", " ");
            if (s.Length <= 700) return s;
            s = s.Substring(0, 700);
            int cut = -1;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(s, @"[\p{Ll}\d)»”""]{3}[.;!](?=\s+[\p{Lu}""«“])")) cut = m.Index + m.Length;
            return cut > 150 ? s.Substring(0, cut) : s.Substring(0, s.LastIndexOf(' ')) + "…";
        }

        public Artwork Wiki(string article, HashSet<string> skip)
        {
            var id = "wiki:" + article;
            if (skip.Contains(id)) return null;
            var r = Net.Json("https://en.wikipedia.org/w/api.php?action=query&format=json&redirects=1&prop=pageimages%7Clanglinks&lllang=el&piprop=thumbnail&pithumbsize=" + Pixels + "&pilicense=free&titles=" + Uri.EscapeDataString(article));
            var pages = Net.O(Net.O(r, "query"), "pages") as IDictionary<string, object>;
            if (pages == null) return null;
            foreach (var page in pages.Values)
            {
                var img = Net.S(Net.O(page, "thumbnail"), "source");
                if (img.Length == 0) continue;
                var title = Net.S(page, "title");
                var links = Net.L(Net.O(page, "langlinks"));
                var greek = links.Count > 0 ? Net.S(links[0], "*") : "";
                return new Artwork { Id = id, Title = Plain(title), TitleEl = Plain(greek), StoryEn = title, StoryEl = greek, Source = "Wikipedia / Wikimedia Commons",
                    PageUrl = "https://en.wikipedia.org/wiki/" + Uri.EscapeDataString(title.Replace(' ', '_')), ImageUrl = img };
            }
            return null;
        }
    }

    // Brings the settings over from the folder used under the app's former name (Art Wallpaper).
    public static class Migration
    {
        public static void MoveData(string oldDir, string newDir)
        {
            if (!Directory.Exists(oldDir)) return;
            var cache = Path.Combine(newDir, "cache");
            Directory.CreateDirectory(cache);
            var oldSettings = Path.Combine(oldDir, "settings.json");
            var newSettings = Path.Combine(newDir, "settings.json");
            if (!File.Exists(newSettings) && File.Exists(oldSettings))
            {
                var oldCache = Path.Combine(oldDir, "cache");
                if (Directory.Exists(oldCache))
                    foreach (var f in Directory.GetFiles(oldCache, "*.jpg")) File.Copy(f, Path.Combine(cache, Path.GetFileName(f)), true);
                File.Copy(oldSettings, newSettings);
            }
            Directory.Delete(oldDir, true);
        }
    }

    // Removes the autostart entry, the data folder and the program file.
    public static class Uninstaller
    {
        public static void Start(string dataDir, string exePath)
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                if (k != null) k.DeleteValue("Kadraki", false);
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

    // Sets the wallpaper, on Windows 8 and later with a separate picture for the shape of each screen.
    public static class Desktop
    {
        [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }

        [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDesktopWallpaper
        {
            void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] string file);
            [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor);
            [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
            uint GetMonitorDevicePathCount();
            Rect GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor);
        }
        [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")] class DesktopWallpaper { }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SystemParametersInfo(int action, int param, string value, int flags);

        // Screen path and size. Empty when Windows does not offer the interface.
        public static List<KeyValuePair<string, Size>> Screens()
        {
            var list = new List<KeyValuePair<string, Size>>();
            try
            {
                var d = (IDesktopWallpaper)new DesktopWallpaper();
                uint n = d.GetMonitorDevicePathCount();
                for (uint i = 0; i < n; i++)
                    try
                    {
                        var path = d.GetMonitorDevicePathAt(i);
                        var r = d.GetMonitorRECT(path);
                        if (r.Right > r.Left && r.Bottom > r.Top) list.Add(new KeyValuePair<string, Size>(path, new Size(r.Right - r.Left, r.Bottom - r.Top)));
                    }
                    catch (COMException) { } // a screen that is remembered but not connected
            }
            catch (Exception) { list.Clear(); }
            return list;
        }

        // files: size as "1920x1080" -> picture; main: the picture for the primary screen
        public static void Set(Dictionary<string, string> files, string main)
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", true))
            {
                k.SetValue("WallpaperStyle", "10");
                k.SetValue("TileWallpaper", "0");
            }
            if (!SystemParametersInfo(20, 0, main, 3)) throw new System.ComponentModel.Win32Exception();
            if (files.Count < 2) return;
            var d = (IDesktopWallpaper)new DesktopWallpaper();
            foreach (var s in Screens())
            {
                string f;
                if (files.TryGetValue(Key(s.Value), out f)) d.SetWallpaper(s.Key, f);
            }
        }

        public static string Key(Size s) { return s.Width + "x" + s.Height; }
    }

    public static class Composer
    {
        // Whole painting, never cropped, on a dark background taken from its own colours.
        public static void Compose(byte[] data, Artwork art, int w, int h, bool caption, string outPath, bool dim = false)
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
                    if (dim) using (var g = Graphics.FromImage(canvas)) using (var shade = new SolidBrush(Color.FromArgb(95, 0, 0, 0))) g.FillRectangle(shade, 0, 0, w, h);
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
