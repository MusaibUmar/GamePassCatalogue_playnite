using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using System.Runtime.Serialization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Newtonsoft.Json;
using GamePassCatalogue;

// Opens the real settings view, picks countries the way the country picker does, waits for the country's data
// to load from the live API, then reads what the window shows: plan choices, platform boxes, Play choices, notes.
static class CountryUiCheck
{
    static int failures;
    static void Expect(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failures++; }

    [STAThread]
    static void Main()
    {
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            var p = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA"), "Playnite", new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(p) ? Assembly.LoadFrom(p) : null;
        };
        Run();
        Console.WriteLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
        Environment.Exit(failures);
    }

    static void Pump(int ms = 0)
    {
        var until = DateTime.UtcNow.AddMilliseconds(ms);
        do { Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); if (ms > 0) Thread.Sleep(50); }
        while (DateTime.UtcNow < until);
    }

    static void Run()
    {
        var app = new Application();
        FakeJson.Install();
        var cache = Path.Combine(Path.GetTempPath(), "gp_ui_" + Guid.NewGuid().ToString("N"));
        var lib = (GamePassLibrary)FormatterServices.GetUninitializedObject(typeof(GamePassLibrary));
        typeof(GamePassLibrary).GetField("api", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(lib, new ApiClient(cache, new Version(0, 4)));

        var vm = (GamePassSettingsViewModel)FormatterServices.GetUninitializedObject(typeof(GamePassSettingsViewModel));
        var t = typeof(GamePassSettingsViewModel);
        void Set(string f, object v) => t.GetField(f, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(vm, v);
        Set("plugin", lib); Set("offer", Rules.Offer.All); Set("plans", Rules.Plans); Set("platformMessage", ""); Set("countrySearch", "");
        vm.Settings = new GamePassSettings { Country = "US", Plan = "ultimate", PlayMode = "cloud" };

        var view = new GamePassSettingsView { DataContext = vm };
        var win = new Window { Content = view, Width = 700, Height = 900, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -3000 };
        win.Show();
        vm.AdvancedOpen = true;   // the lists and "optimized" boxes live in Advanced settings
        Pump();

        var combos = Find<ComboBox>(win).ToList();
        ComboBox planCombo = combos[0], playCombo = combos[2];
        CheckBox Box(string start) => Find<CheckBox>(win).First(c => Text(c).StartsWith(start));
        string Items(ComboBox c) => string.Join(" / ", c.Items.Cast<KeyValuePair<string, string>>().Select(p => p.Value));
        string Note() => Find<TextBlock>(win).Select(x => x.Text ?? "").First(x => x.Contains("library") || x.Contains("Everything in Premium") || x.Contains("PC library"));

        void Pick(string cc)
        {
            var before = vm.Offer;
            vm.Country = cc;   // what clicking a country in the picker does
            for (int i = 0; i < 100 && vm.Offer == before; i++) Pump(100);  // wait for the country's data (live API)
            if (vm.Offer == before) Console.WriteLine("  (country data didn't load within 10 s)");
            Pump(300);
        }

        Console.WriteLine("United States:");
        Pick("US");
        Expect(Items(planCombo) == "Essential / Premium / Ultimate / PC Game Pass", "plan choices: " + Items(planCombo));
        Expect(Box("Xbox console").IsEnabled && Box("Cloud").IsEnabled, "console and cloud boxes enabled");
        Expect(Items(playCombo).Contains("Stream it in my browser"), "Play choices: " + Items(playCombo));

        Console.WriteLine("Albania (PC Game Pass only):");
        Pick("AL");
        Expect(Items(planCombo) == "PC Game Pass", "plan choices: " + Items(planCombo));
        Expect((string)planCombo.SelectedValue == "pcgp" && vm.Settings.Plan == "pcgp", "plan switched from Ultimate to: " + planCombo.SelectedValue);
        Expect(!Box("Xbox console").IsEnabled && Box("Xbox console").IsChecked == false, "console box greyed and unticked: \"" + Text(Box("Xbox console")) + "\"");
        Expect(!Box("Cloud").IsEnabled && Box("Cloud").IsChecked == false, "cloud box greyed and unticked: \"" + Text(Box("Cloud")) + "\"");
        Expect(Box("PC").IsEnabled && Box("PC").IsChecked == true, "PC ticked");
        Expect(!Items(playCombo).Contains("Stream"), "Play choices: " + Items(playCombo));
        Expect((string)playCombo.SelectedValue == "app", "Play shows: " + playCombo.SelectedValue + " (saved choice was cloud)");
        Expect(Note().Contains("Not sold in Albania: Essential, Premium, Ultimate"), "note: " + Note().Replace("\n", " | "));
        Expect(!Box("Only games optimized").IsEnabled, "\"optimized for Xbox Series\" greyed");
        Expect(!Box("Ubisoft+").IsEnabled && Box("EA Play").IsEnabled, "lists: \"" + Text(Box("Ubisoft+")) + "\", EA Play enabled");
        Expect(vm.VerifySettings(out var e1), "saves fine " + string.Join(" ", e1));

        Console.WriteLine("Greece (all plans, no cloud):");
        vm.Plan = "ultimate"; Pump();
        Expect(vm.Settings.Plan == "pcgp", "in Albania, Ultimate can't be picked (stays " + vm.Settings.Plan + ")");
        Pick("GR");
        Expect(Items(planCombo) == "Essential / Premium / Ultimate / PC Game Pass", "plan choices: " + Items(planCombo));
        Expect((string)planCombo.SelectedValue == "pcgp", "PC Game Pass kept on arrival (it's sold here): " + planCombo.SelectedValue);
        planCombo.SelectedValue = "ultimate"; Pump();   // the user picks Ultimate in the combo
        Expect(vm.Settings.Plan == "ultimate", "Ultimate picked: " + vm.Settings.Plan);
        Expect(Box("Xbox console").IsEnabled, "console box enabled");
        Expect(!Box("Cloud").IsEnabled && Box("Cloud").IsChecked == false, "cloud box greyed: \"" + Text(Box("Cloud")) + "\"");
        Expect(!Items(playCombo).Contains("Stream"), "Play choices: " + Items(playCombo));
        Expect(Note().Contains("Cloud play isn't offered in Greece"), "note: " + Note());
        Expect(vm.VerifySettings(out var e2), "saves fine " + string.Join(" ", e2));

        Console.WriteLine("Back to the United States:");
        Pick("US");
        Expect(Items(planCombo) == "Essential / Premium / Ultimate / PC Game Pass", "plan choices: " + Items(planCombo));
        Expect(Box("Cloud").IsEnabled && Box("Cloud").IsChecked == true, "cloud box enabled and ticked again (the earlier choice is kept)");
        Expect(Items(playCombo).Contains("Stream"), "Play choices: " + Items(playCombo));
        Expect((string)playCombo.SelectedValue == "cloud", "Play back to the saved choice: " + playCombo.SelectedValue);

        win.Close();
        try { Directory.Delete(cache, true); } catch { }
    }

    static string Text(CheckBox c) => c.Content is TextBlock tb ? tb.Text : c.Content as string ?? "";

    static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T hit) yield return hit;
            foreach (var x in Find<T>(child)) yield return x;
        }
    }
}

// Playnite gives plugins its JSON reader at runtime; outside Playnite this stands in for it, using the same library.
class FakeJson : RealProxy
{
    FakeJson() : base(typeof(Playnite.SDK.Data.IDataSerializer)) { }
    public static void Install() =>
        typeof(Playnite.SDK.Data.Serialization).GetField("serializer", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, new FakeJson().GetTransparentProxy());
    public override IMessage Invoke(IMessage msg)
    {
        var call = (IMethodCallMessage)msg;
        var m = (MethodInfo)call.MethodBase;
        object r = m.Name == "FromJson" ? JsonConvert.DeserializeObject((string)call.Args[0], m.ReturnType)
                 : m.Name == "FromJsonFile" ? JsonConvert.DeserializeObject(File.ReadAllText((string)call.Args[0]), m.ReturnType)
                 : m.Name == "GetClone" ? JsonConvert.DeserializeObject(JsonConvert.SerializeObject(call.Args[0]), m.ReturnType)
                 : throw new NotSupportedException(m.Name);
        return new ReturnMessage(r, null, 0, call.LogicalCallContext, call);
    }
}
