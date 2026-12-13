using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace AllKeyShopPriceWatcher
{
    internal sealed class ListSnapshot
    {
        public string Url { get; set; }
        public DateTime Fetched { get; set; }
        public bool AnnualTracking { get; set; }
        public List<WishlistGame> Games { get; set; }
    }

    internal sealed class WatchState
    {
        public Dictionary<Guid, ListSnapshot> Lists { get; set; } = new Dictionary<Guid, ListSnapshot>();
        public Dictionary<string, GamePrices> Prices { get; set; } = new Dictionary<string, GamePrices>();
        public Dictionary<Guid, Dictionary<string, decimal>> Alerts { get; set; } =
            new Dictionary<Guid, Dictionary<string, decimal>>();

        internal static WatchState Load(string path)
        {
            if (!File.Exists(path)) return new WatchState();
            var state = JsonConvert.DeserializeObject<WatchState>(File.ReadAllText(path)) ?? new WatchState();
            if (state.PriceFormat != 2 && state.PriceFormat != 3) state.Prices.Clear();
            return state;
        }

        // Shared by automatic, startup and manual refreshes, including across restarts.
        public List<DateTime> DetailRequests { get; set; } = new List<DateTime>();
        public DateTime NextRotation { get; set; }
        public DateTime RetryAfter { get; set; }
        public int FailedRuns { get; set; }

        internal List<WishlistGame> HistoryQueue(IEnumerable<WishlistGame> games, DateTime now, bool background)
        {
            var ordered = games.Where(g => g.Id != null).GroupBy(g => g.Id).Select(g => g.First())
                .OrderBy(g => Prices.TryGetValue(g.Id, out var cached) ? cached.Checked : DateTime.MinValue)
                .ToList();
            var missing = ordered.Where(g => !Prices.TryGetValue(g.Id, out var cached) || cached.NeedsAnnual(now)).ToList();
            if (!background || missing.Count > 0 || NextRotation > now) return missing;
            return ordered.Where(g => Prices[g.Id].Checked <= now.AddHours(-1)).Take(5).ToList();
        }

        internal bool HasCapacity(DateTime now, NetworkOptions network) =>
            RetryAfter <= now && (network.GamesPerHour == 0 ||
                DetailRequests.Count(t => t > now.AddHours(-1)) < network.GamesPerHour);

        internal bool ReserveDetail(DateTime now, NetworkOptions network)
        {
            DetailRequests.RemoveAll(t => t <= now.AddHours(-1));
            if (!HasCapacity(now, network)) return false;
            DetailRequests.Add(now);
            return true;
        }

        internal void Pause(DateTime now, DateTime? serverDeadline, NetworkOptions network)
        {
            FailedRuns = Math.Min(15, FailedRuns + 1);
            var factor = network.ProgressivePause ? 1 << (FailedRuns - 1) : 1;
            RetryAfter = now.AddMinutes(Math.Min(network.MaxPauseMinutes, network.PauseMinutes * factor));
            if (serverDeadline > RetryAfter) RetryAfter = serverDeadline.Value;
        }

        public int PriceFormat { get; set; }

        internal void Save(string path)
        {
            PriceFormat = 3;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonConvert.SerializeObject(this));
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
    }

    internal static class OfferRules
    {
        internal static bool IsOffer(WatchList list, PricePoint current, PricePoint low) =>
            current != null && low != null &&
            (current.Amount <= low.Amount * (1 + list.Margin / 100) ||
             (list.AbsoluteMargin > 0 && current.Amount <= low.Amount + list.AbsoluteMargin));

        internal static string TitleKey(string title)
        {
            var result = new StringBuilder();
            foreach (var character in (title ?? "").Normalize(NormalizationForm.FormD))
            {
                if (char.IsLetterOrDigit(character)) result.Append(char.ToUpperInvariant(character));
            }

            return result.ToString();
        }

        internal static string AlertKey(WishlistGame game) => game.Id + ":list-year";

        internal static string PriceIdentity(string key, decimal amount) =>
            key.Split(':')[0] + ":" + amount.ToString("G29", CultureInfo.InvariantCulture);
    }
}
