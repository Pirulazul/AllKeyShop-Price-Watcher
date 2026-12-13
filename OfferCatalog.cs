using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace AllKeyShopPriceWatcher
{
    // One cached catalogue per game. List preferences are applied only when reading it.
    public sealed class GamePrices
    {
        public DateTime Fetched { get; set; }
        public DateTime HistoryFetched { get; set; }
        public decimal? PublishedAtFetch { get; set; }
        public bool HasBaseline { get; set; }

        internal bool Changed(WishlistGame game) => HasBaseline && PublishedAtFetch != game.PublishedPrice;
        internal bool NeedsHistory(DateTime now, int historyHours = 72) =>
            (HistoryFetched == default ? Fetched : HistoryFetched) <= now.AddHours(-historyHours) ||
            Annual.Any(p => p.Date < now.Date.AddYears(-1));

        public List<PricePoint> Offers { get; set; } = new List<PricePoint>();
        public List<PricePoint> Lows { get; set; } = new List<PricePoint>();
        public List<PricePoint> Annual { get; set; } = new List<PricePoint>();

        internal PricePoint Current(WatchList list, bool officialOnly = false) =>
            Pick(Offers, list, officialOnly);

        internal PricePoint Low(WatchList list, bool annual) =>
            Pick(annual ? Annual : Lows, list, false);

        private static PricePoint Pick(IEnumerable<PricePoint> points, WatchList list, bool officialOnly)
        {
            return points.Where(p =>
                (officialOnly ? p.Official : list.Sellers == SellerScope.All ||
                    p.Official == (list.Sellers == SellerScope.Official)) &&
                (list.IncludeGifts || !p.Gift) &&
                Matches(list.Platform, p.Platform) &&
                Matches(list.Edition, p.Edition) &&
                (list.Region == "Global + Europa" ? p.Region == "Global" || p.Region == "Europa" :
                    Matches(list.Region, p.Region)))
                .OrderBy(p => p.Amount).ThenByDescending(p => p.Date).FirstOrDefault();
        }

        private static bool Matches(string filter, string value) =>
            string.IsNullOrWhiteSpace(filter) || filter == "Todas" ||
            string.Equals(filter.Trim(), value, StringComparison.OrdinalIgnoreCase);
    }

    public sealed partial class AllKeyShopClient
    {
        private static string PlatformName(string platform, string label)
        {
            switch (platform)
            {
                case "steam": return "Steam";
                case "gog": return "GOG";
                case "epic-store": return "Epic Games";
                case "xbox-play-anywhere": return "Xbox/PC";
                case "xbox": return "Xbox";
                case "microsoft-windows": return "Windows";
                case "ubisoft-connect": return "Ubisoft Connect";
                case "game-code": return "Editor";
            }
            if (!string.IsNullOrEmpty(platform)) return platform;
            var name = label.TrimStart('\uFEFF', ' ').ToUpperInvariant();
            if (name.StartsWith("STEAM")) return "Steam";
            if (name.StartsWith("GOG")) return "GOG";
            if (name.StartsWith("EPIC")) return "Epic Games";
            if (name.StartsWith("XBOX/PC")) return "Xbox/PC";
            if (name.StartsWith("XBOX")) return "Xbox";
            if (name.StartsWith("WINDOWS")) return "Windows";
            if (name.StartsWith("UBISOFT")) return "Ubisoft Connect";
            if (name.StartsWith("PUBLISHER")) return "Editor";
            return "Desconocida";
        }

        private static string Territory(string label)
        {
            var name = label.ToUpperInvariant().Trim('\uFEFF', ' ');
            if (Regex.IsMatch(name, @"\b(EU|EUROPE)\b")) return "Europa";
            if (Regex.IsMatch(name, @"\b(GLOBAL|WORLDWIDE)\b") || name == "STEAM" || name == "STEAM GIFT")
                return "Global";
            if (Regex.IsMatch(name, @"\bROW\b")) return "ROW";
            if (Regex.IsMatch(name, @"\b(SPAIN|ES)\b")) return "España";
            return label;
        }

        private static string EditionName(string label) =>
            Regex.Replace(label ?? "", @"\s+Edition$", "", RegexOptions.IgnoreCase).Trim();

        private static JObject Entry(JToken dictionary, string id) =>
            id == null ? null : (dictionary as JObject)?[id] as JObject;

        private static JObject ReadPage(string html, string id)
        {
            if (!Regex.IsMatch(html, @"\bproductId\s*=\s*" + Regex.Escape(id) + @"\b") &&
                !html.Contains("\"sku\":\"" + id + "\""))
                throw new InvalidDataException("La ficha no corresponde al producto.");
            var match = Regex.Match(html, @"(?m)^\s*var\s+gamePageTrans\s*=\s*(\{[^\r\n]*\});\s*$");
            if (!match.Success) throw new InvalidDataException("Ficha sin catálogo de ofertas.");
            return JObject.Parse(match.Groups[1].Value);
        }

        internal static GamePrices ParsePrices(string html, string id, string json, DateTime now, GamePrices previous = null)
        {
            var page = ReadPage(html, id);
            if (!(page["prices"] is JArray offers))
                throw new InvalidDataException("Formato de ofertas desconocido.");

            // Some pre-release offers carry 0.02 in JSON but render as --€.
            var missing = new HashSet<string>(Regex.Matches(html,
                @"/redirection/offer/eur/(\d+)\?[^<]*<span[^>]*>\s*--\s*€</span>")
                .Cast<Match>().Select(m => m.Groups[1].Value));
            var result = new GamePrices { Fetched = now };
            var regions = new Dictionary<string, PricePoint>();
            foreach (var offer in offers.OfType<JObject>())
            {
                var regionId = TokenText(offer["region"]);
                var label = (string)Entry(page["regions"], regionId)?["filter_name"];
                var edition = (string)Entry(page["editions"], TokenText(offer["edition"]))?["name"];
                if (string.IsNullOrWhiteSpace(label) || string.IsNullOrWhiteSpace(edition)) continue;
                var point = new PricePoint
                {
                    Platform = PlatformName((string)offer["activationPlatform"], label),
                    Region = Territory(label), Edition = EditionName(edition),
                    Gift = label.IndexOf("gift", StringComparison.OrdinalIgnoreCase) >= 0,
                    Account = offer["account"]?.Type != JTokenType.Boolean || (bool)offer["account"] ||
                        label.IndexOf("account", StringComparison.OrdinalIgnoreCase) >= 0,
                    Merchant = (string)offer["merchantName"], Date = now
                };
                if (offer["account"]?.Type == JTokenType.Boolean) regions[regionId] = point;
                var amount = ParseAmount(TokenText(offer["priceCard"]));
                var offerId = TokenText(offer["id"]);
                if (point.Account || offerId == null || missing.Contains(offerId) ||
                    TokenText(offer["dispo"]) != "1" || (bool?)offer["allowCard"] != true ||
                    !(amount > 0) || string.IsNullOrWhiteSpace(point.Merchant) ||
                    offer["isOfficial"]?.Type != JTokenType.Boolean) continue;
                point.Amount = decimal.Round(amount.Value, 2, MidpointRounding.AwayFromZero);
                point.Official = (bool)offer["isOfficial"];
                result.Offers.Add(point);
            }

            if (previous != null)
            {
                result.HistoryFetched = previous.HistoryFetched == default ? previous.Fetched : previous.HistoryFetched;
                result.Lows = previous.Lows;
                result.Annual = previous.Annual;
                return result;
            }
            result.HistoryFetched = now;
            var root = JObject.Parse(json);
            var official = (string)root["officialMerchants"];
            if (!(root["history"] is JArray history) || official == null ||
                !Regex.IsMatch(official, @"^(?:[0-9]+(?:,[0-9]+)*)?$"))
                throw new InvalidDataException("Histórico incompleto.");
            if (history.Count == 0) return result;
            if (!(root["merchants"] is JObject merchants) || !(root["regions"] is JObject) ||
                !(root["editions"] is JObject)) throw new InvalidDataException("Faltan datos del histórico.");

            var officialIds = new HashSet<string>(official.Split(','));
            var lows = new Dictionary<string, PricePoint>();
            var annual = new Dictionary<string, PricePoint>();
            var since = now.Date.AddYears(-1);
            foreach (var row in history.OfType<JObject>())
            {
                var date = ParseDate(row["end"]);
                var price = ParseAmount(TokenText(row["min_discount_price"]));
                if (!date.HasValue || date > now.AddMinutes(10) || !(price > 0)) continue;
                var regionId = TokenText(row["region"]);
                var editionId = TokenText(row["edition"]);
                var seller = TokenText(row["merchant_id"]);
                var label = (string)Entry(root["regions"], regionId)?["name"];
                var edition = (string)Entry(root["editions"], editionId)?["name"];
                var merchant = (string)Entry(merchants, seller)?["name"];
                if (string.IsNullOrWhiteSpace(label) || string.IsNullOrWhiteSpace(edition) ||
                    string.IsNullOrWhiteSpace(merchant) || label.IndexOf("account", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                regions.TryGetValue(regionId, out var metadata);
                if (metadata?.Account == true) continue;
                var isOfficial = officialIds.Contains(seller);
                var key = regionId + ":" + editionId + ":" + isOfficial;
                var amount = decimal.Round(price.Value, 2, MidpointRounding.AwayFromZero);
                if (!Improves(lows, key, amount, date.Value) &&
                    (date < since || !Improves(annual, key, amount, date.Value))) continue;
                var point = new PricePoint
                {
                    Amount = amount, Date = date.Value, Merchant = merchant, Official = isOfficial,
                    Platform = metadata?.Platform ?? PlatformName(null, label),
                    Region = metadata?.Region ?? Territory(label),
                    Gift = metadata?.Gift == true || label.IndexOf("gift", StringComparison.OrdinalIgnoreCase) >= 0,
                    Edition = EditionName((string)Entry(page["editions"], editionId)?["name"] ?? edition)
                };
                if (Improves(lows, key, amount, date.Value)) lows[key] = point;
                if (date >= since && Improves(annual, key, amount, date.Value)) annual[key] = point;
            }
            result.Lows.AddRange(lows.Values);
            result.Annual.AddRange(annual.Values);
            return result;
        }

        private static bool Improves(Dictionary<string, PricePoint> points, string key, decimal amount, DateTime date) =>
            !points.TryGetValue(key, out var old) || amount < old.Amount || amount == old.Amount && date > old.Date;
    }
}
