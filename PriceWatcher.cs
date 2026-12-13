using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Playnite.SDK;
using Playnite.SDK.Events;
using Playnite.SDK.Plugins;

namespace AllKeyShopPriceWatcher
{
    public sealed class PriceWatcher : GenericPlugin
    {
        private static readonly ILogger Log = LogManager.GetLogger();
        private static readonly TimeSpan CacheAge = TimeSpan.FromMinutes(15);
        private readonly WatchSettings settings;
        private readonly PluginUpdates updates;
        private readonly AllKeyShopClient client;
        private readonly CancellationTokenSource shutdown = new CancellationTokenSource();
        private readonly Dictionary<Guid, DateTime> due = new Dictionary<Guid, DateTime>();
        private readonly Dictionary<Guid, string> errors = new Dictionary<Guid, string>();
        private readonly HashSet<Guid> unavailableLists = new HashSet<Guid>();
        private readonly HashSet<string> unavailable = new HashSet<string>();
        private readonly DispatcherTimer timer;
        private readonly string statePath;
        private WatchState state;
        private WatchView view;
        private bool busy;
        private bool started;
        private string status;

        public override Guid Id { get; } = Guid.Parse("25a8fcb6-15ba-49bf-992b-306b129c1d57");

        public PriceWatcher(IPlayniteAPI api) : this(api, new AllKeyShopClient()) { }

        internal PriceWatcher(IPlayniteAPI api, AllKeyShopClient client) : base(api)
        {
            this.client = client;
            Properties = new GenericPluginProperties { HasSettings = true };
            statePath = Path.Combine(GetPluginUserDataPath(), "watch-state.json");
            Preferences preferences = null;
            try { preferences = LoadPluginSettings<Preferences>(); }
            catch (Exception exception)
            {
                Log.Warn(exception, "Could not read AllKeyShop settings.");
                status = "No se pudo leer la configuración guardada.";
            }
            settings = new WatchSettings(this, preferences);
            updates = new PluginUpdates(api, Id, () => settings.Current.UpdateMode, Open, shutdown.Token);
            try { state = WatchState.Load(statePath); }
            catch (Exception exception)
            {
                Log.Warn(exception, "Could not read AllKeyShop cache.");
                state = new WatchState();
                status = "No se pudo leer la caché local.";
            }

            timer = new DispatcherTimer(DispatcherPriority.Background, Application.Current.Dispatcher)
            {
                Interval = TimeSpan.FromSeconds(30)
            };
            timer.Tick += async (_, __) => await RefreshAsync(null, false);
        }

        public override ISettings GetSettings(bool firstRunSettings) => settings;

        public override UserControl GetSettingsView(bool firstRunSettings)
        {
            settings.View = new SettingsView(() => settings.Draft ?? settings.Current, updates);
            return settings.View;
        }

        internal void PersistPreferences(Preferences preferences) => SavePluginSettings(preferences);

        public override IEnumerable<SidebarItem> GetSidebarItems()
        {
            yield return new SidebarItem
            {
                Title = "AllKeyShop Price Watcher",
                Type = SiderbarItemType.View,
                Icon = new TextBlock { Text = "€", FontSize = 21, HorizontalAlignment = HorizontalAlignment.Center },
                Opened = () =>
                {
                    if (view == null) view = new WatchView(this);
                    Render();
                    return view;
                }
            };
        }

        public override void OnApplicationStarted(OnApplicationStartedEventArgs args)
        {
            Application.Current.Dispatcher.InvokeAsync(async () =>
            {
                if (shutdown.IsCancellationRequested) return;
                started = true;
                Schedule(settings.Current.Startup);
                timer.Start();
                _ = updates.Search(false);
                if (settings.Current.Startup) await RefreshAsync(null, false, atStartup: true);
            });
        }

        public override void OnApplicationStopped(OnApplicationStoppedEventArgs args)
        {
            timer.Stop();
            shutdown.Cancel();
            client.Dispose();
            updates.Dispose();
        }

        public override void OnLibraryUpdated(OnLibraryUpdatedEventArgs args) =>
            Application.Current.Dispatcher.InvokeAsync(Render);

        internal void PreferencesChanged()
        {
            updates.RefreshNotification();
            Schedule(true);
            Render();
            if (started && !busy) _ = RefreshAsync(null, false);
        }

        private void Schedule(bool immediate)
        {
            due.Clear();
            errors.Clear();
            foreach (var list in settings.Current.Lists)
                due[list.Id] = immediate ? DateTime.UtcNow : DateTime.UtcNow.AddMinutes(Interval(list, settings.Current));
        }

        private static int Interval(WatchList list, Preferences preferences) =>
            Math.Max(15, list.Interval == 0 ? preferences.Interval : list.Interval);

        private HashSet<string> OwnedTitles() => new HashSet<string>(
            PlayniteApi.Database.Games.Select(g => OfferRules.TitleKey(g.Name)).Where(s => s.Length > 0));

        internal async Task RefreshAsync(Guid? selected, bool manual, bool atStartup = false)
        {
            if (busy || shutdown.IsCancellationRequested) return;
            var preferences = settings.Current;
            var now = DateTime.UtcNow;
            var lists = preferences.Lists.Where(l => (!selected.HasValue || selected == l.Id) &&
                (manual ? selected.HasValue || l.Enabled : l.Enabled &&
                    (atStartup || ((l.Interval != 0 || preferences.UseGeneralInterval) &&
                        (!due.TryGetValue(l.Id, out var time) || time <= now)))))
                .ToList();
            if (lists.Count == 0) return;

            busy = true;
            status = "Actualizando…";
            Render();
            var token = shutdown.Token;
            var fetchedLists = new Dictionary<string, Task<List<WishlistGame>>>(StringComparer.OrdinalIgnoreCase);
            var fetchedPrices = new Dictionary<string, GamePrices>();
            var candidates = new List<Deal>();
            var oldAlerts = state.Alerts;
            var nextAlerts = oldAlerts.ToDictionary(p => p.Key, p => new Dictionary<string, decimal>(p.Value));
            var notified = new HashSet<string>(oldAlerts.Where(p => preferences.Notify &&
                preferences.Lists.Any(l => l.Id == p.Key && l.Enabled && l.Notify))
                .SelectMany(a => a.Value.Select(p => OfferRules.PriceIdentity(p.Key, p.Value))));
            bool throttled = false;
            int connectionFailures = 0;
            try
            {
                var owned = OwnedTitles();
                foreach (var list in lists)
                {
                    token.ThrowIfCancellationRequested();
                    if (preferences != settings.Current) break;
                    errors.Remove(list.Id);
                    var url = AllKeyShopClient.NormalizeList(list.Url);
                    try
                    {
                        if (url == null) throw new InvalidDataException("URL de lista inválida.");
                        if (!fetchedLists.TryGetValue(url, out var fetching))
                        {
                            fetching = client.WishlistAsync(url, token);
                            fetchedLists.Add(url, fetching);
                        }

                        var games = await fetching;
                        if (preferences != settings.Current) break;
                        unavailableLists.Remove(list.Id);
                        state.Lists[list.Id] = new ListSnapshot { Url = url, Games = games, Fetched = DateTime.UtcNow };
                        if (!nextAlerts.TryGetValue(list.Id, out var alerts))
                            nextAlerts[list.Id] = alerts = new Dictionary<string, decimal>();
                        var eligibleKeys = new HashSet<string>();
                        int failures = 0;
                        foreach (var game in games)
                        {
                            token.ThrowIfCancellationRequested();
                            if (preferences != settings.Current) break;
                            if (game.Id == null) { failures++; continue; }

                            var key = OfferRules.AlertKey(list, game);
                            var excluded = list.IgnoreOwned && owned.Contains(OfferRules.TitleKey(game.Name));
                            if (list.Enabled && list.Notify && preferences.Notify && !excluded) eligibleKeys.Add(key);
                            try
                            {
                                if (!fetchedPrices.TryGetValue(game.Id, out var prices))
                                {
                                    if (!throttled && (manual || unavailable.Contains(game.Id) ||
                                        !state.Prices.TryGetValue(game.Id, out prices) ||
                                        prices.Fetched.Date != DateTime.UtcNow.Date || DateTime.UtcNow - prices.Fetched >= CacheAge))
                                    {
                                        prices = await client.PricesAsync(game, token);
                                        connectionFailures = 0;
                                        state.Prices[game.Id] = prices;
                                        await Task.Delay(150, token);
                                    }
                                    fetchedPrices[game.Id] = prices;
                                }

                                if (prices == null)
                                {
                                    unavailable.Add(game.Id);
                                    failures++;
                                    continue;
                                }
                                unavailable.Remove(game.Id);
                                if (preferences == settings.Current && eligibleKeys.Contains(key))
                                    Evaluate(list, game, prices, alerts, candidates);
                            }
                            catch (Exception exception) when (!token.IsCancellationRequested)
                            {
                                failures++;
                                unavailable.Add(game.Id);
                                if (exception is HttpRequestException || exception is TaskCanceledException)
                                    connectionFailures++;
                                else connectionFailures = 0;
                                throttled |= IsThrottled(exception) || connectionFailures >= 3;
                                fetchedPrices[game.Id] = null;
                                Log.Warn(exception, "Could not refresh AllKeyShop product " + game.Id);
                            }
                        }

                        if (preferences == settings.Current)
                        {
                            foreach (var key in alerts.Keys.Where(k => !eligibleKeys.Contains(k)).ToList()) alerts.Remove(key);
                            if (failures > 0) errors[list.Id] = failures + " juegos con precios pendientes; se conserva la caché.";
                        }
                    }
                    catch (Exception exception) when (!token.IsCancellationRequested)
                    {
                        Log.Warn(exception, "Could not refresh AllKeyShop wishlist.");
                        errors[list.Id] = "Error al leer la lista. " + exception.Message;
                        unavailableLists.Add(list.Id);
                    }

                    if (preferences == settings.Current)
                        due[list.Id] = DateTime.UtcNow.AddMinutes(Interval(list, preferences));
                    Render();
                }

                if (preferences == settings.Current)
                {
                    var existingIds = new HashSet<Guid>(preferences.Lists.Select(l => l.Id));
                    foreach (var id in state.Lists.Keys.Where(id => !existingIds.Contains(id)).ToList()) state.Lists.Remove(id);
                    foreach (var id in nextAlerts.Keys.Where(id => !existingIds.Contains(id)).ToList()) nextAlerts.Remove(id);
                    state.Alerts = nextAlerts;
                    try { state.Save(statePath); }
                    catch
                    {
                        state.Alerts = oldAlerts;
                        throw;
                    }
                    foreach (var deal in candidates.OrderBy(d => d.Current.Amount).GroupBy(d => d.Game.Id)
                        .Select(group => group.First())
                        .Where(d => !notified.Contains(OfferRules.PriceIdentity(d.Key, d.Current.Amount))))
                    {
                        Notify(deal);
                    }
                    status = errors.Count == 0 ? "Actualización completada." : "Actualización con incidencias.";
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception exception)
            {
                Log.Error(exception, "AllKeyShop refresh failed.");
                status = "Error durante la actualización. Consulta el registro de Playnite.";
            }
            finally
            {
                busy = false;
                if (!token.IsCancellationRequested)
                {
                    if (preferences != settings.Current) status = "Configuración guardada. Actualización pendiente.";
                    Render();
                }
            }
        }

        private static bool IsThrottled(Exception exception) =>
            exception is HttpRequestException && (exception.Message.Contains("429") || exception.Message.Contains("403"));

        private static void Evaluate(WatchList list, WishlistGame game, GamePrices prices,
            Dictionary<string, decimal> alerts, List<Deal> candidates)
        {
            var current = prices.Current(list);
            var low = prices.Low(list, list.AnnualLow);
            if (current == null || low == null) return;
            var key = OfferRules.AlertKey(list, game);
            if (!OfferRules.IsOffer(list, current, low))
            {
                alerts.Remove(key);
                return;
            }

            if (alerts.TryGetValue(key, out var previous) && previous <= current.Amount) return;
            alerts[key] = current.Amount;
            candidates.Add(new Deal { Annual = list.AnnualLow, Key = key, Game = game, Current = current, Low = low });
        }

        private void Notify(Deal deal)
        {
            PlayniteApi.Notifications.Add(new NotificationMessage(
                Id + ":" + deal.Game.Id,
                $"AllKeyShop · {deal.Game.Name} a {deal.Current.Amount:0.00} € con tarjeta · mínimo {(deal.Annual ? "12 meses" : "serie")} {deal.Low.Amount:0.00} € · {deal.Current.Description} · histórico según filtros, comisiones sin verificar",
                NotificationType.Info, () => Open(deal.Game.Url)));
        }

        internal void Open(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception exception)
            {
                Log.Warn(exception, "Could not open AllKeyShop.");
                PlayniteApi.Dialogs.ShowMessage("No se pudo abrir el enlace.");
            }
        }

        private void Render()
        {
            if (view == null) return;
            var lists = settings.Current.Lists;
            var owned = OwnedTitles();
            var rows = new List<WatchRow>();
            foreach (var list in lists)
            {
                if (!state.Lists.TryGetValue(list.Id, out var snapshot) ||
                    !string.Equals(list.Url, snapshot.Url, StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var game in snapshot.Games)
                {
                    var prices = game.Id != null && state.Prices.TryGetValue(game.Id, out var cached) ? cached : null;
                    rows.Add(new WatchRow(list, snapshot, game, prices, owned, Interval(list, settings.Current),
                        unavailableLists.Contains(list.Id) ||
                        (game.Id != null && unavailable.Contains(game.Id))));
                }
            }

            var details = lists.Where(l => errors.ContainsKey(l.Id)).Select(l => l.Name + " · " + errors[l.Id]);
            var message = lists.Count == 0 ? "Añade una lista pública en la configuración del complemento." : status;
            view.Update(lists.ToList(), rows, string.Join("\n", new[] { message }.Concat(details).Where(s => !string.IsNullOrEmpty(s))),
                busy, settings.Current.Columns);
        }

        private sealed class Deal
        {
            public bool Annual { get; set; }
            public string Key { get; set; }
            public WishlistGame Game { get; set; }
            public PricePoint Current { get; set; }
            public PricePoint Low { get; set; }
        }
    }
}
