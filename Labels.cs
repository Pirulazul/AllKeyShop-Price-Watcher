using Playnite.SDK;
using System.Globalization;

namespace AllKeyShopPriceWatcher
{
    internal static class Labels
    {
        internal static string T(string key) => ResourceProvider.GetString("LOCAKSWatcher" + key);

        internal static string Format(string key, params object[] args) =>
            string.Format(CultureInfo.CurrentCulture, T(key), args);
    }
}
