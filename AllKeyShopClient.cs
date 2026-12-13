using AngleSharp.Parser.Html;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AllKeyShopPriceWatcher
{
    public sealed class WishlistGame
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Url { get; set; }
        public decimal? PublishedPrice { get; set; }
    }

    public sealed class PricePoint
    {
        [Newtonsoft.Json.JsonIgnore]
        public string Description => string.Join(" · ", Labels.FilterLabel(Platform), Labels.FilterLabel(Region),
            Labels.FilterLabel(Edition)) + (Gift ? " · " + Labels.T("Gift") : "");
        public string Platform { get; set; }
        public string Region { get; set; }
        public string Edition { get; set; }
        public bool Official { get; set; }
        public bool Account { get; set; }
        public bool Gift { get; set; }
        public decimal Amount { get; set; }
        public DateTime Date { get; set; }
        public string Merchant { get; set; }
    }

    public enum SellerScope { All, Official, Resellers }

    public sealed partial class AllKeyShopClient : IDisposable
    {
        private static readonly Regex ListPath = new Regex(@"^/blog/list/([\w-]+)/([0-9]+)/?$", RegexOptions.IgnoreCase);
        private readonly HttpClient http;
        private readonly bool pace;
        private DateTime lastResponse;
        internal NetworkOptions Network { get; set; } = new NetworkOptions();
        internal TimeSpan? RetryAfter { get; private set; }
        internal bool Restricted { get; private set; }

        public AllKeyShopClient(HttpMessageHandler handler = null)
        {
            pace = handler == null;
            http = new HttpClient(handler ?? new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            })
            {
                Timeout = System.Threading.Timeout.InfiniteTimeSpan,
                MaxResponseContentBufferSize = 32 * 1024 * 1024
            };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Playnite-AllKeyShop-Price-Watcher/0.2.4");
        }

        public static string NormalizeList(string value)
        {
            if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var address) || !IsSite(address))
                return null;

            var match = ListPath.Match(address.AbsolutePath);
            return match.Success ? "https://www.allkeyshop.com/blog/list/" +
                match.Groups[1].Value + "/" + match.Groups[2].Value + "/" : null;
        }

        private static bool IsSite(Uri uri) => uri.Scheme == "https" && uri.IsDefaultPort &&
            uri.UserInfo.Length == 0 && uri.Host.Equals("www.allkeyshop.com", StringComparison.OrdinalIgnoreCase);

        public async Task<List<WishlistGame>> WishlistAsync(string url, CancellationToken token)
        {
            var canonical = NormalizeList(url) ?? throw new ArgumentException("URL de lista inválida.");
            var games = new Dictionary<string, WishlistGame>();
            int? total = null;
            var page = new Uri(canonical);
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (visited.Count < 100 && visited.Add(page.AbsoluteUri))
            {
                var document = new HtmlParser().Parse(await DownloadAsync(page, token).ConfigureAwait(false));
                var list = document.QuerySelector(".akswl-page");
                if (list == null) throw new InvalidDataException("La lista no es pública o AllKeyShop cambió su formato.");

                var countText = list.QuerySelector("[data-akswl-count]")?.TextContent ?? "";
                var count = Regex.Match(countText, @"^\s*([0-9]+)");
                if (!count.Success || !int.TryParse(count.Groups[1].Value, out var expected) ||
                    (total.HasValue && total.Value != expected))
                    throw new InvalidDataException("No se pudo verificar el tamaño de la lista.");
                total = expected;

                foreach (var row in list.QuerySelectorAll(".akswl-list article.akswl-row"))
                {
                    var title = row.QuerySelector("a.akswl-row__title");
                    var link = title?.GetAttribute("href");
                    var id = row.QuerySelector("[data-metacritic][data-product-id]")?.GetAttribute("data-product-id");
                    if (string.IsNullOrEmpty(id))
                    {
                        var image = row.QuerySelector(".akswl-row__capsule img")?.GetAttribute("src") ?? "";
                        var match = Regex.Match(image, @"^https://cdn\.allkeyshop\.com/images/catalog/([0-9]{3})/([0-9]{3})/([0-9]{3})/catalog\.");
                        if (match.Success) id = string.Concat(match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Value);
                    }

                    if (string.IsNullOrWhiteSpace(link) || !Uri.TryCreate(page, link, out var gameUrl) ||
                        !IsSite(gameUrl) || string.IsNullOrWhiteSpace(title.TextContent))
                        throw new InvalidDataException("Una ficha de la lista tiene un formato inesperado.");

                    if (int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var numericId) && numericId > 0)
                        id = numericId.ToString(CultureInfo.InvariantCulture);
                    else
                        id = null;

                    var published = row.QuerySelector(".game-best-price")?.TextContent ?? "";
                    games.Add(row.GetAttribute("data-game-id") ?? gameUrl.AbsoluteUri, new WishlistGame
                    {
                        Id = id,
                        Name = title.TextContent.Trim(),
                        Url = gameUrl.AbsoluteUri,
                        PublishedPrice = published.Contains("€") ? ParseAmount(row.GetAttribute("data-price")) : null
                    });
                }

                var next = list.QuerySelector(".akswl-pagination-next")?.GetAttribute("href");
                if (next == null)
                {
                    if (games.Count != total) throw new InvalidDataException("AllKeyShop devolvió una lista incompleta.");
                    return games.Values.ToList();
                }

                if (!Uri.TryCreate(page, next, out page) || !IsSite(page) ||
                    !Regex.IsMatch(page.GetLeftPart(UriPartial.Path), "^" + Regex.Escape(canonical) + @"page/[0-9]+/$", RegexOptions.IgnoreCase))
                    throw new InvalidDataException("Paginación inesperada en la lista.");
            }

            throw new InvalidDataException("La paginación no terminó correctamente.");
        }

        public async Task<GamePrices> PricesAsync(WishlistGame game, CancellationToken token, GamePrices reuseHistory = null)
        {
            var id = game.Id;
            if (!Uri.TryCreate(game.Url, UriKind.Absolute, out var page) || !IsSite(page))
                throw new InvalidDataException("URL de ficha inválida.");
            if (!Regex.IsMatch(id ?? "", @"^[1-9][0-9]*$")) throw new ArgumentException("Identificador de juego inválido.");
            var uri = new Uri("https://www.allkeyshop.com/api/price_history_api.php?normalised_name=" +
                id + "&currency=EUR&database=allkeyshop.com&v2=1");
            var html = await DownloadAsync(page, token).ConfigureAwait(false);
            var json = reuseHistory == null ? await DownloadAsync(uri, token).ConfigureAwait(false) : null;
            var prices = ParsePrices(html, id, json, DateTime.UtcNow, reuseHistory);
            prices.HasBaseline = true;
            prices.PublishedAtFetch = game.PublishedPrice;
            return prices;
        }

        private static string TokenText(JToken token) => (token as JValue)?.ToString(CultureInfo.InvariantCulture);

        private static decimal? ParseAmount(string value) =>
            decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var price) &&
            price >= 0 && price <= 100000 ? price : (decimal?)null;

        private static DateTime? ParseDate(JToken value) => DateTime.TryParseExact(TokenText(value),
            "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date) ? date : (DateTime?)null;

        private async Task<string> DownloadAsync(Uri uri, CancellationToken token)
        {
            // The watcher issues requests sequentially, including pagination.
            var wait = lastResponse.AddSeconds(Network.RequestDelaySeconds) - DateTime.UtcNow;
            if (pace && wait > TimeSpan.Zero) await Task.Delay(wait, token).ConfigureAwait(false);
            RetryAfter = null;
            Restricted = false;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(Network.TimeoutSeconds));
            using (var response = await http.GetAsync(uri, timeout.Token).ConfigureAwait(false))
            {
                lastResponse = DateTime.UtcNow;
                Restricted = (int)response.StatusCode == 429 || (int)response.StatusCode == 403;
                if (!response.IsSuccessStatusCode)
                {
                    var retry = response.Headers.RetryAfter;
                    RetryAfter = retry?.Delta ?? (retry?.Date?.UtcDateTime - DateTime.UtcNow);
                }
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
        }

        public void Dispose() => http.Dispose();
    }
}
