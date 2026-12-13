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
        public string Name { get; set; } = "Nueva lista";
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

    public sealed class Preferences
    {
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
            if (View != null && !View.Commit()) errors.Add("Revisa los valores numéricos de la configuración.");
            if (!Draft.Columns.Any(column => column.Visible)) errors.Add("Muestra al menos una columna del panel.");
            if (Draft.Interval < 15 || Draft.Interval > 1440)
                errors.Add("El intervalo general debe estar entre 15 y 1440 minutos.");

            foreach (var list in Draft.Lists)
            {
                if (string.IsNullOrWhiteSpace(list.Name) || AllKeyShopClient.NormalizeList(list.Url) == null)
                    errors.Add("Cada lista requiere un nombre y una URL pública de www.allkeyshop.com/blog/list/.");
                if (list.Margin < 0 || list.Margin > 1000 || list.AbsoluteMargin < 0 || list.AbsoluteMargin > 1000)
                    errors.Add("Los márgenes deben estar entre 0 y 1000.");
                if (list.Interval != 0 && (list.Interval < 15 || list.Interval > 1440))
                    errors.Add("El intervalo de cada lista debe ser 0 o estar entre 15 y 1440 minutos.");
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
