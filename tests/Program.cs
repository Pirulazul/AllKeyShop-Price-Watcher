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
        var now = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
        foreach (var path in Directory.GetFiles(folder, "*.json").Where(p => int.TryParse(Path.GetFileNameWithoutExtension(p), out _)))
        {
            var id = Path.GetFileNameWithoutExtension(path);
            var prices = AllKeyShopClient.ParseAnnual(File.ReadAllText(path), now);
            var year = prices.Minimum(now);
            Check(!prices.NeedsAnnual(now) && (year == null || year.Amount > 0 && year.Date >= now.Date.AddYears(-1)), "Serie " + id);
            if (id == "698") Check(year?.Amount == 3.05m, "Wolfenstein");
            if (id == "140268") Check(year == null, "Sin ofertas");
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
        Check(options.UpdateMode == 1, "Detección de versiones por defecto");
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
        Check(columns.SequenceEqual(new[] { "Nombre del juego", "Publicado en lista", "Mejor 1 año",
            "Sobre mínimo", "Última observación", "Fecha referencia", "Estado" }),
            "Orden de columnas");
        layout.Move(layout.ToList().FindIndex(c => c.Id == "observed"), 0);
        layout.Single(c => c.Id == "low-date").Visible = false;
        layout.Single(c => c.Id == "list").Visible = true;
        watcher.Update(new List<WatchList> { list }, new List<WatchRow>(), "Prueba", false, layout);
        Check(columns.First() == "Última observación" && columns.Contains("Lista") && !columns.Contains("Mejor histórico"),
            "Orden y visibilidad personalizados");
        var now = DateTime.UtcNow;
        var quote = new GamePrices { HistoryFetched = now };
        quote.Annual.Add(new PricePoint { Amount = 29, Date = now.AddDays(-12) });
        var snapshot = new ListSnapshot { Fetched = now };
        var item = new WishlistGame { Id = "698", Name = "Demo", PublishedPrice = 30 };
        var owned = new HashSet<string>();
        var annual = new WatchRow(list, snapshot, item, quote, owned, 60, false, now);
        Check(annual.Interesting && annual.CurrentAmount == 30 && annual.AnnualAmount == 29 &&
            annual.Difference == 1m / 29m, "Precio de lista frente al mínimo anual");
        item.PublishedPrice = null;
        Check(!new WatchRow(list, snapshot, item, quote, owned, 60, false, now).Interesting, "Sin precio no hay oferta");
        Check(quote.Minimum(now.AddYears(1)) == null && quote.NeedsAnnual(now.AddYears(1)), "Caduca el mínimo anual");
        var empty = AllKeyShopClient.ParseAnnual("{\"history\":[]}", now);
        Check(!empty.NeedsAnnual(now) && empty.Minimum(now) == null, "Un histórico vacío no genera reintentos inmediatos");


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
            Check(games.Count > 0, "Consulta real de la lista desde C#");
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
