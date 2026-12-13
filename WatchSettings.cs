using static AllKeyShopPriceWatcher.Labels;
using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Playnite.SDK;

namespace AllKeyShopPriceWatcher
{
    public sealed class WatchList
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = T("NewList");
        public string Url { get; set; } = "";
        public bool Enabled { get; set; } = true;
        public bool IgnoreOwned { get; set; }
        public bool Notify { get; set; } = true;
        public decimal Margin { get; set; } = 10;
        public decimal AbsoluteMargin { get; set; }
        public int Interval { get; set; }
        public string Platform { get; set; } = "Todas";
        public string Region { get; set; } = "Todas";
        public string Edition { get; set; } = "Todas";
        public bool IncludeGifts { get; set; } = true;
        public bool AnnualLow { get; set; }
        public SellerScope Sellers { get; set; }
    }

    public sealed class NetworkOptions
    {
        public int GamesPerHour { get; set; } = 30;
        public int RequestDelaySeconds { get; set; } = 10;
        public int TimeoutSeconds { get; set; } = 25;
        public int ListCacheMinutes { get; set; } = 10;
        public int HistoryHours { get; set; } = 72;
        public int PauseMinutes { get; set; } = 30;
        public int MaxPauseMinutes { get; set; } = 480;
        public bool PrioritizeDrops { get; set; } = true;
        public bool ProgressivePause { get; set; } = true;

        internal bool IsValid() =>
            GamesPerHour >= 0 && RequestDelaySeconds >= 0 && RequestDelaySeconds <= 3600 &&
            TimeoutSeconds >= 1 && TimeoutSeconds <= 3600 &&
            ListCacheMinutes >= 0 && ListCacheMinutes <= 10080 &&
            HistoryHours >= 1 && HistoryHours <= 8760 &&
            PauseMinutes >= 1 && PauseMinutes <= 10080 &&
            MaxPauseMinutes >= PauseMinutes && MaxPauseMinutes <= 10080;
    }

    public sealed class Preferences
    {
        public NetworkOptions Network { get; set; } = new NetworkOptions();
        public int UpdateMode { get; set; } = 1;
        public bool Startup { get; set; } = true;
        public bool UseGeneralInterval { get; set; } = true;
        public bool Notify { get; set; } = true;
        public int Interval { get; set; } = 60;
        public ObservableCollection<WatchList> Lists { get; set; } = new ObservableCollection<WatchList>();
        [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
        public ObservableCollection<ColumnPreference> Columns { get; set; } = WatchView.NormalizeColumns(null);
    }

    internal sealed class WatchSettings : ISettings
    {
        private readonly PriceWatcher plugin;
        internal Preferences Current { get; private set; }
        internal Preferences Draft { get; private set; }
        internal SettingsView View { get; set; }

        internal WatchSettings(PriceWatcher plugin, Preferences saved)
        {
            this.plugin = plugin;
            Current = saved ?? new Preferences();
            if (Current.Network?.IsValid() != true) Current.Network = new NetworkOptions();
            Current.Columns = WatchView.NormalizeColumns(Current.Columns);
        }

        public void BeginEdit()
        {
            Draft = JsonConvert.DeserializeObject<Preferences>(JsonConvert.SerializeObject(Current));
            View?.Bind();
        }

        public void CancelEdit() => Draft = null;

        public void EndEdit()
        {
            if (Draft == null) return;
            foreach (var list in Draft.Lists)
            {
                list.Name = list.Name.Trim();
                list.Url = AllKeyShopClient.NormalizeList(list.Url);
            }

            plugin.PersistPreferences(Draft);
            Current = Draft;
            Draft = null;
            plugin.PreferencesChanged();
        }

        public bool VerifySettings(out List<string> errors)
        {
            errors = new List<string>();
            if (Draft == null) return true;
            if (View != null && !View.Commit()) errors.Add(T("CheckNumbers"));
            if (!Draft.Network.IsValid()) errors.Add(T("BadNetwork"));
            if (!Draft.Columns.Any(column => column.Visible)) errors.Add(T("OneColumn"));
            if (Draft.Interval < 15 || Draft.Interval > 1440)
                errors.Add(T("BadInterval"));

            foreach (var list in Draft.Lists)
            {
                if (string.IsNullOrWhiteSpace(list.Name) || AllKeyShopClient.NormalizeList(list.Url) == null)
                    errors.Add(T("BadList"));
                if (list.Margin < 0 || list.Margin > 1000 || list.AbsoluteMargin < 0 || list.AbsoluteMargin > 1000)
                    errors.Add(T("BadMargin"));
                if (list.Interval != 0 && (list.Interval < 15 || list.Interval > 1440))
                    errors.Add(T("BadMinutes"));
            }

            return !errors.Any();
        }
    }

    public sealed class ColumnPreference
    {
        public string Id { get; set; }
        public bool Visible { get; set; }
        [JsonIgnore]
        public string Label => WatchView.ColumnLabel(Id);
    }
}
