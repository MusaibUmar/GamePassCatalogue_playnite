using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GamePassCatalogue;

// Opens the real settings view in a window and flips every combo box and checkbox back and forth, like a user would.
// A feedback loop between the view and the view model crashes this process (stack overflow), as it crashed Playnite.
static class SettingsUiCheck
{
    [STAThread]
    static void Main()
    {
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            var p = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA"), "Playnite", new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(p) ? Assembly.LoadFrom(p) : null;
        };
        Run();
    }

    static void Pump() => Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));

    static void Run()
    {
        var app = new Application();
        var vm = (GamePassSettingsViewModel)FormatterServices.GetUninitializedObject(typeof(GamePassSettingsViewModel));
        var t = typeof(GamePassSettingsViewModel);
        t.GetField("offer", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(vm, Rules.Offer.All);
        t.GetField("platformMessage", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(vm, "");
        t.GetField("plans", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(vm, Rules.Plans);
        t.GetField("countrySearch", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(vm, "");
        vm.Settings = new GamePassSettings();
        var view = new GamePassSettingsView { DataContext = vm };
        var win = new Window { Content = view, Width = 700, Height = 900, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -3000 };
        win.Show();
        vm.AdvancedOpen = true;
        Pump();

        var combos = Find<ComboBox>(win).ToList();
        var checks = Find<CheckBox>(win).ToList();
        Console.WriteLine($"{combos.Count} combo boxes, {checks.Count} checkboxes");
        foreach (var plan in new[] { "premium", "ultimate", "essential", "pcgp", "ultimate", "premium", "ultimate" })
        {
            vm.Plan = plan;  // what the plan combo does
            Pump();
            Console.WriteLine($"plan {plan}: settings say {vm.Settings.Plan}, combo shows {combos[0].SelectedValue}");
        }
        for (int round = 0; round < 2; round++)
        {
            foreach (var c in combos)
                for (int i = 0; i < c.Items.Count; i++) { c.SelectedIndex = i; Pump(); }
            foreach (var c in checks.Where(c => c.IsEnabled)) { c.IsChecked = !c.IsChecked; Pump(); c.IsChecked = !c.IsChecked; Pump(); }
        }
        Console.WriteLine($"OK: no loop. Final plan {vm.Settings.Plan}, play {vm.Settings.PlayMode}");
        win.Close();
    }

    static System.Collections.Generic.IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T hit) yield return hit;
            foreach (var x in Find<T>(child)) yield return x;
        }
    }
}
