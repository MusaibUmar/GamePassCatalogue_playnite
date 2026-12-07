using Playnite.SDK;
using Playnite.SDK.Data;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace GamePassCatalogue
{
    public class GamePassSettings
    {
        // --- Setup (asked on first start) ---
        public bool SetupDone { get; set; } = false;
        public string Country { get; set; } = "US";
        public string Plan { get; set; } = Rules.Ultimate;      // essential | premium | ultimate | pcgp

        // --- Platforms (at least one) ---
        public bool Console { get; set; } = true;
        public bool PC { get; set; } = true;
        public bool Cloud { get; set; } = true;

        // --- Leaving and coming soon ---
        public int WarnDays { get; set; } = 3;                   // 0 = off
        public bool AddComing { get; set; } = true;
        public bool NotifyNewGames { get; set; } = true;
        public string LeftAction { get; set; } = "remove";       // remove | tag | keep

        // --- Playing ---
        public string PlayMode { get; set; } = "app";            // app | cloud | ask

        // --- Advanced: players (none ticked = all games) ---
        public bool PlayersSingle { get; set; } = false;
        public bool PlayersLocal { get; set; } = false;
        public bool PlayersOnline { get; set; } = false;

        // --- Advanced: lists (only with the plans that include them as an extra) ---
        public bool ListDayOne { get; set; } = true;
        public bool ListEaPlay { get; set; } = true;
        public bool ListUbisoft { get; set; } = true;

        // --- Advanced: filters ---
        public bool OnlyOptimized { get; set; } = false;
        public string MaxAge { get; set; } = "";
        public string MinStars { get; set; } = "";
        public string YearFrom { get; set; } = "";
        public string YearTo { get; set; } = "";
        public List<string> HiddenWarnings { get; set; } = new List<string>();
        public List<string> HiddenGenres { get; set; } = new List<string>();

        // --- Advanced: metadata ---
        public bool OverwriteExisting { get; set; } = false;
        public bool ImportDescription { get; set; } = true;
        public bool ImportImages { get; set; } = true;
        public bool ImportGenresCompanies { get; set; } = true;
        public bool ImportReleaseDate { get; set; } = true;
        public bool ImportScore { get; set; } = true;
        public bool ImportAgeRating { get; set; } = true;
        public bool ImportFeatures { get; set; } = true;

        // --- Advanced: tags ---
        public bool TagList { get; set; } = true;
        public bool TagLeaving { get; set; } = true;
        public bool TagComing { get; set; } = true;
        public bool TagNewMonth { get; set; } = true;

        // --- Advanced: updates ---
        public int CacheHours { get; set; } = 24;
        public string ApiUrl { get; set; } = DefaultApiUrl;

        // --- Plugin updates ---
        public bool CheckForUpdates { get; set; } = true;

        public const string DefaultApiUrl = "https://brainlesswarrior.lunaplaynite.workers.dev";

        public bool WantsList(string list) =>
            list == Rules.DayOne ? ListDayOne : list == Rules.EaPlay ? ListEaPlay : list == Rules.Ubisoft ? ListUbisoft : true;
    }

    public class Country
    {
        public string Key { get; set; }
        public string Value { get; set; }
    }

    public static class Options
    {
        // Every country the API has Game Pass data for (85, Dec 2026).
        public static readonly List<Country> Countries = new (string, string)[]
        {
            ("AE", "United Arab Emirates"), ("AL", "Albania"), ("AR", "Argentina"), ("AT", "Austria"), ("AU", "Australia"), ("BA", "Bosnia and Herzegovina"),
            ("BE", "Belgium"), ("BG", "Bulgaria"), ("BH", "Bahrain"), ("BO", "Bolivia"), ("BR", "Brazil"), ("CA", "Canada"),
            ("CH", "Switzerland"), ("CL", "Chile"), ("CO", "Colombia"), ("CR", "Costa Rica"), ("CY", "Cyprus"), ("CZ", "Czechia"),
            ("DE", "Germany"), ("DK", "Denmark"), ("DZ", "Algeria"), ("EC", "Ecuador"), ("EE", "Estonia"), ("EG", "Egypt"),
            ("ES", "Spain"), ("FI", "Finland"), ("FR", "France"), ("GB", "United Kingdom"), ("GE", "Georgia"), ("GR", "Greece"),
            ("GT", "Guatemala"), ("HK", "Hong Kong"), ("HN", "Honduras"), ("HR", "Croatia"), ("HU", "Hungary"), ("ID", "Indonesia"),
            ("IE", "Ireland"), ("IL", "Israel"), ("IN", "India"), ("IS", "Iceland"), ("IT", "Italy"), ("JP", "Japan"),
            ("KR", "South Korea"), ("KW", "Kuwait"), ("LI", "Liechtenstein"), ("LT", "Lithuania"), ("LU", "Luxembourg"), ("LV", "Latvia"),
            ("LY", "Libya"), ("MA", "Morocco"), ("MD", "Moldova"), ("ME", "Montenegro"), ("MK", "North Macedonia"), ("MT", "Malta"),
            ("MX", "Mexico"), ("MY", "Malaysia"), ("NI", "Nicaragua"), ("NL", "Netherlands"), ("NO", "Norway"), ("NZ", "New Zealand"),
            ("OM", "Oman"), ("PA", "Panama"), ("PE", "Peru"), ("PH", "Philippines"), ("PL", "Poland"), ("PT", "Portugal"),
            ("PY", "Paraguay"), ("QA", "Qatar"), ("RO", "Romania"), ("RS", "Serbia"), ("SA", "Saudi Arabia"), ("SE", "Sweden"),
            ("SG", "Singapore"), ("SI", "Slovenia"), ("SK", "Slovakia"), ("SV", "El Salvador"), ("TH", "Thailand"), ("TN", "Tunisia"),
            ("TR", "Türkiye"), ("TW", "Taiwan"), ("UA", "Ukraine"), ("US", "United States"), ("UY", "Uruguay"), ("VN", "Vietnam"),
            ("ZA", "South Africa"),
        }.Select(c => new Country { Key = c.Item1, Value = c.Item2 }).OrderBy(c => c.Value, StringComparer.CurrentCulture).ToList();

        public static bool IsKnown(string code) => Countries.Any(c => c.Key == code);
        public static string CountryName(string code) => Countries.FirstOrDefault(c => c.Key == code)?.Value ?? code;

        public static readonly List<KeyValuePair<string, string>> LeftActions = new List<KeyValuePair<string, string>>
        {
            Rules.Pair("remove", "Remove it from Playnite"), Rules.Pair("tag", "Keep it and tag it \"Left Game Pass\""), Rules.Pair("keep", "Keep it as it is"),
        };
    }

    // A tickable name (content topic or genre) for the settings view.
    public class Toggle : ObservableObject
    {
        public string Name { get; set; }
        private bool isOn;
        public bool IsOn { get => isOn; set { if (isOn == value) return; isOn = value; OnPropertyChanged(); } }
    }

    public class GamePassSettingsViewModel : ObservableObject, ISettings
    {
        private readonly GamePassLibrary plugin;
        private GamePassSettings editingClone;
        private GamePassSettings settings;

        public GamePassSettings Settings
        {
            get => settings;
            set { settings = value; LoadToggles(); OnPropertyChanged(); RefreshAll(); }
        }

        public GamePassSettingsViewModel(GamePassLibrary plugin)
        {
            this.plugin = plugin;
            Settings = plugin.LoadPluginSettings<GamePassSettings>() ?? new GamePassSettings();
        }

        // ---------- What the country offers: read from its data in the background ----------

        private Rules.Offer offer = Rules.Offer.All;
        private string offerCountry;
        public Rules.Offer Offer => offer;

        private void LoadOffer()
        {
            var country = Settings.Country;
            if (country == offerCountry || plugin == null) return;
            offerCountry = country;
            var s = Serialization.GetClone(Settings);
            Task.Run(() =>
            {
                var market = plugin.LoadMarket(s, country);
                var result = market == null ? Rules.Offer.All : Rules.Offer.From(market);
                Application.Current?.Dispatcher?.BeginInvoke(new Action(() =>
                {
                    if (Settings.Country != country) return;  // the user picked another country meanwhile
                    offer = result;
                    if (!offer.Plans.Contains(Settings.Plan) && offer.Plans.Count > 0)
                        Settings.Plan = Rules.Plans.Last(p => offer.Plans.Contains(p.Key)).Key;
                    RefreshAll();
                }));
            });
        }

        // ---------- Country picker: a closed field; click opens a search box and an A-Z list; picking closes it ----------

        private bool countryOpen;
        public bool CountryOpen { get => countryOpen; set { countryOpen = value; if (value) CountrySearch = ""; OnPropertyChanged(); } }
        private string countrySearch = "";
        public string CountrySearch
        {
            get => countrySearch;
            set { countrySearch = value ?? ""; OnPropertyChanged(); OnPropertyChanged(nameof(CountryMatches)); }
        }
        public List<Country> CountryMatches => Options.Countries
            .Where(c => countrySearch.Length == 0 || c.Value.IndexOf(countrySearch, StringComparison.CurrentCultureIgnoreCase) >= 0
                        || string.Equals(c.Key, countrySearch, StringComparison.OrdinalIgnoreCase)).ToList();
        public string CountryName => Options.CountryName(Settings.Country);
        public string Country
        {
            get => Settings.Country;
            set
            {
                if (value == null || !Options.IsKnown(value)) return;
                Settings.Country = value;
                CountryOpen = false;
                RefreshAll();
                LoadOffer();
            }
        }

        // ---------- Plan ----------

        // Choice lists are replaced only when their contents change. A combo box given a new list re-sends its
        // selection, and re-sending it on every change looped until Playnite crashed (stack overflow, 0.1).
        private List<KeyValuePair<string, string>> plans = Rules.Plans;
        public List<KeyValuePair<string, string>> Plans => plans;
        public string Plan
        {
            get => Settings.Plan;
            set { if (value == null || value == Settings.Plan || !plans.Any(p => p.Key == value)) return; Settings.Plan = value; RefreshAll(); }
        }
        public string PlanNote
        {
            get
            {
                var p = Settings.Plan;
                var note = Rules.PlanNotes.TryGetValue(p, out var n) ? n : "";
                if (p != Rules.PcGamePass)
                    note += offer.AnyCloud ? $" Includes {Rules.CloudHours[p]} hours of cloud play a month." : $" Cloud play isn't offered in {CountryName}.";
                var missing = Rules.Plans.Where(x => !offer.Plans.Contains(x.Key)).Select(x => x.Value).ToList();
                if (missing.Count > 0) note += $"\nNot sold in {CountryName}: {string.Join(", ", missing)}.";
                return note;
            }
        }

        // ---------- Platforms: at least one usable ----------

        public bool ConsoleOffered => offer.HasConsole(Settings.Plan);
        public bool CloudOffered => offer.HasCloud(Settings.Plan);
        public string ConsoleLabel => "Xbox console" + (ConsoleOffered ? "" : " (not in PC Game Pass)");
        public string CloudLabel => "Cloud (stream on any device)" + (CloudOffered ? "" :
            Settings.Plan == Rules.PcGamePass ? " (not in PC Game Pass)" : $" (not offered in {CountryName})");

        private string platformMessage = "";
        public string PlatformMessage { get => platformMessage; set { platformMessage = value; OnPropertyChanged(); } }

        private bool OthersUsable(string except) =>
            (except != "console" && Settings.Console && ConsoleOffered) || (except != "pc" && Settings.PC) || (except != "cloud" && Settings.Cloud && CloudOffered);

        private void SetPlatform(string which, bool value, Action<bool> set)
        {
            if (!value && !OthersUsable(which)) PlatformMessage = "Keep at least one platform.";
            else { set(value); PlatformMessage = ""; }
            RefreshPlatforms();
        }
        public bool PlatConsole { get => Settings.Console && ConsoleOffered; set => SetPlatform("console", value, v => Settings.Console = v); }
        public bool PlatPC { get => Settings.PC; set => SetPlatform("pc", value, v => Settings.PC = v); }
        public bool PlatCloud { get => Settings.Cloud && CloudOffered; set => SetPlatform("cloud", value, v => Settings.Cloud = v); }

        // ---------- Playing ----------

        private List<KeyValuePair<string, string>> playModes;
        public List<KeyValuePair<string, string>> PlayModes => playModes ?? (playModes = MakePlayModes());
        private List<KeyValuePair<string, string>> MakePlayModes()
        {
            {
                var list = new List<KeyValuePair<string, string>> { Rules.Pair("app", "Open the game in the Xbox app (install and play)") };
                if (CloudOffered) list.Add(Rules.Pair("cloud", "Stream it in my browser (xbox.com/play)"));
                list.Add(Rules.Pair("ask", "Ask me each time"));
                return list;
            }
        }
        public string PlayMode
        {
            get => Settings.PlayMode == "cloud" && !CloudOffered ? "app" : Settings.PlayMode;
            set { if (value == null || value == PlayMode || !PlayModes.Any(p => p.Key == value)) return; Settings.PlayMode = value; OnPropertyChanged(); }
        }

        // ---------- Players: "All games" can't be combined with the others ----------

        public bool AllPlayers
        {
            get => !Settings.PlayersSingle && !Settings.PlayersLocal && !Settings.PlayersOnline;
            set { if (value) { Settings.PlayersSingle = Settings.PlayersLocal = Settings.PlayersOnline = false; } RefreshPlayers(); }
        }
        public bool PlayersSingle { get => Settings.PlayersSingle; set { Settings.PlayersSingle = value; RefreshPlayers(); } }
        public bool PlayersLocal { get => Settings.PlayersLocal; set { Settings.PlayersLocal = value; RefreshPlayers(); } }
        public bool PlayersOnline { get => Settings.PlayersOnline; set { Settings.PlayersOnline = value; RefreshPlayers(); } }
        private void RefreshPlayers()
        {
            foreach (var p in new[] { nameof(AllPlayers), nameof(PlayersSingle), nameof(PlayersLocal), nameof(PlayersOnline) }) OnPropertyChanged(p);
        }

        // ---------- Lists: greyed out with "(not in <plan>)" when the plan doesn't include them ----------

        public bool DayOneOffered => offer.HasList(Settings.Plan, Rules.DayOne);
        public bool EaPlayOffered => offer.HasList(Settings.Plan, Rules.EaPlay);
        public bool UbisoftOffered => offer.HasList(Settings.Plan, Rules.Ubisoft);
        private string NotIn(bool offered) => offered ? "" : $" (not in {Rules.PlanName(Settings.Plan)})";
        public string DayOneLabel => "Day one releases (new games the day they launch)" + NotIn(DayOneOffered);
        public string EaPlayLabel => "EA Play games" + NotIn(EaPlayOffered);
        public string UbisoftLabel => "Ubisoft+ Classics games" + NotIn(UbisoftOffered);

        // ---------- Choice lists and text boxes ----------

        public List<KeyValuePair<string, string>> LeftActions => Options.LeftActions;
        public List<KeyValuePair<string, string>> AgeChoices => Rules.AgeChoices;
        public List<KeyValuePair<string, string>> StarChoices => Rules.StarChoices;
        public List<KeyValuePair<string, string>> YearChoices { get; } = Rules.YearChoices();
        public string WarnDays { get => Settings.WarnDays.ToString(); set { Settings.WarnDays = int.TryParse(value, out var n) ? n : -1; } }
        public string CacheHours { get => Settings.CacheHours.ToString(); set { Settings.CacheHours = int.TryParse(value, out var n) ? n : 0; } }

        // ---------- Content topics and genres: all ticked by default; untick to hide ----------

        public ObservableCollection<Toggle> Warnings { get; private set; }
        public ObservableCollection<Toggle> Genres { get; private set; }

        private void LoadToggles()
        {
            var hiddenW = new HashSet<string>(settings?.HiddenWarnings ?? new List<string>());
            var hiddenG = new HashSet<string>(settings?.HiddenGenres ?? new List<string>());
            Warnings = new ObservableCollection<Toggle>(Rules.Warnings.Select(w => new Toggle { Name = w.Name, IsOn = !hiddenW.Contains(w.Name) }));
            Genres = new ObservableCollection<Toggle>(Rules.Genres.Select(g => new Toggle { Name = g, IsOn = !hiddenG.Contains(g) }));
            OnPropertyChanged(nameof(Warnings));
            OnPropertyChanged(nameof(Genres));
        }

        private void SaveToggles()
        {
            Settings.HiddenWarnings = Warnings.Where(t => !t.IsOn).Select(t => t.Name).ToList();
            Settings.HiddenGenres = Genres.Where(t => !t.IsOn).Select(t => t.Name).ToList();
        }

        private bool advancedOpen;
        public bool AdvancedOpen { get => advancedOpen; set { advancedOpen = value; OnPropertyChanged(); } }

        private void RefreshPlatforms()
        {
            var modes = MakePlayModes();
            if (playModes == null || !modes.Select(m => m.Key).SequenceEqual(playModes.Select(m => m.Key)))
            {
                playModes = modes;
                OnPropertyChanged(nameof(PlayModes));
                OnPropertyChanged(nameof(PlayMode));
            }
            foreach (var p in new[] { nameof(PlatConsole), nameof(PlatPC), nameof(PlatCloud), nameof(ConsoleOffered), nameof(CloudOffered),
                                      nameof(ConsoleLabel), nameof(CloudLabel) })
                OnPropertyChanged(p);
        }

        private void RefreshAll()
        {
            // Never end up with no usable platform (e.g. after switching to PC Game Pass with only console ticked).
            if (!(Settings.PC || Settings.Console && ConsoleOffered || Settings.Cloud && CloudOffered)) Settings.PC = true;
            var offered = Rules.Plans.Where(p => offer.Plans.Contains(p.Key)).ToList();
            if (!offered.Select(p => p.Key).SequenceEqual(plans.Select(p => p.Key)))
            {
                plans = offered;
                OnPropertyChanged(nameof(Plans));
            }
            foreach (var p in new[] { nameof(Country), nameof(CountryName), nameof(Plan), nameof(PlanNote),
                                      nameof(DayOneOffered), nameof(EaPlayOffered), nameof(UbisoftOffered),
                                      nameof(DayOneLabel), nameof(EaPlayLabel), nameof(UbisoftLabel), nameof(WarnDays), nameof(CacheHours) })
                OnPropertyChanged(p);
            RefreshPlatforms();
            RefreshPlayers();
        }

        // ---------- ISettings ----------

        // The country's offer is loaded when the settings open (not at Playnite start-up).
        public void BeginEdit() { SaveToggles(); editingClone = Serialization.GetClone(Settings); LoadOffer(); }
        public void CancelEdit() => Settings = editingClone;

        public void EndEdit()
        {
            SaveToggles();
            Settings.SetupDone = true;
            plugin.SavePluginSettings(Settings);
            plugin.OnSettingsSaved();
        }

        public bool VerifySettings(out List<string> errors)
        {
            errors = new List<string>();
            if (!Options.IsKnown(Settings.Country)) errors.Add("Choose your Xbox country.");
            if (!Rules.Plans.Any(p => p.Key == Settings.Plan)) errors.Add("Choose your Game Pass plan.");
            else if (!offer.Plans.Contains(Settings.Plan)) errors.Add($"{Rules.PlanName(Settings.Plan)} isn't sold in {CountryName}.");
            if (!(Settings.PC || Settings.Console && ConsoleOffered || Settings.Cloud && CloudOffered)) errors.Add("Keep at least one platform.");
            if (Settings.WarnDays < 0) errors.Add("Leaving warning days must be a whole number, 0 or more.");
            if (Settings.CacheHours < 1 || Settings.CacheHours > 168) errors.Add("Check for catalogue updates every 1 to 168 hours.");
            if (int.TryParse(Settings.YearFrom, out var a) && int.TryParse(Settings.YearTo, out var b) && a > b)
                errors.Add("\"Released between\": the first year is after the second.");
            if (!Uri.TryCreate(Settings.ApiUrl, UriKind.Absolute, out var api) || api.Scheme != Uri.UriSchemeHttps)
                errors.Add("API URL must be a valid https:// address.");
            return errors.Count == 0;
        }
    }
}
