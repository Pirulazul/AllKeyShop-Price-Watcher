using Playnite.SDK;
using System;
using System.Globalization;
using System.Linq;
using System.Windows.Data;

namespace AllKeyShopPriceWatcher
{
    internal static class Labels
    {
        internal static string T(string key) => ResourceProvider.GetString("LOCAKSWatcher" + key);

        internal static string Format(string key, params object[] args) =>
            string.Format(CultureInfo.CurrentCulture, T(key), args);

        // These values are also stored in 0.2.x settings, cached offers and alert identities.
        // Only their display labels change with the Playnite language.
        internal static string FilterLabel(string value)
        {
            switch (value)
            {
                case "Todas": return T("All");
                case "Europa": return T("Europe");
                case "España": return T("Spain");
                case "Global": return T("Worldwide");
                case "Global + Europa": return T("WorldEurope");
                case "Editor": return T("Publisher");
                case "Desconocida": return T("Unknown");
                case "Early Access": return T("EarlyAccess");
                case "Standard": return T("Standard");
                case "Bundle": return T("Bundle");
                case "Uncut": return T("Uncut");
                default: return value;
            }
        }
    }

    // Edition also accepts free text from AllKeyShop.
    internal sealed class EditionConverter : IValueConverter
    {
        private readonly string[] values;
        internal EditionConverter(string[] values) => this.values = values;

        public object Convert(object value, Type type, object parameter, CultureInfo culture) =>
            Labels.FilterLabel(value as string);

        public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) =>
            values.FirstOrDefault(id => Labels.FilterLabel(id) == (string)value) ?? value;
    }
}
