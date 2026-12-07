using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace GamePassCatalogue
{
    // The filter rules of the approved settings mockup (ui_mockups/gamepass_settings.template.html and
    // build_gamepass_mockup.py), so the plugin adds the same games the mockup counted. Keep the two in step.
    public static class Rules
    {
        // ---------- Plans and lists ----------

        public const string Essential = "essential", Premium = "premium", Ultimate = "ultimate", PcGamePass = "pcgp";
        public const string DayOne = "day_one", EaPlay = "ea_play", Ubisoft = "ubisoft_plus";

        public static readonly List<KeyValuePair<string, string>> Plans = new List<KeyValuePair<string, string>>
        {
            Pair(Essential, "Essential"), Pair(Premium, "Premium"), Pair(Ultimate, "Ultimate"), Pair(PcGamePass, "PC Game Pass"),
        };

        public static string PlanName(string plan) => Plans.FirstOrDefault(p => p.Key == plan).Value ?? plan;

        public static readonly Dictionary<string, string> PlanNotes = new Dictionary<string, string>
        {
            [Essential] = "A smaller library of games on console, PC and cloud, plus online multiplayer.",
            [Premium] = "The main Game Pass library on console, PC and cloud.",
            [Ultimate] = "Everything in Premium, plus new games on day one, EA Play and Ubisoft+ Classics.",
            [PcGamePass] = "The PC library, with new games on day one and EA Play. No console games and no cloud play.",
        };

        public static readonly Dictionary<string, int> CloudHours = new Dictionary<string, int> { [Essential] = 5, [Premium] = 10, [Ultimate] = 15 };

        public static readonly Dictionary<string, string> ListNames = new Dictionary<string, string>
        {
            [DayOne] = "Day one", [EaPlay] = "EA Play", [Ubisoft] = "Ubisoft+ Classics",
        };

        // The plans that include each list as an extra. Some EA and Ubisoft games are also in Premium's own library:
        // those must not disappear when someone unticks the extra, so the extra only counts with these plans.
        public static readonly Dictionary<string, string[]> ListPlans = new Dictionary<string, string[]>
        {
            [DayOne] = new[] { Ultimate, PcGamePass }, [EaPlay] = new[] { Ultimate, PcGamePass }, [Ubisoft] = new[] { Ultimate },
        };

        private static bool Has(List<string> list, string x) => list != null && list.Contains(x);

        // Is this entry in the plan (on any platform the plan covers)?
        public static bool InPlan(MarketGame e, string plan) =>
            plan == PcGamePass ? Has(e.tiers, "pc_game_pass")
                               : Has(e.tiers, plan) && (Has(e.platforms, "console") || Has(e.platforms, "pc"));

        // What the chosen country offers, read from its data, never from a fixed list.
        public class Offer
        {
            public HashSet<string> Plans = new HashSet<string>();
            public bool AnyCloud;
            public HashSet<string> PlanLists = new HashSet<string>();   // "plan|list" pairs that exist

            public static Offer From(MarketFile m)
            {
                var o = new Offer();
                var games = m?.games ?? new List<MarketGame>();
                foreach (var plan in Rules.Plans.Select(p => p.Key))
                    if (games.Any(e => InPlan(e, plan))) o.Plans.Add(plan);
                o.AnyCloud = games.Any(e => Has(e.platforms, "cloud"));
                foreach (var list in ListPlans.Keys)
                    foreach (var plan in ListPlans[list])
                        if (games.Any(e => Has(e.collections, list) && InPlan(e, plan))) o.PlanLists.Add(plan + "|" + list);
                return o;
            }

            // Unknown (data not loaded yet): offer everything, like before the country was chosen.
            public static readonly Offer All = new Offer
            {
                Plans = new HashSet<string>(Rules.Plans.Select(p => p.Key)), AnyCloud = true,
                PlanLists = new HashSet<string>(ListPlans.SelectMany(kv => kv.Value.Select(p => p + "|" + kv.Key))),
            };

            public bool HasConsole(string plan) => plan != PcGamePass;
            public bool HasCloud(string plan) => plan != PcGamePass && AnyCloud;
            public bool HasList(string plan, string list) => PlanLists.Contains(plan + "|" + list);
        }

        // ---------- Features (bit flags, as in the mockup) ----------

        public const int Single = 1, Local = 2, Online = 4, Optimized = 16;

        public static int FeatureBits(GameDetails d)
        {
            var f = d?.features ?? new List<string>();
            int bits = 0;
            if (f.Any(x => x == "SinglePlayer")) bits |= Single;
            if (f.Any(x => x.Contains("Local") || x.Contains("SplitScreen"))) bits |= Local;
            if (f.Any(x => x.Contains("Online") || x.Contains("CrossPlatform"))) bits |= Online;
            if (d?.xbox_series_optimized == true || f.Contains("ConsoleGen9Optimized")) bits |= Optimized;
            return bits;
        }

        // Feature names for Playnite (players, 4K, HDR, 120 fps).
        public static List<string> FeatureNames(GameDetails d)
        {
            var f = d?.features ?? new List<string>();
            int bits = FeatureBits(d);
            var list = new List<string>();
            if ((bits & Single) != 0) list.Add("Single Player");
            if (f.Any(x => x.Contains("Local"))) list.Add("Local Multiplayer");
            if (f.Contains("SharedSplitScreen")) list.Add("Split Screen");
            if ((bits & Online) != 0) list.Add("Online Multiplayer");
            if (f.Any(x => x.StartsWith("XblCrossPlatform") || x.StartsWith("CrossPlatform"))) list.Add("Cross-Platform Multiplayer");
            if ((bits & Optimized) != 0) list.Add("Optimized for Xbox Series X|S");
            if (f.Contains("Capability4k")) list.Add("4K");
            if (f.Contains("CapabilityHDR")) list.Add("HDR");
            if (f.Contains("120fps")) list.Add("120 fps");
            if (f.Contains("XblAchievements")) list.Add("Achievements");
            if (f.Contains("XblCloudSaves")) list.Add("Cloud Saves");
            return list;
        }

        // ---------- Age and rating ----------

        public static readonly List<KeyValuePair<string, string>> AgeChoices = new List<KeyValuePair<string, string>>
        {
            Pair("", "Any (up to 18+)"), Pair("16", "Up to 16"), Pair("12", "Up to 12"), Pair("7", "Up to 7"), Pair("0", "All ages only"),
        };

        public static readonly List<KeyValuePair<string, string>> StarChoices = new List<KeyValuePair<string, string>>
        {
            Pair("", "Any"), Pair("3", "3 stars and up"), Pair("4", "4 stars and up"), Pair("4.5", "4.5 stars and up"),
        };

        public static List<KeyValuePair<string, string>> YearChoices()
        {
            var list = new List<KeyValuePair<string, string>> { Pair("", "Any") };
            for (int y = 2013; y <= DateTime.Now.Year + 1; y++) list.Add(Pair(y.ToString(), y.ToString()));  // +1: games announced for next year
            return list;
        }

        // The rating board shown for each country (Microsoft lists every board for every game).
        private static readonly Dictionary<string, string> Boards = new Dictionary<string, string>
        {
            ["US"] = "ESRB", ["CA"] = "ESRB", ["MX"] = "ESRB", ["AR"] = "ESRB", ["CL"] = "ESRB", ["CO"] = "ESRB", ["PE"] = "ESRB",
            ["CR"] = "ESRB", ["EC"] = "ESRB", ["GT"] = "ESRB", ["HN"] = "ESRB", ["NI"] = "ESRB", ["PA"] = "ESRB", ["PY"] = "ESRB",
            ["SV"] = "ESRB", ["UY"] = "ESRB", ["BO"] = "ESRB",
            ["BR"] = "DJCTQ", ["DE"] = "USK", ["AU"] = "COB-AU", ["NZ"] = "OFLC-NZ", ["JP"] = "CERO", ["KR"] = "GRB", ["TW"] = "CSRR",
            ["SA"] = "GCAM", ["ZA"] = "FPB", ["AE"] = "NMA-AE", ["ID"] = "IGRS", ["RU"] = "PCBP",
        };

        private static readonly HashSet<string> NotPegi = new HashSet<string>("HK SG MY TH PH VN IN IL BH KW OM QA EG MA DZ TN LY".Split(' '));

        public static string AgeRatingName(GameDetails d, string country)
        {
            var all = d?.age_ratings;
            if (all == null || all.Count == 0) return null;
            var board = Boards.TryGetValue(country ?? "", out var b) ? b : NotPegi.Contains(country ?? "") ? "IARC" : "PEGI";
            foreach (var name in new[] { board, "IARC", "PEGI" })
                if (all.TryGetValue(name, out var r) && !string.IsNullOrWhiteSpace(r?.rating)) return name + " " + r.rating.Trim();
            return null;
        }

        // ---------- Content warnings and genres ----------

        // Microsoft's rating descriptor codes (ESRB, PEGI and others), grouped like the PS Plus page.
        public static readonly List<(string Name, Regex Rx)> Warnings = new List<(string, Regex)>
        {
            ("Violence", Rx("vio")), ("Blood and gore", Rx("blo|gor")), ("Sexual content or nudity", Rx("sex|nud|sug")),
            ("Strong language", Rx("lan|swe|lyr")), ("Fear and horror", Rx("fea|hor")), ("Drugs, alcohol, tobacco", Rx("dru|alc|tob")),
            ("Gambling", Rx("gmb|simgam|gambl")), ("Crude humour", Rx("cruhum|mathum|commis")),
        };

        public static List<string> WarningsOf(GameDetails d)
        {
            var codes = string.Join(" ", (d?.age_ratings ?? new Dictionary<string, AgeRating>()).Values
                .SelectMany(r => r?.descriptors ?? new List<string>())).ToLowerInvariant();
            return Warnings.Where(w => w.Rx.IsMatch(codes)).Select(w => w.Name).ToList();
        }

        // Microsoft's own genre names ("Other", "Tools" and "Word" aren't offered as filters).
        public static readonly List<string> Genres = new List<string>
        {
            "Action & adventure", "Card & board", "Classics", "Family & kids", "Fighting", "Multi-player Online Battle Arena", "Music",
            "Platformer", "Puzzle & trivia", "Racing & flying", "Role playing", "Shooter", "Simulation", "Sports", "Strategy",
        };

        private static Regex Rx(string pattern) => new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        public static KeyValuePair<string, string> Pair(string key, string value) => new KeyValuePair<string, string>(key, value);
    }
}
