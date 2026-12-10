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
            if (args.Length == 2 && args[0] == "--package")
            {
                Integration.Run(args[1]);
                return 0;
            }
            if (args.Length == 1 && args[0] == "--integration") Integration.Run();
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

    private static async Task Offline(string folder, string url)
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

        var ui = new SettingsView(() => new Preferences());
        ui.Bind();
        Check(ui.Content is ScrollViewer, "Construcción WPF de ajustes");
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
        Check(columns.SequenceEqual(new[] { "Nombre del juego", "Precio oficial", "Precio en descuento",
            "Mínimo histórico", "Descuento", "Tienda", "Última observación", "Fecha del mínimo", "Estado" }),
            "Orden de columnas");
        layout.Move(6, 0);
        layout.Single(c => c.Id == "low").Visible = false;
        layout.Single(c => c.Id == "list").Visible = true;
        watcher.Update(new List<WatchList> { list }, new List<WatchRow>(), "Prueba", false, layout);
        Check(columns.First() == "Última observación" && columns.Contains("Lista") && !columns.Contains("Mínimo histórico"),
            "Orden y visibilidad personalizados");
        var quote = new GamePrices
        {
            OfficialCurrent = new PricePoint { Amount = 50 },
            ResellerCurrent = new PricePoint { Amount = 30 },
            ResellerLow = new PricePoint { Amount = 20 }
        };
        var snapshot = new ListSnapshot { Fetched = DateTime.UtcNow };
        var item = new WishlistGame { Id = "698", Name = "Demo" };
        var owned = new HashSet<string>();
        var discount = new WatchRow(list, snapshot, item, quote, owned, 60, false);
        Check(discount.SavingsRate == 0.40m && discount.Discount == "40 %",
            "Ahorro del 40 % al bajar de 50 € a 30 €");
        quote.ResellerCurrent.Amount = 50;
        Check(new WatchRow(list, snapshot, item, quote, owned, 60, false).SavingsRate == 0m,
            "Sin ahorro cuando ambos precios coinciden");
        quote.OfficialCurrent = null;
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

        using (var client = new AllKeyShopClient(new CaptureHandler(folder)))
        {
            var games = await client.WishlistAsync(url, CancellationToken.None);
            Check(games.Count == 52 && games.All(g => g.Id != null), "Paginación 50 + 2 e identificadores");
            Check(games.First().Id == "698", "ID de producto frente al ID de fila");
            Check(games.Any(g => g.PublishedPrice == null), "Precio ausente distinto de 0 EUR");
            var prices = AllKeyShopClient.ParsePrices(File.ReadAllText(Path.Combine(folder, "698.json")),
                new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc));
            Check(prices.OfficialLow?.Amount == 3.99m && prices.ResellerLow?.Amount == 0.14m, "Mínimos por vendedor");
            Check(prices.OfficialCurrent != null && prices.ResellerCurrent != null, "Precios recientes de ambas categorías");
            var expired = AllKeyShopClient.ParsePrices(File.ReadAllText(Path.Combine(folder, "698.json")),
                new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            Check(expired.Current(SellerScope.All) == null && expired.Low(SellerScope.All) != null, "Caducidad del precio observado");
            var empty = AllKeyShopClient.ParsePrices(File.ReadAllText(Path.Combine(folder, "140268.json")), DateTime.UtcNow);
            Check(empty.Current(SellerScope.All) == null && empty.Low(SellerScope.All) == null, "Respuesta válida sin precios");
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
                    var quote = await client.PricesAsync(game.Id, CancellationToken.None);
                    if (quote.Current(SellerScope.All) != null) recent++;
                    if (quote.Low(SellerScope.All) != null) history++;
                }
                catch (Exception exception)
                {
                    failures++;
                    Console.WriteLine($"{game.Id} · {exception.GetType().Name} · {exception.Message}");
                    if (exception is HttpRequestException && (exception.Message.Contains("403") || exception.Message.Contains("429"))) break;
                }

                await Task.Delay(150);
            }

            Console.WriteLine($"{recent} con precio reciente · {history} con histórico · {failures} errores de consulta");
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
