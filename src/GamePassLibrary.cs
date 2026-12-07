using Playnite.SDK;
using Playnite.SDK.Events;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace GamePassCatalogue
{
    // Adds the Game Pass games of the user's country and plan to Playnite. Unofficial: data comes from our own API,
    // which reads Microsoft's public catalogue. Play opens the game in the Xbox app or streams it from xbox.com/play.
    public class GamePassLibrary : LibraryPlugin
    {
        private static readonly ILogger logger = LogManager.GetLogger();

        private const string Prefix = "Game Pass: ";        // every tag starting with this is managed by the plugin
        private const string StoreLink = "Xbox store page", CloudLink = "Play in the cloud";
        private const string SourceName = "Game Pass";
        private const string CloudPlatform = "Xbox Cloud Gaming";
        private const string TLeft = "Left Game Pass";
        private static readonly Regex ProductId = new Regex("^[0-9A-Z]{12}$");

        private readonly ApiClient api;
        private readonly UpdateChecker updates;
        private Dictionary<string, MarketGame> pendingSync;
        private Dictionary<string, GameDetails> pendingDetails;
        private Rules.Offer pendingOffer;
        private List<MarketGame> pendingNew;
        private bool pendingFirstImport;

        public GamePassSettingsViewModel settings { get; set; }
        private GamePassSettings S => settings.Settings;

        public override Guid Id { get; } = Guid.Parse("16a71e6a-5e20-411d-8f90-4c9b45aa8985");
        public override string Name => "Gamepass Catalogue (Unofficial)";
        public override LibraryClient Client { get; } = null;
        public override string LibraryIcon { get; } =
            Path.Combine(Path.GetDirectoryName(typeof(GamePassLibrary).Assembly.Location), "icon.png");

        public GamePassLibrary(IPlayniteAPI api) : base(api)
        {
            var pluginDir = Path.GetDirectoryName(typeof(GamePassLibrary).Assembly.Location);
            this.api = new ApiClient(GetPluginUserDataPath(), UpdateChecker.InstalledVersion(pluginDir));
            settings = new GamePassSettingsViewModel(this);
            updates = new UpdateChecker(api, GetPluginUserDataPath(), pluginDir);
            Properties = new LibraryPluginProperties { HasSettings = true };
        }

        // Used by the settings page to see which plans and lists the chosen country offers.
        public MarketFile LoadMarket(GamePassSettings s, string country) => api.LoadMarket(s, country);

        // ---------- Setup ----------

        public override IEnumerable<MainMenuItem> GetMainMenuItems(GetMainMenuItemsArgs args)
        {
            yield return new MainMenuItem
            {
                MenuSection = "@" + Name,
                Description = "Settings (country, plan and filters)",
                Action = _ => PlayniteApi.MainView.OpenPluginSettings(Id),
            };
        }

        public override void OnApplicationStarted(OnApplicationStartedEventArgs args)
        {
            if (S.CheckForUpdates) updates.CheckInBackground();
            if (!S.SetupDone) PlayniteApi.MainView.OpenPluginSettings(Id);
        }

        public void OnSettingsSaved() =>
            PlayniteApi.Notifications.Add(new NotificationMessage("GamePassCatalogue_saved",
                "Game Pass settings saved. Update your library (Update Game Library → " + Name + ") to apply them.", NotificationType.Info));

        public override ISettings GetSettings(bool firstRunSettings) => settings;
        public override UserControl GetSettingsView(bool firstRunSettings) => new GamePassSettingsView { DataContext = settings };

        // ---------- Rules ----------

        private static DateTime? Day(string yyyyMMdd) =>
            DateTime.TryParseExact(yyyyMMdd, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null;

        private static DateTime? ParseUtc(string iso) =>
            DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) ? d : (DateTime?)null;

        private static bool Has(List<string> list, string x) => list != null && list.Contains(x);

        private static GameDetails Details(Dictionary<string, GameDetails> all, MarketGame g) =>
            all != null && g.id != null && all.TryGetValue(g.id, out var d) ? d : null;

        // Where the user can play this entry with their plan and ticked platforms; Coming = only announced so far.
        private struct Where
        {
            public bool Console, PC, Cloud, Coming;
            public bool Any => Console || PC || Cloud || Coming;
            public bool Playable => Console || PC || Cloud;
        }

        private Where WhereFor(MarketGame e, Rules.Offer offer)
        {
            var p = S.Plan;
            bool pcgp = p == Rules.PcGamePass;
            var w = new Where
            {
                Console = S.Console && offer.HasConsole(p) && Has(e.tiers, p) && Has(e.platforms, "console"),
                PC = S.PC && Has(e.platforms, "pc") && Has(e.tiers, pcgp ? "pc_game_pass" : p),
                Cloud = S.Cloud && offer.HasCloud(p) && Has(e.platforms, "cloud") && Rules.InPlan(e, p),
            };
            // A coming game's plan isn't known yet, so it's added on the platforms the user ticked.
            w.Coming = !w.Playable && S.AddComing && e.coming &&
                       (S.Console && offer.HasConsole(p) && Has(e.platforms, "console") || S.PC && Has(e.platforms, "pc"));
            return w;
        }

        private bool Included(MarketGame e, GameDetails d, Rules.Offer offer)
        {
            if (!WhereFor(e, offer).Any) return false;
            // An unticked extra hides its games, only with the plans that include it as an extra.
            if ((e.collections ?? new List<string>()).Any(k => offer.HasList(S.Plan, k) && !S.WantsList(k))) return false;

            int f = Rules.FeatureBits(d);
            if ((S.PlayersSingle || S.PlayersLocal || S.PlayersOnline) &&
                !(S.PlayersSingle && (f & Rules.Single) != 0 || S.PlayersLocal && (f & Rules.Local) != 0 || S.PlayersOnline && (f & Rules.Online) != 0)) return false;
            if (S.OnlyOptimized && offer.HasConsole(S.Plan) && (f & Rules.Optimized) == 0) return false;

            if (int.TryParse(S.MaxAge, out var maxAge) && d?.minimum_age is int age && age > maxAge) return false;
            if (double.TryParse(S.MinStars, NumberStyles.Float, CultureInfo.InvariantCulture, out var stars) &&
                d?.user_rating?.count > 0 && d.user_rating.average is double avg && avg < stars) return false;
            if (Year(d) is int y)
            {
                if (int.TryParse(S.YearFrom, out var y1) && y < y1) return false;
                if (int.TryParse(S.YearTo, out var y2) && y > y2) return false;
            }

            var hiddenW = S.HiddenWarnings ?? new List<string>();
            if (hiddenW.Count > 0 && Rules.WarningsOf(d).Any(hiddenW.Contains)) return false;
            var hiddenG = S.HiddenGenres ?? new List<string>();
            var genres = (d?.genres ?? new List<string>()).Where(Rules.Genres.Contains).ToList();
            return !(hiddenG.Count > 0 && genres.Count > 0 && genres.All(hiddenG.Contains));
        }

        // Microsoft uses year 9998 for "unknown".
        private static int? Year(GameDetails d) => ParseUtc(d?.release_date) is DateTime r && r.Year > 1970 && r.Year < 9000 ? r.Year : (int?)null;

        private static string Short(DateTime d) => d.ToString("d MMM", CultureInfo.CurrentCulture);

        private List<string> WantedTags(MarketGame e, Where w, Rules.Offer offer)
        {
            var tags = new List<string>();
            if (S.TagList) tags.AddRange((e.collections ?? new List<string>()).Where(k => offer.HasList(S.Plan, k) && Rules.ListNames.ContainsKey(k)).Select(k => Rules.ListNames[k]));
            if (S.TagLeaving && e.leaving)
                tags.Add(Day(e.last_day) is DateTime ld ? $"Leaving soon (last day {Short(ld)})" : "Leaving soon");
            if (S.TagComing && w.Coming)
                tags.Add(Day(e.arriving_on) is DateTime ar ? $"Coming soon (arrives {Short(ar)})" : "Coming soon");
            if (S.TagNewMonth && w.Playable && ParseUtc(e.added_at) is DateTime added && added.Year == DateTime.UtcNow.Year && added.Month == DateTime.UtcNow.Month)
                tags.Add("New this " + added.ToString("MMMM", CultureInfo.InvariantCulture));
            return tags.Select(t => Prefix + t).ToList();
        }

        private List<string> Features(GameDetails d, Where w)
        {
            var list = Rules.FeatureNames(d);
            if (w.Cloud) list.Add("Cloud Gaming");
            return list;
        }

        private static string DescriptionHtml(MarketGame e, GameDetails d)
        {
            var sb = new StringBuilder();
            if (d?.user_rating?.average is double avg && d.user_rating.count > 0)
                sb.Append("<p><b>").Append(WebUtility.HtmlEncode(
                    $"★ {avg.ToString("0.0", CultureInfo.InvariantCulture)}/5 from {d.user_rating.count.Value.ToString("N0", CultureInfo.InvariantCulture)} player ratings in the Microsoft Store"))
                  .Append("</b></p>");
            if (e.coming)
                sb.Append("<p><b>").Append(WebUtility.HtmlEncode(Day(e.arriving_on) is DateTime ar
                    ? $"Coming to Game Pass on {ar:d MMMM yyyy} (plan not announced yet)" : "Coming soon to Game Pass (date and plan not announced yet)")).Append("</b></p>");
            if (e.leaving && Day(e.last_day) is DateTime ld)
                sb.Append("<p><b>").Append(WebUtility.HtmlEncode($"Leaving Game Pass: last day {ld:d MMMM yyyy}")).Append("</b></p>");
            var text = d?.description ?? d?.short_description ?? "";
            foreach (var para in text.Replace("\r", "").Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries))
                sb.Append("<p>").Append(WebUtility.HtmlEncode(para.Trim()).Replace("\n", "<br>")).Append("</p>");
            return sb.ToString();
        }

        private static ReleaseDate? Release(GameDetails d) =>
            Year(d) != null && ParseUtc(d.release_date) is DateTime r ? new ReleaseDate(r.Year, r.Month, r.Day) : (ReleaseDate?)null;

        private static int? Score(GameDetails d) =>
            d?.user_rating?.average is double a && d.user_rating.count > 0 ? (int)Math.Round(a * 20) : (int?)null;

        // ---------- URL safety: API data is untrusted; only https Microsoft hosts and plain product ids are used ----------

        private static string SafeUrl(string url, Func<string, bool> hostAllowed)
        {
            if (string.IsNullOrWhiteSpace(url) || url.Length > 2048) return null;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return null;
            if (uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo) || !uri.IsDefaultPort) return null;
            return hostAllowed(uri.Host.ToLowerInvariant()) ? uri.AbsoluteUri : null;
        }

        private static string StoreUrl(string url) => SafeUrl(url, h => h == "www.xbox.com");

        // Microsoft resizes on request: a 600 px cover is ~130 KB instead of ~500 KB, a 1920 px background ~400 KB instead of ~1 MB.
        private static string Image(string url, int width)
        {
            var safe = SafeUrl(url, h => h == "store-images.s-microsoft.com");
            return safe == null ? null : safe.Contains("?") ? safe : safe + "?w=" + width;
        }

        private static string CoverUrl(GameDetails d) => Image(d?.images?.poster, 600) ?? Image(d?.images?.boxart, 600);
        private static string BackgroundUrl(GameDetails d) => Image(d?.images?.superheroart, 1920) ?? Image(d?.images?.titledheroart, 1920);

        private static string CloudUrl(string id) => "https://www.xbox.com/play/launch/" + id;

        private static List<Link> Links(MarketGame e, Where w)
        {
            var links = new List<Link>();
            var store = StoreUrl(e.url);
            if (store != null) links.Add(new Link(StoreLink, store));
            if (w.Cloud && ProductId.IsMatch(e.id ?? "")) links.Add(new Link(CloudLink, CloudUrl(e.id)));
            return links;
        }

        private List<MetadataProperty> PlatformProps(MarketGame e, Where w, Rules.Offer offer)
        {
            var list = new List<MetadataProperty>();
            bool console = w.Console || w.Coming && S.Console && offer.HasConsole(S.Plan) && Has(e.platforms, "console");
            bool pc = w.PC || w.Coming && S.PC && Has(e.platforms, "pc");
            if (console) list.Add(new MetadataSpecProperty("xbox_series"));
            if (pc) list.Add(new MetadataSpecProperty("pc_windows"));
            if (w.Cloud) list.Add(new MetadataNameProperty(CloudPlatform));
            return list;
        }

        // ---------- Import ----------

        public override IEnumerable<GameMetadata> GetGames(LibraryGetGamesArgs args)
        {
            if (!S.SetupDone)
            {
                PlayniteApi.Notifications.Add(new NotificationMessage("GamePassCatalogue_setup",
                    "Game Pass: choose your country and plan.", NotificationType.Info, () => PlayniteApi.MainView.OpenPluginSettings(Id)));
                return new List<GameMetadata>();
            }

            var result = api.Load(S);
            if (result.Market == null)
            {
                PlayniteApi.Notifications.Add(new NotificationMessage("GamePassCatalogue_error",
                    "Game Pass: couldn't load the catalogue, and there's no saved copy yet: " + result.Error, NotificationType.Error));
                return new List<GameMetadata>();
            }
            PlayniteApi.Notifications.Remove("GamePassCatalogue_error");
            if (result.FromStaleCache)
                PlayniteApi.Notifications.Add(new NotificationMessage("GamePassCatalogue_stale",
                    "Game Pass: the catalogue API is unreachable, using the last saved copy.", NotificationType.Info));

            var offer = Rules.Offer.From(result.Market);
            var all = new Dictionary<string, MarketGame>();
            foreach (var g in result.Market.games.Where(g => g.id != null && ProductId.IsMatch(g.id) && !string.IsNullOrEmpty(g.title)))
                all[g.id] = g;   // one entry per store product: same-name editions are kept on purpose

            var existing = new HashSet<string>(PlayniteApi.Database.Games.Where(x => x.PluginId == Id).Select(x => x.GameId));
            var included = all.Values.Where(g => Included(g, Details(result.Details, g), offer)).ToList();

            pendingSync = all;
            pendingDetails = result.Details;
            pendingOffer = offer;
            pendingFirstImport = existing.Count == 0;
            pendingNew = included.Where(g => !existing.Contains(g.id)).ToList();
            localImages = S.ImportImages
                ? Prefetch(pendingNew.Select(g => Details(result.Details, g)).SelectMany(d => new[] { CoverUrl(d), BackgroundUrl(d) }), args.CancelToken)
                : new Dictionary<string, string>();
            return included.Select(g => ToMetadata(g, Details(result.Details, g), offer)).ToList();
        }

        private GameMetadata ToMetadata(MarketGame e, GameDetails d, Rules.Offer offer)
        {
            var w = WhereFor(e, offer);
            var m = new GameMetadata
            {
                GameId = e.id,
                Name = e.title,
                Source = new MetadataNameProperty(SourceName),
                Platforms = new HashSet<MetadataProperty>(PlatformProps(e, w, offer)),
                // "Installed" = playable now (Play opens the Xbox app or the cloud); coming games aren't yet.
                IsInstalled = w.Playable,
                Tags = new HashSet<MetadataProperty>(WantedTags(e, w, offer).Select(t => new MetadataNameProperty(t))),
                Links = Links(e, w),
                Regions = new HashSet<MetadataProperty> { new MetadataNameProperty(Options.CountryName(S.Country)) },
            };
            if (d == null) return m;
            if (S.ImportDescription) m.Description = DescriptionHtml(e, d);
            if (S.ImportImages)
            {
                var cover = Local(CoverUrl(d));
                var background = Local(BackgroundUrl(d));
                if (cover != null) m.CoverImage = new MetadataFile(cover);
                if (background != null) m.BackgroundImage = new MetadataFile(background);
            }
            if (S.ImportGenresCompanies)
            {
                m.Genres = Props(d.genres);
                m.Developers = Props(new[] { d.developer });
                m.Publishers = Props(new[] { d.publisher });
            }
            if (S.ImportReleaseDate) m.ReleaseDate = Release(d);
            if (S.ImportScore) m.CommunityScore = Score(d);
            var age = Rules.AgeRatingName(d, S.Country);
            if (S.ImportAgeRating && age != null) m.AgeRatings = Props(new[] { age });
            if (S.ImportFeatures) m.Features = Props(Features(d, w));
            return m;
        }

        private static HashSet<MetadataProperty> Props(IEnumerable<string> names) =>
            names == null ? null : new HashSet<MetadataProperty>(names.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => new MetadataNameProperty(n.Trim())));

        // ---------- Images ----------
        // Playnite downloads a new game's images one at a time; fetching them 8 at a time first and handing Playnite
        // the local files makes a first import several times faster.

        private Dictionary<string, string> localImages = new Dictionary<string, string>();
        private string ImageDir => Path.Combine(GetPluginUserDataPath(), "import_images");
        private string Local(string url) => url != null && localImages.TryGetValue(url, out var file) ? file : url;

        private Dictionary<string, string> Prefetch(IEnumerable<string> urls, CancellationToken cancel)
        {
            var result = new ConcurrentDictionary<string, string>();
            var list = urls.Where(u => u != null).Distinct().ToList();
            if (list.Count == 0) return new Dictionary<string, string>();
            DeleteImages();
            Directory.CreateDirectory(ImageDir);
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            // .NET Framework allows only 2 connections per host by default.
            ServicePointManager.FindServicePoint(new Uri("https://store-images.s-microsoft.com/")).ConnectionLimit = 8;
            var watch = Stopwatch.StartNew();
            try
            {
                using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 20 * 1024 * 1024 })
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("GamePassCataloguePlaynite");
                    Parallel.ForEach(list, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = cancel }, url =>
                    {
                        try
                        {
                            using (var response = http.GetAsync(url, cancel).GetAwaiter().GetResult())
                            {
                                var type = response.Content.Headers.ContentType?.MediaType ?? "";
                                if (!response.IsSuccessStatusCode || !type.StartsWith("image/")) return;
                                var ext = type == "image/png" ? ".png" : type == "image/webp" ? ".webp" : ".jpg";
                                var file = Path.Combine(ImageDir, Guid.NewGuid().ToString("N") + ext);
                                File.WriteAllBytes(file, response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult());
                                result[url] = file;
                            }
                        }
                        catch (Exception e) when (!(e is OperationCanceledException))
                        {
                            logger.Debug("Game Pass: image prefetch failed, Playnite will download it: " + url + " " + e.Message);
                        }
                    });
                }
            }
            catch (OperationCanceledException) { }
            logger.Info($"Game Pass: prefetched {result.Count} of {list.Count} images in {watch.Elapsed.TotalSeconds:0.0} s");
            return new Dictionary<string, string>(result);
        }

        private void DeleteImages()
        {
            try { if (Directory.Exists(ImageDir)) Directory.Delete(ImageDir, true); }
            catch (Exception e) { logger.Warn(e, "Game Pass: couldn't delete prefetched images"); }
        }

        // ---------- Sync existing games ----------

        public override void OnLibraryUpdated(OnLibraryUpdatedEventArgs args)
        {
            // Playnite has copied the prefetched images into its library by now.
            localImages = new Dictionary<string, string>();
            DeleteImages();
            if (pendingSync == null) return;
            try
            {
                Sync(pendingSync, pendingDetails, pendingOffer);
                Notify(pendingSync.Values.ToList(), pendingNew, pendingFirstImport, pendingOffer);
            }
            catch (Exception e)
            {
                logger.Error(e, "Game Pass sync failed");
            }
            pendingSync = null;
            pendingDetails = null;
            pendingNew = null;
            pendingOffer = null;
        }

        private void Sync(Dictionary<string, MarketGame> all, Dictionary<string, GameDetails> details, Rules.Offer offer)
        {
            var db = PlayniteApi.Database;
            var managed = new HashSet<Guid>(db.Tags.Where(t => t.Name != null && t.Name.StartsWith(Prefix)).Select(t => t.Id));

            using (db.BufferedUpdate())
            {
                foreach (var game in db.Games.Where(x => x.PluginId == Id).ToList())
                {
                    all.TryGetValue(game.GameId, out var e);
                    var d = e == null ? null : Details(details, e);
                    if (e != null && !Included(e, d, offer)) { db.Games.Remove(game); continue; }   // filtered out by the settings

                    bool changed = false;
                    var tags = (game.TagIds ?? new List<Guid>()).Where(t => !managed.Contains(t)).ToList();

                    if (e == null)  // gone from Game Pass
                    {
                        if (S.LeftAction == "remove") { db.Games.Remove(game); continue; }
                        if (S.LeftAction == "tag") tags.Add(db.Tags.Add(Prefix + TLeft).Id);
                        if (game.IsInstalled) { game.IsInstalled = false; changed = true; }  // Play would no longer work
                    }
                    else
                    {
                        var w = WhereFor(e, offer);
                        tags.AddRange(WantedTags(e, w, offer).Select(n => db.Tags.Add(n).Id));
                        if (game.IsInstalled != w.Playable) { game.IsInstalled = w.Playable; changed = true; }  // a coming game arrived
                        changed |= UpdateFields(game, e, d, w, offer);
                    }

                    if (!SameIds(game.TagIds, tags)) { game.TagIds = tags.Distinct().ToList(); changed = true; }
                    if (changed) db.Games.Update(game);
                }
            }
        }

        // Fills empty fields, or overwrites when the user chose that. Tags, platforms and links always follow the API.
        private bool UpdateFields(Game game, MarketGame e, GameDetails d, Where w, Rules.Offer offer)
        {
            var db = PlayniteApi.Database;
            bool ow = S.OverwriteExisting, changed = false;

            void Ids(List<Guid> current, List<Guid> wanted, Action<List<Guid>> set)
            {
                if (wanted.Count == 0 || !(ow || current == null || current.Count == 0) || SameIds(current, wanted)) return;
                set(wanted);
                changed = true;
            }
            List<Guid> Companies(string name) => string.IsNullOrWhiteSpace(name) ? new List<Guid>() : new List<Guid> { db.Companies.Add(name.Trim()).Id };

            if (d != null)
            {
                // The description carries the leaving and arrival dates, so it's refreshed while it's still ours.
                var html = DescriptionHtml(e, d);
                if (S.ImportDescription && (ow || string.IsNullOrEmpty(game.Description) || game.Description.Contains("Microsoft Store</b>")) && game.Description != html)
                { game.Description = html; changed = true; }
                if (S.ImportGenresCompanies)
                {
                    Ids(game.GenreIds, (d.genres ?? new List<string>()).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => db.Genres.Add(n.Trim()).Id).ToList(), v => game.GenreIds = v);
                    Ids(game.DeveloperIds, Companies(d.developer), v => game.DeveloperIds = v);
                    Ids(game.PublisherIds, Companies(d.publisher), v => game.PublisherIds = v);
                }
                if (S.ImportFeatures)
                    Ids(game.FeatureIds, Features(d, w).Select(n => db.Features.Add(n).Id).ToList(), v => game.FeatureIds = v);
                var age = Rules.AgeRatingName(d, S.Country);
                if (S.ImportAgeRating && age != null)
                    Ids(game.AgeRatingIds, new List<Guid> { db.AgeRatings.Add(age).Id }, v => game.AgeRatingIds = v);
                if (S.ImportReleaseDate && Release(d) is ReleaseDate rd && (ow || game.ReleaseDate == null) && !rd.Equals(game.ReleaseDate))
                { game.ReleaseDate = rd; changed = true; }
                // The player rating moves daily, so it's kept current.
                if (S.ImportScore && Score(d) is int sc && game.CommunityScore != sc)
                { game.CommunityScore = sc; changed = true; }
            }
            Ids(game.RegionIds, new List<Guid> { db.Regions.Add(Options.CountryName(S.Country)).Id }, v => game.RegionIds = v);

            var platforms = new List<Guid>();
            foreach (var p in PlatformProps(e, w, offer))
            {
                var found = p is MetadataSpecProperty spec ? db.Platforms.FirstOrDefault(x => x.SpecificationId == spec.Id)
                          : p is MetadataNameProperty name ? db.Platforms.Add(name.Name) : null;
                if (found != null) platforms.Add(found.Id);
            }
            if (platforms.Count > 0 && !SameIds(game.PlatformIds, platforms)) { game.PlatformIds = platforms; changed = true; }

            var wantedLinks = Links(e, w);
            bool Ours(Link l) => l.Name == StoreLink || l.Name == CloudLink;
            var keep = (game.Links ?? new ObservableCollection<Link>()).Where(l => !Ours(l)).ToList();
            var current = (game.Links ?? new ObservableCollection<Link>()).Where(Ours).Select(l => l.Name + "|" + l.Url).OrderBy(x => x);
            if (!current.SequenceEqual(wantedLinks.Select(l => l.Name + "|" + l.Url).OrderBy(x => x)))
            {
                game.Links = new ObservableCollection<Link>(keep.Concat(wantedLinks));
                changed = true;
            }
            return changed;
        }

        private static bool SameIds(List<Guid> a, List<Guid> b) => new HashSet<Guid>(a ?? new List<Guid>()).SetEquals(b ?? new List<Guid>());

        // ---------- Notifications ----------

        private void Notify(List<MarketGame> all, List<MarketGame> newGames, bool firstImport, Rules.Offer offer)
        {
            if (!firstImport && S.NotifyNewGames && newGames?.Count > 0)
            {
                var names = string.Join(", ", newGames.Take(5).Select(g => g.title)) + (newGames.Count > 5 ? $" and {newGames.Count - 5} more" : "");
                var first = newGames[0].id;
                PlayniteApi.Notifications.Add(new NotificationMessage("GamePassCatalogue_new_" + DateTime.UtcNow.ToString("yyyyMMdd"),
                    $"Game Pass: {newGames.Count} new: {names}", NotificationType.Info, () => SelectGame(first)));
            }

            if (S.WarnDays > 0)
            {
                var ids = new HashSet<string>(PlayniteApi.Database.Games.Where(x => x.PluginId == Id).Select(x => x.GameId));
                foreach (var e in all.Where(e => e.leaving && ids.Contains(e.id)))
                {
                    if (!(Day(e.last_day) is DateTime last) || last < DateTime.Today || (last - DateTime.Today).TotalDays >= S.WarnDays) continue;
                    var gameId = e.id;
                    PlayniteApi.Notifications.Add(new NotificationMessage("GamePassCatalogue_leaving_" + e.id,
                        $"Game Pass: {e.title} leaves after {last:d MMM} (the last day).", NotificationType.Info, () => SelectGame(gameId)));
                }
            }
        }

        private void SelectGame(string gameId)
        {
            var game = PlayniteApi.Database.Games.FirstOrDefault(x => x.PluginId == Id && x.GameId == gameId);
            if (game != null) PlayniteApi.MainView.SelectGame(game.Id);
        }

        // ---------- Playing ----------

        public override IEnumerable<PlayController> GetPlayActions(GetPlayActionsArgs args)
        {
            var game = args.Game;
            if (game.PluginId != Id || !ProductId.IsMatch(game.GameId ?? "")) yield break;
            // The id is checked above, so it can't smuggle anything into the URI.
            bool cloud = game.Links?.Any(l => l.Name == CloudLink) == true && S.Plan != Rules.PcGamePass;
            bool app = game.PlatformIds?.Count > 0 && !(cloud && game.PlatformIds.Count == 1);  // cloud-only games can't open in the app
            var mode = S.PlayMode;
            if ((mode == "app" || mode == "ask" || !cloud) && app)
                yield return new AutomaticPlayController(game)
                {
                    Name = "Open in the Xbox app",
                    Type = AutomaticPlayActionType.Url,
                    Path = "msxbox://game/?productId=" + game.GameId,
                    TrackingMode = TrackingMode.Default,
                };
            if ((mode == "cloud" || mode == "ask" || !app) && cloud)
                yield return new AutomaticPlayController(game)
                {
                    Name = "Play in the cloud (browser)",
                    Type = AutomaticPlayActionType.Url,
                    Path = CloudUrl(game.GameId),
                    TrackingMode = TrackingMode.Default,
                };
        }
    }
}
