using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Newtonsoft.Json;
using GamePassCatalogue;

// Runs the plugin's own Included() on the real export files for the same scenarios as the mockup check (count.js).
static class Check
{
    static void Main(string[] a)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            var p = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA"), "Playnite", new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(p) ? Assembly.LoadFrom(p) : null;
        };
        Run(a[0]);
    }

    static void Run(string exp)
    {
        var details = JsonConvert.DeserializeObject<Dictionary<string, GameDetails>>(File.ReadAllText(Path.Combine(exp, "games.json")));
        var lib = (GamePassLibrary)FormatterServices.GetUninitializedObject(typeof(GamePassLibrary));
        var vm = (GamePassSettingsViewModel)FormatterServices.GetUninitializedObject(typeof(GamePassSettingsViewModel));
        typeof(GamePassSettingsViewModel).GetField("offer", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(vm, Rules.Offer.All);
        typeof(GamePassSettingsViewModel).GetField("plans", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(vm, Rules.Plans);
        typeof(GamePassSettingsViewModel).GetField("platformMessage", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(vm, "");
        lib.settings = vm;
        var included = typeof(GamePassLibrary).GetMethod("Included", BindingFlags.NonPublic | BindingFlags.Instance);

        foreach (var (name, tweak) in new (string, Action<GamePassSettings>)[]
        {
            ("US ultimate defaults", s => { }),
            ("US essential", s => s.Plan = "essential"),
            ("US premium", s => s.Plan = "premium"),
            ("US PC Game Pass", s => s.Plan = "pcgp"),
            ("GB ultimate, console only, no EA Play", s => { s.Country = "GB"; s.PC = false; s.Cloud = false; s.ListEaPlay = false; }),
            ("JP premium, local players, 4 stars", s => { s.Country = "JP"; s.Plan = "premium"; s.PlayersLocal = true; s.MinStars = "4"; }),
            ("BR ultimate, up to 12, no Shooter, no Violence", s => { s.Country = "BR"; s.MaxAge = "12"; s.HiddenGenres = new List<string> { "Shooter" }; s.HiddenWarnings = new List<string> { "Violence" }; }),
            ("US ultimate, cloud only, optimized, 2020-2023", s => { s.Console = false; s.PC = false; s.OnlyOptimized = true; s.YearFrom = "2020"; s.YearTo = "2023"; }),
            ("US ultimate, no coming, no day one", s => { s.AddComing = false; s.ListDayOne = false; }),
            ("IN PC Game Pass, online, single", s => { s.Country = "IN"; s.Plan = "pcgp"; s.PlayersOnline = true; s.PlayersSingle = true; }),
        })
        {
            var s = new GamePassSettings();
            tweak(s);
            vm.Settings = s;
            var market = JsonConvert.DeserializeObject<MarketFile>(File.ReadAllText(Path.Combine(exp, s.Country + ".json")));
            var offer = Rules.Offer.From(market);
            int n = market.games.Count(g => (bool)included.Invoke(lib, new object[] { g, details.TryGetValue(g.id, out var d) ? d : null, offer }));
            Console.WriteLine($"{name}: {n}");
        }
    }
}
