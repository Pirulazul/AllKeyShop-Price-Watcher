using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AllKeyShopPriceWatcher
{
    public sealed class GamePrices
    {
        public DateTime Fetched { get; set; }
        public DateTime HistoryFetched { get; set; }
        // Older caches stored one annual minimum per variant.
        public List<PricePoint> Annual { get; set; } = new List<PricePoint>();
        public bool EmptyHistory { get; set; }
        internal DateTime Checked => HistoryFetched == default ? Fetched : HistoryFetched;

        // Keep one observed low per UTC day so the next price survives a rolling-window expiry.
        public List<PricePoint> DailyLows { get; set; } = new List<PricePoint>();

        internal void Observe(decimal? price, DateTime date)
        {
            if (!(price > 0)) return;
            DailyLows.RemoveAll(p => p.Date < date.Date.AddYears(-1));
            var today = DailyLows.FirstOrDefault(p => p.Date.Date == date.Date);
            if (today == null)
                DailyLows.Add(new PricePoint { Amount = price.Value, Date = date });
            else if (price.Value < today.Amount)
            {
                today.Amount = price.Value;
                today.Date = date;
            }
        }

        internal void MergeHistory(GamePrices history, DateTime now)
        {
            HistoryFetched = Fetched = now;
            EmptyHistory = history.EmptyHistory;
            Annual = Annual.Concat(history.Annual).Where(p => p.Date >= now.Date.AddYears(-1))
                .GroupBy(p => p.Date.Date).Select(day => day.OrderBy(p => p.Amount).First()).ToList();
        }

        internal PricePoint Minimum(DateTime now) => Checked == default ? null : Annual.Concat(DailyLows)
            .Where(p => p.Amount > 0 && p.Date >= now.Date.AddYears(-1) && p.Date <= now.AddMinutes(10))
            .OrderBy(p => p.Amount).ThenByDescending(p => p.Date).FirstOrDefault();

        internal bool NeedsAnnual(DateTime now) =>
            Checked == default || Checked.Date < now.Date.AddYears(-1) ||
            (!EmptyHistory && !Annual.Any(p => p.Amount > 0 && p.Date >= now.Date.AddYears(-1)));
    }

    public sealed partial class AllKeyShopClient
    {
        internal static GamePrices ParseAnnual(string json, DateTime now)
        {
            var root = JObject.Parse(json);
            if (!(root["history"] is JArray history))
                throw new InvalidDataException("Histórico incompleto.");
            var result = new GamePrices { Fetched = now, HistoryFetched = now, EmptyHistory = true };
            if (history.Count == 0) return result;
            if (!(root["regions"] is JObject regions))
                throw new InvalidDataException("Faltan regiones del histórico.");

            var since = now.Date.AddYears(-1);
            PricePoint best = null;
            foreach (var row in history.OfType<JObject>())
            {
                var date = ParseDate(row["end"]);
                var amount = ParseAmount(TokenText(row["min_discount_price"]));
                if (!date.HasValue || date < since || date > now.AddMinutes(10) || !(amount > 0)) continue;
                var region = TokenText(row["region"]);
                var label = region == null ? null : (string)regions[region]?["name"];
                if (string.IsNullOrWhiteSpace(label) || label.IndexOf("account", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                var price = decimal.Round(amount.Value, 2, MidpointRounding.AwayFromZero);
                if (price > 0 && (best == null || price < best.Amount || price == best.Amount && date > best.Date))
                    best = new PricePoint { Amount = price, Date = date.Value };
            }
            if (best != null) result.Annual.Add(best);
            result.EmptyHistory = best == null;
            return result;
        }
    }
}
