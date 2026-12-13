using AllKeyShopPriceWatcher;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

internal static class Program
{
    internal const string Example = "https://www.allkeyshop.com/blog/list/demo/2/";
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 2 && args[0] == "--languages")
            {
                Integration.CheckLanguages(args[1]);
                return 0;
            }
            Integration.LoadLanguage("es_ES");
            if (args.Length == 2 && args[0] == "--samples")
            {
                Samples(args[1]);
                return 0;
            }
            if (args.Length == 2 && args[0] == "--package")
            {
                Integration.Run(args[1]);
                return 0;
            }
            if (args.Length == 1 && args[0] == "--integration")
            {
                Integration.Run();
                Controls();
            }
            else if (args.Length == 3 && args[0] == "--release")
            {
                var data = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(args[1]));
                var version = PluginUpdates.Candidate(data, new Version(0, 1, 3, 0));
                var asset = PluginUpdates.Asset(data, version);
                var bytes = File.ReadAllBytes(args[2]);
                PluginUpdates.Verify(bytes, asset, version, Guid.Parse("25a8fcb6-15ba-49bf-992b-306b129c1d57"));
                Check(PluginUpdates.Candidate(data, PluginUpdates.Installed) == null, "Evita volver a una versión anterior");
                bytes[0] ^= 1;
                try { PluginUpdates.Verify(bytes, asset, version, Guid.Empty); throw new Exception("Hash aceptado"); }
                catch (InvalidDataException) { Check(true, "Rechaza un paquete modificado"); }
            }
            else if (args.Length == 2 && args[0] == "--live") Live(args[1]).GetAwaiter().GetResult();
            else if (args.Length == 2) Offline(args[0], args[1]).GetAwaiter().GetResult();
            else throw new ArgumentException("Uso: Smoke.exe --integration | --live URL | <directorio de capturas> URL | --package DLL");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }

    private static void Samples(string folder)
    {
        var list = new WatchList();
        var now = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
        foreach (var path in Directory.GetFiles(folder, "*.html"))
        {
            var id = Path.GetFileNameWithoutExtension(path);
            var prices = AllKeyShopClient.ParsePrices(File.ReadAllText(path), id,
                File.ReadAllText(Path.ChangeExtension(path, ".json")), now);
            var card = prices.Current(list);
            var low = prices.Low(list, false);
            var year = prices.Low(list, true);
            Console.WriteLine($"{id}: {card?.Amount} {card?.Description} | {low?.Amount} | {year?.Amount}");
            Check(!prices.Offers.Any(p => p.Account) && (year == null || year.Amount >= low.Amount), "Selección " + id);
            if (id == "698")
            {
                Check(card.Amount == 3.74m && low.Amount == 0.56m && year.Amount == 3.05m, "Wolfenstein");
                var steam = new WatchList { Platform = "Steam", Region = "Global", Edition = "Standard" };
                Check(prices.Low(steam, false).Amount == 3.08m, "Histórico de Steam Global Standard");
            }
            if (id == "155961")
                Check(card.Gift && card.Amount == 7.51m && prices.Current(new WatchList { IncludeGifts = false }).Amount == 9.74m, "Regalos");
            if (id == "31963")
                Check(card.Amount == 7.97m && prices.Current(new WatchList { Platform = "Steam", Region = "Global",
                    IncludeGifts = false }).Amount == 9.91m, "Plataforma");
            if (id == "140268") Check(card == null && low == null, "Sin ofertas");
            if (id == "159569") Check(card.Amount == 93.29m, "Marcadores vacíos");
        }
    }

    private static void Controls()
    {
        var list = new WatchList();
        Check(!list.IgnoreOwned && list.Margin == 10, "Valores por defecto");
        Check(AllKeyShopClient.NormalizeList(Example + "?utm_source=test") == Example, "Normalización");
        Check(AllKeyShopClient.NormalizeList("https://www.allkeyshop.com.example/blog/list/test/1/") == null, "Dominio inválido");
        Check(OfferRules.TitleKey("Hellblade: Senua’s Sacrifice") == "HELLBLADESENUASSACRIFICE", "Normalización de propiedad");
        var low = new PricePoint { Amount = 10 };
        var current = new PricePoint { Amount = 11 };
        Check(OfferRules.IsOffer(list, current, low), "Límite porcentual inclusivo");
        current.Amount = 11.01m;
        Check(!OfferRules.IsOffer(list, current, low), "Fuera del límite");
        list.AbsoluteMargin = 2;
        Check(OfferRules.IsOffer(list, current, low), "Margen absoluto alternativo");
        Check(!OfferRules.IsOffer(list, current, null), "Sin mínimo no hay alerta");
        Check(OfferRules.PriceIdentity("698:All", 1.10m) == OfferRules.PriceIdentity("698:Resellers", 1.1m),
            "Identidad compartida entre filtros");

        var options = new Preferences();
        options.Lists.Add(list);
        var ui = new SettingsView(() => options);
        ui.Bind();
        Check(ui.Content is ScrollViewer, "Construcción WPF de ajustes");
        var panel = (StackPanel)((ScrollViewer)ui.Content).Content;
        var expanders = panel.Children.OfType<Expander>().ToList();
        Check(expanders.Count == 2 && expanders.All(e => !e.IsExpanded), "Columnas y opciones avanzadas plegadas");
        var advanced = (StackPanel)expanders.Last().Content;
        var limit = advanced.Children.OfType<DockPanel>().First().Children.OfType<TextBox>().Single();
        limit.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => { }));
        limit.SetCurrentValue(TextBox.TextProperty, "45");
        Check(options.Network.GamesPerHour == 45, "Edición del límite desde WPF");
        limit.SetCurrentValue(TextBox.TextProperty, "abc");
        Check(!ui.Commit(), "Rechaza texto no numérico en la sección plegada");
        advanced.Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(options.Network.GamesPerHour == 30 && ui.Commit(), "Restablece opciones avanzadas");
        var pickers = panel.Children.OfType<WrapPanel>().SelectMany(p => p.Children.OfType<StackPanel>())
            .SelectMany(p => p.Children.OfType<ComboBox>()).ToList();
        var selector = pickers.First();
        selector.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => { }));
        var table = panel.Children.OfType<DataGrid>().First();
        Check(options.UpdateMode == 1, "Detección de versiones por defecto");
        Check(selector.DataContext == list && selector.SelectedIndex == 0, "Selección inicial de filtros");
        selector.SelectedIndex = 1;
        Check(list.AnnualLow, "Desplegable anual conectado a la lista");
        options.Lists.Add(new WatchList { Platform = "Steam" });
        table.SelectedIndex = 1;
        Check(selector.SelectedIndex == 0 && list.AnnualLow && (string)pickers[1].SelectedValue == "Steam",
            "Configuración independiente al cambiar de lista");
        table.SelectedIndex = 0;
        selector.SelectedIndex = 0;
        Check(!list.AnnualLow && list.IncludeGifts, "Histórico y regalos");
        var watcher = new WatchView(null);
        var layout = new Preferences().Columns;
        watcher.Update(new List<WatchList> { list }, new List<WatchRow>(), "Prueba", false, layout);
        Check(watcher.Content is DockPanel, "Construcción WPF del panel lateral");
        var header = ((DockPanel)watcher.Content).Children.OfType<StackPanel>().Single();
        var labels = header.Children.OfType<TextBlock>()
            .Concat(header.Children.OfType<WrapPanel>().SelectMany(panel => panel.Children.OfType<TextBlock>()))
            .ToList();
        watcher.Resources["TextBrush"] = System.Windows.Media.Brushes.White;
        Check(labels.Count == 4 && labels.All(block => block.Foreground == System.Windows.Media.Brushes.White),
            "El título, la búsqueda, el estado y el contador usan el color del tema oscuro");
        watcher.Resources["TextBrush"] = System.Windows.Media.Brushes.Black;
        Check(labels.All(block => block.Foreground == System.Windows.Media.Brushes.Black),
            "Los cuatro textos reaccionan a un tema claro");
        var columns = ((DockPanel)watcher.Content).Children.OfType<DataGrid>().Single().Columns
            .Select(c => c.Header is TextBlock heading ? heading.Text : (string)c.Header);
        Check(columns.SequenceEqual(new[] { "Nombre del juego", "Precio oficial", "Tarjeta",
            "Mejor histórico", "Mejor 1 año", "Sobre mínimo", "Oferta", "Descuento", "Tienda", "Última observación", "Fecha referencia", "Estado" }),
            "Orden de columnas");
        layout.Move(layout.ToList().FindIndex(c => c.Id == "observed"), 0);
        layout.Single(c => c.Id == "low").Visible = false;
        layout.Single(c => c.Id == "list").Visible = true;
        watcher.Update(new List<WatchList> { list }, new List<WatchRow>(), "Prueba", false, layout);
        Check(columns.First() == "Última observación" && columns.Contains("Lista") && !columns.Contains("Mejor histórico"),
            "Orden y visibilidad personalizados");
        var quote = new GamePrices();
        quote.Offers.Add(new PricePoint { Amount = 50, Official = true });
        quote.Offers.Add(new PricePoint { Amount = 30 });
        quote.Lows.Add(new PricePoint { Amount = 20 });
        var snapshot = new ListSnapshot { Fetched = DateTime.UtcNow };
        var item = new WishlistGame { Id = "698", Name = "Demo" };
        var owned = new HashSet<string>();
        var discount = new WatchRow(list, snapshot, item, quote, owned, 60, false);
        quote.Fetched = DateTime.UtcNow;
        quote.Annual.Add(new PricePoint { Amount = 29, Date = DateTime.UtcNow });
        list.AnnualLow = true;
        var annual = new WatchRow(list, snapshot, item, quote, owned, 60, false);
        Check(annual.Interesting && annual.LowAmount == 20 && annual.AnnualAmount == 29 &&
            annual.Difference == 1m / 29m, "El margen usa la referencia anual");
        list.AnnualLow = false;
        Check(!new WatchRow(list, snapshot, item, quote, owned, 60, false).Interesting, "El histórico cambia el resultado");
        Check(discount.SavingsRate == 0.40m && discount.Discount == "40 %",
            "Ahorro del 40 % al bajar de 50 € a 30 €");
        quote.Offers[1].Amount = 50;
        Check(new WatchRow(list, snapshot, item, quote, owned, 60, false).SavingsRate == 0m,
            "Sin ahorro cuando ambos precios coinciden");
        quote.Offers.RemoveAt(0);
        Check(new WatchRow(list, snapshot, item, quote, owned, 60, false).Discount == "—",
            "Descuento sin precio de referencia");

        var temporary = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var statePath = Path.Combine(temporary, "watch-state.json");
        var state = new WatchState();
        state.Alerts[list.Id] = new Dictionary<string, decimal> { ["698:All"] = 1.10m };
        try
        {
            state.Save(statePath);
            state.Save(statePath);
            Check(WatchState.Load(statePath).Alerts[list.Id]["698:All"] == 1.10m, "Persistencia y reemplazo de alertas");
        }
        finally
        {
            if (File.Exists(statePath)) File.Delete(statePath);
            if (Directory.Exists(temporary)) Directory.Delete(temporary);
        }

    }

    private static async Task Offline(string folder, string url)
    {
        Controls();
        using (var client = new AllKeyShopClient(new CaptureHandler(folder)))
        {
            var games = await client.WishlistAsync(url, CancellationToken.None);
            Check(games.Count == 52 && games.All(g => g.Id != null), "Paginación 50 + 2 e identificadores");
            Check(games.First().Id == "698", "ID de producto frente al ID de fila");
            Check(games.Any(g => g.PublishedPrice == null), "Precio ausente distinto de 0 EUR");
        }

        using (var client = new AllKeyShopClient(new CaptureHandler(folder, true)))
        {
            try
            {
                await client.WishlistAsync(url, CancellationToken.None);
                throw new Exception("Se aceptó una lista truncada.");
            }
            catch (InvalidDataException) { Console.WriteLine("OK Lista incompleta rechazada"); }
        }
    }

    private static async Task Live(string url)
    {
        using (var client = new AllKeyShopClient())
        {
            var games = await client.WishlistAsync(url, CancellationToken.None);
            Console.WriteLine($"{games.Count} juegos · {games.Count(g => g.Id != null)} IDs · {games.Count(g => g.PublishedPrice.HasValue)} precios publicados");
            int recent = 0, history = 0, failures = 0;
            foreach (var game in games.Where(g => g.Id != null).GroupBy(g => g.Id).Select(g => g.First()))
            {
                try
                {
                    var quote = await client.PricesAsync(game, CancellationToken.None);
                    if (quote.Current(new WatchList()) != null) recent++;
                    if (quote.Low(new WatchList(), false) != null) history++;
                }
                catch (Exception exception)
                {
                    failures++;
                    Console.WriteLine($"{game.Id} · {exception.GetType().Name} · {exception.GetBaseException().Message}");
                    if (failures >= 3) break;
                    if (exception is HttpRequestException && (exception.Message.Contains("403") || exception.Message.Contains("429"))) break;
                }

                await Task.Delay(150);
            }

            Console.WriteLine($"{recent} con precio de tarjeta · {history} con histórico · {failures} errores de consulta");
            Check(games.Count > 0 && recent > 0 && history > 0 && failures == 0, "Consulta real desde C#");
        }
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new Exception(label);
        Console.WriteLine("OK " + label);
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        private readonly string folder;
        private readonly bool truncate;

        internal CaptureHandler(string folder, bool truncate = false)
        {
            this.folder = folder;
            this.truncate = truncate;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var second = request.RequestUri.AbsolutePath.EndsWith("/page/2/");
            var html = File.ReadAllText(Path.Combine(folder, second ? "page2.html" : "list.html"));
            if (truncate) html = html.Replace("akswl-pagination-next", "removed-next");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(html) });
        }
    }
}
