using AllKeyShopPriceWatcher;
using Newtonsoft.Json;
using Playnite.SDK;
using Playnite.SDK.Data;
using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;

internal static partial class Integration
{
    internal static void LoadLanguage(string locale, ZipArchive archive = null)
    {
        ResourceDictionary Read(string code)
        {
            var name = "Localization/" + code + ".xaml";
            using (var stream = archive == null
                ? File.OpenRead(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name))
                : archive.Entries.Single(e => e.FullName.Replace('\\', '/') == name).Open())
                return (ResourceDictionary)XamlReader.Load(stream);
        }
        var resources = new ResourceDictionary();
        var english = Read("en_US");
        resources.MergedDictionaries.Add(english);
        if (locale != "en_US" && locale != "ja_JP")
        {
            var local = Read(locale);
            string Tokens(string value) => string.Join(",", Regex.Matches(value, @"\{\d+(?::[^}]+)?\}")
                .Cast<Match>().Select(m => m.Value).OrderBy(s => s));
            Check(local.Count == english.Count && english.Keys.Cast<string>().All(key =>
                key.StartsWith("LOCAKSWatcher") && !string.IsNullOrWhiteSpace(local[key] as string) &&
                Tokens((string)local[key]) == Tokens((string)english[key])), locale + " keys and placeholders");
            resources.MergedDictionaries.Add(local);
        }

        var provider = Mock<IResourceProvider>(call =>
        {
            var key = (string)call.Args[0];
            if (call.MethodName == "GetString" && !resources.Contains(key)) throw new InvalidDataException(key);
            return resources[key];
        });
        typeof(ResourceProvider).GetMethod("SetGlobalProvider", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { provider });
    }

    internal static void CheckLanguages(string path)
    {
        Check(PluginUpdates.ValidEntry("Localization/pt_BR.xaml") &&
            !PluginUpdates.ValidEntry("Localization/../en_US.xaml") && !PluginUpdates.ValidEntry("Other/de_DE.xaml") &&
            !PluginUpdates.ValidEntry("Localization/en_US.dll"), "Package paths");
        using (var archive = new ZipArchive(File.OpenRead(path)))
        {
            Check(archive.Entries.All(e => PluginUpdates.ValidEntry(e.FullName.Replace('\\', '/'))), "Package contents");
            var locales = new[] { "es_ES", "en_US", "fr_FR", "it_IT", "de_DE", "pt_BR", "pt_PT", "ja_JP" };
            var refresh = new[] { "Actualizar", "Refresh", "Actualiser", "Aggiorna", "Aktualisieren", "Atualizar", "Atualizar", "Refresh" };
            string saved = @"{""Name"":""RPG"",""Region"":""Global + Europa"",""Edition"":""Early Access"",""Platform"":""Todas""}";
            for (int i = 0; i < locales.Length; i++)
            {
                var locale = locales[i];
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(locale.Replace('_', '-'));
                LoadLanguage(locale, archive);
                var prefs = new Preferences();
                var list = JsonConvert.DeserializeObject<WatchList>(saved);
                prefs.Lists.Add(list);
                var settings = new SettingsView(() => prefs);
                settings.Bind();
                var layout = (StackPanel)((ScrollViewer)settings.Content).Content;
                var sellers = layout.Children.OfType<DataGrid>().Single().Columns.OfType<DataGridComboBoxColumn>().Single();
                Check(sellers.ItemsSource.Cast<SettingsView.SellerOption>().First().Label == Labels.T("AllSellers") &&
                    layout.Children.OfType<Expander>().Any(e => Equals(e.Header, Labels.T("Columns"))) &&
                    layout.Children.OfType<Expander>().Any(e => Equals(e.Header, Labels.T("Advanced"))),
                    locale + " sellers and settings");
                var pickers = layout.Children.OfType<WrapPanel>().SelectMany(p => p.Children.OfType<StackPanel>())
                    .SelectMany(p => p.Children.OfType<ComboBox>()).ToList();
                settings.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
                Check(pickers[3].Text == Labels.T("EarlyAccess") && (string)pickers[2].SelectedValue == "Global + Europa",
                    locale + " filters");
                pickers[3].Text = "Custom Edition";
                Check(list.Edition == "Custom Edition", locale + " custom edition");
                pickers[3].Text = Labels.T("EarlyAccess");
                saved = JsonConvert.SerializeObject(list);
                var prices = new GamePrices { Fetched = DateTime.UtcNow };
                prices.Offers.Add(new PricePoint { Platform = "Steam", Edition = "Early Access", Region = "Europa",
                    Amount = 12.34m, Gift = true });
                var offer = prices.Current(list);
                Check(offer?.Amount == 12.34m && offer.Description.Contains(Labels.T("Gift")) &&
                    list.Name == "RPG" && list.Edition == "Early Access" && list.Platform == "Todas", locale + " persisted selection");
                var panel = new WatchView(null);
                panel.Update(prefs.Lists.ToList(), new System.Collections.Generic.List<WatchRow>(), "", false, prefs.Columns);
                var dock = (DockPanel)panel.Content;
                var action = dock.Children.OfType<StackPanel>().Single().Children.OfType<WrapPanel>()
                    .SelectMany(w => w.Children.OfType<Button>()).First();
                var title = dock.Children.OfType<DataGrid>().Single().Columns[0].Header;
                Check((string)action.Content == refresh[i] && (string)title == Labels.T("Title") &&
                    Labels.Format("Deal", "Demo", 12.34m, Labels.T("Annual"), 10m, offer.Description).Contains("Demo") &&
                    Labels.Format("Paused", DateTime.Now).Length > 0, locale + " panel and notifications");
            }
        }
    }
}
