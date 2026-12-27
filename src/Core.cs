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
            "en.wikipedia.org", "commons.wikimedia.org", "upload.wikimedia.org",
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
                req.UserAgent = "ArtWallpaper/1.5 (https://github.com/apoplous/art-wallpaper)";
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
        public string[] Famous;      // English Wikipedia article titles
    }

    public static class Catalog
    {
        static string[] A(string s) { return s.Split('|'); }
        static Period P(string key, string en, string el, string artists, string famous)
        {
            return new Period { Key = key, LabelEn = en, LabelEl = el, Artists = A(artists), Famous = A(famous) };
        }

        public static readonly Dictionary<string, string[]> Dutch = new Dictionary<string, string[]> {
            { "renaissance", A("Lucas van Leyden|Jan van Scorel|Maarten van Heemskerck|Joachim Beuckelaer|Cornelis Cornelisz. van Haarlem") },
            { "baroque", A("Rembrandt van Rijn|Johannes Vermeer|Frans Hals|Jan Havicksz. Steen|Jacob van Ruisdael|Pieter de Hooch|Judith Leyster|Hendrick Avercamp|Aelbert Cuyp|Meindert Hobbema|Paulus Potter|Gerard ter Borch|Gabriël Metsu|Willem Claesz. Heda|Rachel Ruysch|Adriaen Coorte|Jan van Goyen|Emanuel de Witte|Pieter Jansz. Saenredam|Nicolaes Maes|Willem van de Velde|Jan Asselijn|Cornelis Troost") },
            { "c19", A("George Hendrik Breitner|Jozef Israëls|Anton Mauve|Jacob Maris|Johan Barthold Jongkind|Willem Roelofs|Johannes Bosboom|Wijnand Nuijen") },
            { "impressionism", A("Vincent van Gogh|Isaac Israels|Willem Maris") },
            { "modern", A("Jan Toorop|Piet Mondriaan|Leo Gestel") },
        };

        // Greek painters: hand-picked files on Wikimedia Commons (file | artist | artist in Greek | title | title in Greek).
        public static readonly string[] Greek = {
            "Gysis Nikolaos After the destruction of Psara.jpg|Nikolaos Gyzis|Νικόλαος Γύζης|After the Destruction of Psara|Μετά την καταστροφή των Ψαρών",
            "Gysis Nikolaos Koukou.jpg|Nikolaos Gyzis|Νικόλαος Γύζης|Peek-a-boo|Κούκου",
            "Gysis, Nicholas — Siegesfeier im Jahr 1870 — 1871.JPG|Nikolaos Gyzis|Νικόλαος Γύζης|Victory Celebration|Επινίκια",
            "George Iakovidis - Children's Concert.JPG|Georgios Jakobides|Γεώργιος Ιακωβίδης|Children's Concert|Παιδική συναυλία",
            "Georgios Jakobides - Peek a boo (ca.1896).jpg|Georgios Jakobides|Γεώργιος Ιακωβίδης|Peek-a-boo|Κούκου",
            "Γεώργιος Ιακωβίδης - Μητρική στοργή.jpg|Georgios Jakobides|Γεώργιος Ιακωβίδης|A Mother's Love|Μητρική στοργή",
            "Lytras-nikiforos-pyrpolisi-tourkikis-navarhidas-apo-kanari.jpeg|Nikiforos Lytras|Νικηφόρος Λύτρας|Kanaris Burns the Turkish Flagship|Η πυρπόληση της τουρκικής ναυαρχίδας από τον Κανάρη",
            "Lytras Nikephoros - The Dirge in Psara (before 1888).jpg|Nikiforos Lytras|Νικηφόρος Λύτρας|The Dirge in Psara|Το μοιρολόι στα Ψαρά",
            "Nikiforos Lytras - Awaiting (ca. 1895-1900).jpg|Nikiforos Lytras|Νικηφόρος Λύτρας|Awaiting|Η αναμονή",
            "1872 Volanakis Boats and children on the beach National Gallery - Corfu Annex anagoria.jpg|Konstantinos Volanakis|Κωνσταντίνος Βολανάκης|Boats and Children on the Beach|Βάρκες και παιδιά στην ακτή",
            "Constantine Volanakis - After the inauguration, Corinth canal 1893.jpg|Konstantinos Volanakis|Κωνσταντίνος Βολανάκης|After the Opening of the Corinth Canal|Μετά τα εγκαίνια της διώρυγας της Κορίνθου",
            "Constantine Volanakis - The Pier (1875).jpg|Konstantinos Volanakis|Κωνσταντίνος Βολανάκης|The Pier|Η αποβάθρα",
            "Constantinos Volanakis Fishing light oil-on-canvas-63x114cm-1899.jpg|Konstantinos Volanakis|Κωνσταντίνος Βολανάκης|Fishing by Lamplight|Πυροφάνι",
            "Κωνσταντίνος Βολανάκης - Η διάβαση.jpg|Konstantinos Volanakis|Κωνσταντίνος Βολανάκης|The Crossing|Η διάβαση",
            "Βολανάκης, Κωνσταντίνος - Αραγμένα καράβια, π. 1886-1890.jpg|Konstantinos Volanakis|Κωνσταντίνος Βολανάκης|Moored Ships|Αραγμένα καράβια",
            "Volanakis Constantine Along the coast.jpg|Konstantinos Volanakis|Κωνσταντίνος Βολανάκης|Along the Coast|Κατά μήκος της ακτής",
            "Theodoros Vryzakis - The sortie of Missolonghi.jpg|Theodoros Vryzakis|Θεόδωρος Βρυζάκης|The Sortie of Missolonghi|Η έξοδος του Μεσολογγίου",
            "Η άφιξη του Λόρδου Βύρωνα στο Μεσολόγγι.jpg|Theodoros Vryzakis|Θεόδωρος Βρυζάκης|Lord Byron Arrives at Missolonghi|Η υποδοχή του Λόρδου Βύρωνα στο Μεσολόγγι",
            "\"Two Warriors\" (1855) - Theodoros Vryzakis (1819-1878).jpg|Theodoros Vryzakis|Θεόδωρος Βρυζάκης|Two Warriors|Δύο πολεμιστές",
            "Periclès Pantazis - L' Enfant au cerceau.jpg|Periklis Pantazis|Περικλής Πανταζής|Child with a Hoop|Το παιδί με το στεφάνι",
            "Périclès Pantazis-La plage à Blankenbergh.jpg|Periklis Pantazis|Περικλής Πανταζής|The Beach at Blankenberge|Η παραλία του Μπλάνκενμπεργκε",
            "Pantazis - La colline sablonneuse.jpg|Periklis Pantazis|Περικλής Πανταζής|The Sandy Hill|Ο αμμόλοφος",
            "Stilleven met vruchten, Périclès Pantazis, 1873, Koninklijk Museum voor Schone Kunsten Gent, 1931-C.jpg|Periklis Pantazis|Περικλής Πανταζής|Still Life with Fruit|Νεκρή φύση με φρούτα",
            "1883 Pantazis Landscape National Gallery - Corfu Annex anagoria.jpg|Periklis Pantazis|Περικλής Πανταζής|Landscape|Τοπίο",
            "Savvidis-Hookah.jpg|Symeon Sabbides|Συμεών Σαββίδης|The Hookah|Ναργιλές",
            "Savvidis-Excursion.jpg|Symeon Sabbides|Συμεών Σαββίδης|The Excursion|Εκδρομή",
            "Savvidis-Pink.jpg|Symeon Sabbides|Συμεών Σαββίδης|Study in Pink|Σπουδή σε ροζ",
            "Επιστροφή από την Αίγυπτο.jpg|Symeon Sabbides|Συμεών Σαββίδης|Return from Egypt|Επιστροφή από την Αίγυπτο",
            "1908 Roilos Akropolis National Gallery - Corfu Annex anagoria.jpg|Georgios Roilos|Γεώργιος Ροϊλός|The Acropolis|Η Ακρόπολη",
            "Roilos-georgios-plystres-venetia.jpeg|Georgios Roilos|Γεώργιος Ροϊλός|Washerwomen in Venice|Πλύστρες στη Βενετία",
            "Nikolaos Lytras The milk.jpg|Nikolaos Lytras|Νικόλαος Λύτρας|The Milk|Το γάλα",
            "Nikolaos Lytras Kyveli c1920.jpg|Nikolaos Lytras|Νικόλαος Λύτρας|Kyveli|Κυβέλη",
            "Nikolaos Lytras Penteli oil on canvas 45x71cm 1915-1920.jpg|Nikolaos Lytras|Νικόλαος Λύτρας|Penteli|Πεντέλη",
            "Νίκος Λύτρας, Το γαϊδουράκι.jpg|Nikolaos Lytras|Νικόλαος Λύτρας|The Little Donkey|Το γαϊδουράκι",
            "Λύτρας Νίκος - Βάρκα με πανί (Πάνορμος, Τήνος), π. 1925.jpg|Nikolaos Lytras|Νικόλαος Λύτρας|Sailing Boat, Panormos, Tinos|Βάρκα με πανί (Πάνορμος, Τήνος)",
        };

        public static readonly Period[] Periods = {
            P("renaissance", "Renaissance", "Αναγέννηση",
              "Botticelli|Raphael|Titian|Bellini|Bruegel|Dürer|Cranach|Holbein|Veronese|Tintoretto|El Greco|Memling|Giorgione|Bronzino|Carpaccio|Mantegna|Leonardo|Perugino|Ghirlandaio|Filippo Lippi|Fra Angelico|Correggio|Lorenzo Lotto|Parmigianino|Andrea del Sarto|Gerard David|Rogier van der Weyden|Jan van Eyck|Patinir",
              "The Birth of Venus|Primavera (Botticelli)|Mona Lisa|The School of Athens|The Arnolfini Portrait|Hunters in the Snow|The Tower of Babel (Bruegel)|Venus of Urbino|Lady with an Ermine|The Garden of Earthly Delights|Sistine Madonna|The Tempest (Giorgione)|The Ambassadors (Holbein)|The Creation of Adam|The Last Supper (Leonardo)|The Annunciation (Leonardo)|The Triumph of Galatea"),
            P("baroque", "Baroque and 18th century", "Μπαρόκ και 18ος αιώνας",
              "Rembrandt|Vermeer|Caravaggio|Rubens|Velázquez|Poussin|Claude Lorrain|Ruisdael|Frans Hals|La Tour|Canaletto|Guardi|Watteau|Chardin|Fragonard|Tiepolo|Murillo|Zurbarán|Ribera|Van Dyck|Artemisia Gentileschi|Guido Reni|Cuyp|Hobbema|Jan Steen|Pieter de Hooch|Boucher|Vigée Le Brun|Gainsborough|Reynolds|Hogarth|Longhi",
              "The Night Watch|Girl with a Pearl Earring|The Milkmaid (Vermeer)|View of Delft|Las Meninas|The Calling of Saint Matthew|The Swing (Fragonard)|The Art of Painting|The Embarkation for Cythera|The Anatomy Lesson of Dr. Nicolaes Tulp|Judith Slaying Holofernes (Artemisia Gentileschi, Naples)|The Jewish Bride|The Geographer|The Astronomer (Vermeer)"),
            P("c19", "19th century: Romanticism and Realism", "19ος αιώνας: ρομαντισμός και ρεαλισμός",
              "Turner|Constable|Friedrich|Delacroix|Goya|Corot|Courbet|Millet|Winslow Homer|Frederic Edwin Church|Thomas Cole|Aivazovsky|Ingres|Daubigny|Whistler|Sargent|Théodore Rousseau|Manet|Bierstadt|Asher B. Durand|John Frederick Kensett|Fantin-Latour|Bouguereau|Gérôme|Rosa Bonheur|Jongkind|Eakins|John Martin",
              "Wanderer above the Sea of Fog|The Fighting Temeraire|Liberty Leading the People|The Raft of the Medusa|The Hay Wain|The Gleaners|Ophelia (Millais)|The Ninth Wave|Whistler's Mother|The Great Wave off Kanagawa|Rain, Steam and Speed – The Great Western Railway|The Third of May 1808|The Voyage of Life|The Sea of Ice|Chalk Cliffs on Rügen|Olympia (Manet)|A Bar at the Folies-Bergère|The Lady of Shalott (painting)"),
            P("impressionism", "Impressionism and Post-Impressionism", "Ιμπρεσιονισμός και μετα-ιμπρεσιονισμός",
              "Monet|Renoir|Degas|Pissarro|Sisley|Berthe Morisot|Mary Cassatt|Caillebotte|Cézanne|Van Gogh|Gauguin|Seurat|Signac|Toulouse-Lautrec|Boudin|Sorolla|Guillaumin|Childe Hassam|Theodore Robinson|John Henry Twachtman|William Merritt Chase|Henri Edmond Cross|Émile Bernard",
              "Impression, Sunrise|The Starry Night|Café Terrace at Night|Sunflowers (Van Gogh series)|Luncheon of the Boating Party|Bal du moulin de la Galette|A Sunday Afternoon on the Island of La Grande Jatte|Paris Street; Rainy Day|Wheatfield with Crows|The Card Players|The Floor Scrapers|Starry Night Over the Rhône|The Bedroom|Irises (painting)|Almond Blossoms|Where Do We Come From? What Are We? Where Are We Going?|Woman with a Parasol – Madame Monet and Her Son|The Dance Class (Degas, Metropolitan Museum of Art)"),
            P("modern", "Modern and abstract (to about 1930)", "Μοντέρνα και αφηρημένη (έως περίπου 1930)",
              "Klimt|Munch|Redon|Henri Rousseau|Vallotton|Hammershøi|Kandinsky|Paul Klee|Franz Marc|August Macke|Modigliani|Juan Gris|Vuillard|Bonnard|Odilon Redon|Marsden Hartley|Arthur Dove|Matisse|Derain|Vlaminck|Robert Delaunay|Kirchner|Jawlensky|Lyonel Feininger|Charles Demuth",
              "The Kiss (Klimt)|The Scream|Composition VII|Black Square|The Sleeping Gypsy|The Dream (Rousseau painting)|Senecio (Klee)|Broadway Boogie Woogie|Composition with Red, Blue and Yellow|Blue Horse I|The Tower of Blue Horses|Fate of the Animals|Dance (Matisse)|White on White|Victory Boogie Woogie|Portrait of Adele Bloch-Bauer I|Death and Life|The Dance of Life|Nude Descending a Staircase, No. 2|I and the Village"),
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
            if (source == "rijks")
            {
                string[] dutch;
                return Catalog.Dutch.TryGetValue(p.Key, out dutch) ? Rijks(Pick(dutch), skip) : null;
            }
            if (source == "greek") return GreekWork(Pick(Catalog.Greek), skip);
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
            // ask the image server for at most 3840 pixels a side; the originals can be enormous
            img = img.Replace("/full/max/", "/full/!3840,3840/");
            return new Artwork { Title = text(Dc, "title"), Date = text(Terms, "created"), Source = "Rijksmuseum",
                PageUrl = link(Edm, "isShownAt"), ImageUrl = img };
        }

        public Artwork GreekWork(string entry, HashSet<string> skip)
        {
            var f = entry.Split('|');
            var id = "greek:" + f[0];
            if (skip.Contains(id)) return null;
            var r = Net.Json("https://commons.wikimedia.org/w/api.php?action=query&format=json&prop=imageinfo&iiprop=url%7Cextmetadata&iiurlwidth=3840&iiextmetadatafilter=LicenseShortName&titles=" + Uri.EscapeDataString("File:" + f[0]));
            var pages = Net.O(Net.O(r, "query"), "pages") as IDictionary<string, object>;
            if (pages == null) return null;
            foreach (var page in pages.Values)
            {
                var info = Net.L(Net.O(page, "imageinfo"));
                if (info.Count == 0) continue;
                if (Net.S(Net.O(Net.O(info[0], "extmetadata"), "LicenseShortName"), "value") != "Public domain") continue;
                return new Artwork { Id = id, Artist = Lang.T(f[1], f[2]), Title = Lang.T(f[3], f[4]), Source = "Wikimedia Commons",
                    PageUrl = Net.S(info[0], "descriptionurl"), ImageUrl = Net.S(info[0], "thumburl") };
            }
            return null;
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
