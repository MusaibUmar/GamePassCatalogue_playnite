using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;

namespace GamePassCatalogue
{
    // Built in code (no XAML) so the plugin compiles with plain csc. One scrolling page, as in the approved mockup
    // (market_research/ui_mockups/versions/gamepass_settings_v1_2026-12-06).
    public class GamePassSettingsView : UserControl
    {
        private StackPanel panel = new StackPanel { Margin = new Thickness(20) };

        public GamePassSettingsView()
        {
            var root = panel;

            Header("1. Your Xbox country", first: true);
            Note("The catalogue, cloud games and leaving dates differ by country. Choose the country your Microsoft account is in.");
            CountryPicker();

            Header("2. Your Game Pass plan");
            Combo("Plans", "Plan");
            BoundNote("PlanNote");

            Header("3. Platforms");
            Label("Platforms (at least one):");
            BoundCheck("PlatConsole", "ConsoleLabel", "ConsoleOffered");
            Check("PlatPC", "PC");
            BoundCheck("PlatCloud", "CloudLabel", "CloudOffered");
            BoundNote("PlatformMessage").Foreground = System.Windows.Media.Brushes.OrangeRed;

            Header("Leaving and coming soon");
            Label("Warn me when a game leaves within this many days (0 = off):");
            Text("WarnDays");
            Check("Settings.AddComing", "Add games before they arrive (tagged \"Coming soon\" until they do)");
            Note("Microsoft does not say which plan a coming game will join, so it shows as \"plan unknown\" until it arrives. It may land in a higher plan than yours.");
            Check("Settings.NotifyNewGames", "Notify me when Game Pass adds games");
            Label("When a game leaves Game Pass:");
            Combo("LeftActions", "Settings.LeftAction");

            Header("Playing");
            Label("When I press Play:");
            Combo("PlayModes", "PlayMode");

            // ---------- Advanced (collapsed) ----------
            var expander = new Expander { Header = new TextBlock { Text = "Advanced settings", FontWeight = FontWeights.Bold, FontSize = 15 }, Margin = new Thickness(0, 18, 0, 0) };
            expander.SetBinding(Expander.IsExpandedProperty, new Binding("AdvancedOpen") { Mode = BindingMode.TwoWay });
            var adv = new StackPanel { Margin = new Thickness(16, 6, 0, 0) };
            expander.Content = adv;
            root.Children.Add(expander);
            panel = adv;

            Sub("Players (tick any mix)");
            Check("AllPlayers", "All games");
            Check("PlayersSingle", "Single player");
            Check("PlayersLocal", "Local multiplayer or split screen");
            Check("PlayersOnline", "Online multiplayer");
            Note("\"All games\" can't be combined: ticking another option replaces it, and unticking every option brings it back.");

            Sub("Lists");
            BoundCheck("Settings.ListDayOne", "DayOneLabel", "DayOneOffered");
            BoundCheck("Settings.ListEaPlay", "EaPlayLabel", "EaPlayOffered");
            BoundCheck("Settings.ListUbisoft", "UbisoftLabel", "UbisoftOffered");

            Sub("Features");
            Check("Settings.OnlyOptimized", "Only games optimized for Xbox Series X|S").SetBinding(IsEnabledProperty, new Binding("ConsoleOffered"));

            Sub("Age and rating");
            Label("Highest age rating:");
            Combo("AgeChoices", "Settings.MaxAge");
            Label("Player rating in the Microsoft Store:");
            Combo("StarChoices", "Settings.MinStars");
            Label("Released between:");
            var years = new StackPanel { Orientation = Orientation.Horizontal };
            years.Children.Add(MakeCombo("YearChoices", "Settings.YearFrom", 120));
            years.Children.Add(new TextBlock { Text = "and", Margin = new Thickness(8, 4, 8, 0), Opacity = 0.7 });
            years.Children.Add(MakeCombo("YearChoices", "Settings.YearTo", 120));
            panel.Children.Add(years);

            Sub("Content: show games that contain");
            Toggles("Warnings");
            Note("Untick a topic to hide games rated for it. Games without rating details stay.");

            Sub("Genres: show games in");
            Toggles("Genres");
            Note("Untick a genre to hide it. A game in several genres stays while any of its genres is ticked.");

            Sub("Metadata");
            Check("Settings.OverwriteExisting", "Overwrite existing metadata (otherwise only empty fields are filled, so your edits are kept)");
            Check("Settings.ImportDescription", "Description");
            Check("Settings.ImportImages", "Cover and background (untick to let other metadata plugins provide them)");
            Check("Settings.ImportGenresCompanies", "Genres, developer and publisher");
            Check("Settings.ImportReleaseDate", "Release date");
            Check("Settings.ImportScore", "Community score (Microsoft Store player rating)");
            Check("Settings.ImportAgeRating", "Age rating (for your country's rating board)");
            Check("Settings.ImportFeatures", "Features (players, 4K, HDR, 120 fps)");

            Sub("Tags");
            Check("Settings.TagList", "Which list a game is in (Day one, EA Play, Ubisoft+ Classics)");
            Check("Settings.TagLeaving", "Leaving soon (with the last day)");
            Check("Settings.TagComing", "Coming soon (with the arrival date when known)");
            Check("Settings.TagNewMonth", "New this <month> (e.g. \"New this December\")");

            Sub("Updates");
            Label("Check for catalogue updates every this many hours (1–168):");
            Text("CacheHours");
            Note("Game Pass adds and removes games in waves twice a month. Checks that find nothing new cost almost nothing, so 24 hours is a good default.");

            panel = root;
            Header("Plugin updates");
            Check("Settings.CheckForUpdates", "Tell me when a new version of this plugin is available");

            Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        // A checkbox whose label and enabled state follow the plan and country (e.g. "EA Play games (not in Premium)").
        private void BoundCheck(string path, string labelPath, string enabledPath)
        {
            var text = new TextBlock();
            text.SetBinding(TextBlock.TextProperty, new Binding(labelPath));
            var check = new CheckBox { Content = text, Margin = new Thickness(0, 2, 0, 2) };
            check.SetBinding(ToggleButton.IsCheckedProperty, new Binding(path) { Mode = BindingMode.TwoWay });
            check.SetBinding(IsEnabledProperty, new Binding(enabledPath));
            panel.Children.Add(check);
        }

        private void Combo(string itemsPath, string valuePath) => panel.Children.Add(MakeCombo(itemsPath, valuePath, 300));

        private static ComboBox MakeCombo(string itemsPath, string valuePath, double minWidth)
        {
            var combo = new ComboBox { DisplayMemberPath = "Value", SelectedValuePath = "Key", Margin = new Thickness(0, 0, 0, 4), MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = minWidth };
            combo.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(itemsPath));
            combo.SetBinding(Selector.SelectedValueProperty, new Binding(valuePath) { Mode = BindingMode.TwoWay });
            return combo;
        }

        // A closed field showing the country; clicking it opens a search box and an A-Z list; picking closes it.
        private void CountryPicker()
        {
            var field = new ToggleButton { HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 4, 8, 4), MinWidth = 300, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left };
            field.SetBinding(ContentControl.ContentProperty, new Binding("CountryName"));
            field.SetBinding(ToggleButton.IsCheckedProperty, new Binding("CountryOpen") { Mode = BindingMode.TwoWay });
            AutomationName(field, "Country");
            panel.Children.Add(field);

            var drop = new StackPanel { MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 300, Margin = new Thickness(0, 4, 0, 4) };
            drop.SetBinding(VisibilityProperty, new Binding("CountryOpen") { Converter = new BooleanToVisibilityConverter() });
            var search = new TextBox();
            search.SetBinding(TextBox.TextProperty, new Binding("CountrySearch") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            AutomationName(search, "Search countries");
            var list = new ListBox { MaxHeight = 260, DisplayMemberPath = "Value", SelectedValuePath = "Key" };
            list.SetBinding(ItemsControl.ItemsSourceProperty, new Binding("CountryMatches"));
            AutomationName(list, "Country");
            // Pick with a click or Enter (a selection change alone also fires while arrowing through the list).
            void Pick() { if (list.SelectedValue is string code) ((GamePassSettingsViewModel)DataContext).Country = code; }
            list.MouseLeftButtonUp += (s, e) => Pick();
            list.KeyDown += (s, e) => { if (e.Key == Key.Enter) Pick(); };
            search.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) ((GamePassSettingsViewModel)DataContext).CountryOpen = false;
                else if (e.Key == Key.Enter && list.Items.Count > 0) ((GamePassSettingsViewModel)DataContext).Country = ((Country)list.Items[0]).Key;
                else if (e.Key == Key.Down && list.Items.Count > 0) { list.SelectedIndex = 0; (list.ItemContainerGenerator.ContainerFromIndex(0) as UIElement)?.Focus(); }
            };
            drop.IsVisibleChanged += (s, e) => { if (drop.IsVisible) search.Dispatcher.BeginInvoke(new System.Action(() => search.Focus())); };
            drop.Children.Add(search);
            drop.Children.Add(list);
            panel.Children.Add(drop);
        }

        private static void AutomationName(DependencyObject o, string name) => System.Windows.Automation.AutomationProperties.SetName(o, name);

        private void Header(string text, bool first = false) =>
            panel.Children.Add(new TextBlock { Text = text, FontWeight = FontWeights.Bold, FontSize = 15, Margin = new Thickness(0, first ? 0 : 18, 0, 6) });

        private void Sub(string text) =>
            panel.Children.Add(new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 4) });

        private void Label(string text) => panel.Children.Add(new TextBlock { Text = text, Margin = new Thickness(0, 6, 0, 2) });

        private void Note(string text) =>
            panel.Children.Add(new TextBlock { Text = text, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4) });

        private TextBlock BoundNote(string path)
        {
            var t = new TextBlock { Opacity = 0.8, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4) };
            t.SetBinding(TextBlock.TextProperty, new Binding(path));
            panel.Children.Add(t);
            return t;
        }

        private void Text(string path)
        {
            var box = new TextBox { Margin = new Thickness(0, 0, 0, 4), MaxWidth = 120, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 80 };
            box.SetBinding(TextBox.TextProperty, new Binding(path) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            panel.Children.Add(box);
        }

        private CheckBox Check(string path, string label)
        {
            var check = new CheckBox { Content = label, Margin = new Thickness(0, 2, 0, 2) };
            check.SetBinding(ToggleButton.IsCheckedProperty, new Binding(path) { Mode = BindingMode.TwoWay });
            panel.Children.Add(check);
            return check;
        }


        // Two columns of checkboxes bound to a list of Toggle items.
        private void Toggles(string itemsPath, double width = 200)
        {
            var items = new ItemsControl();
            var factory = new FrameworkElementFactory(typeof(CheckBox));
            factory.SetBinding(ContentControl.ContentProperty, new Binding("Name"));
            factory.SetBinding(ToggleButton.IsCheckedProperty, new Binding("IsOn") { Mode = BindingMode.TwoWay });
            factory.SetValue(MarginProperty, new Thickness(0, 2, 12, 2));
            factory.SetValue(WidthProperty, width);
            items.ItemTemplate = new DataTemplate { VisualTree = factory };
            var wrap = new FrameworkElementFactory(typeof(WrapPanel));
            wrap.SetValue(MaxWidthProperty, 440.0);
            wrap.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Left);
            items.ItemsPanel = new ItemsPanelTemplate(wrap);
            items.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(itemsPath));
            panel.Children.Add(items);
        }

    }
}
