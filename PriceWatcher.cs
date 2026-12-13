using static AllKeyShopPriceWatcher.Labels;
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
        private readonly Func<DateTime> utcNow;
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

        internal PriceWatcher(IPlayniteAPI api, AllKeyShopClient client, Func<DateTime> clock = null) : base(api)
        {
            this.client = client;
            utcNow = clock ?? (() => DateTime.UtcNow);
            Properties = new GenericPluginProperties { HasSettings = true };
            statePath = Path.Combine(GetPluginUserDataPath(), "watch-state.json");
            Preferences preferences = null;
            try { preferences = LoadPluginSettings<Preferences>(); }
            catch (Exception exception)
            {
                Log.Warn(exception, "Could not read AllKeyShop settings.");
                status = T("SettingsError");
            }
            settings = new WatchSettings(this, preferences);
            updates = new PluginUpdates(api, Id, () => settings.Current.UpdateMode, Open, shutdown.Token);
            try { state = WatchState.Load(statePath); }
            catch (Exception exception)
            {
                Log.Warn(exception, "Could not read AllKeyShop cache.");
                state = new WatchState();
                status = T("CacheError");
            }

            timer = new DispatcherTimer(DispatcherPriority.Background, Application.Current.Dispatcher)
            {
                Interval = TimeSpan.FromSeconds(30)
            };
            timer.Tick += async (_, __) =>
            {
                await RefreshAsync(null, false);
                await RefreshAsync(null, false, historyOnly: true);
            };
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
                due[list.Id] = immediate ? utcNow() : utcNow().AddMinutes(Interval(list, settings.Current));
        }

        private static int Interval(WatchList list, Preferences preferences) =>
            Math.Max(15, list.Interval == 0 ? preferences.Interval : list.Interval);

        private HashSet<string> OwnedTitles() => new HashSet<string>(
            PlayniteApi.Database.Games.Select(g => OfferRules.TitleKey(g.Name)).Where(s => s.Length > 0));

        internal async Task RefreshAsync(Guid? selected, bool manual, bool atStartup = false, bool historyOnly = false)
        {
            if (busy || shutdown.IsCancellationRequested) return;
            var preferences = settings.Current;
            var now = utcNow();
            var lists = preferences.Lists.Where(l => (!selected.HasValue || selected == l.Id) &&
                (historyOnly ? l.Enabled && !unavailableLists.Contains(l.Id) &&
                    state.Lists.TryGetValue(l.Id, out var saved) && saved.AnnualTracking && saved.Url == l.Url :
                 manual ? selected.HasValue || l.Enabled : l.Enabled &&
                    (atStartup || ((l.Interval != 0 || preferences.UseGeneralInterval) &&
                        (!due.TryGetValue(l.Id, out var time) || time <= now)))))
                .ToList();
            if (lists.Count == 0) return;

            if (state.RetryAfter > now)
            {
                if (manual || atStartup)
                {
                    status = PauseMessage();
                    Render();
                }
                return;
            }
            var network = preferences.Network;
            List<WishlistGame> queue = null;
            if (historyOnly)
            {
                if (!state.HasCapacity(now, network)) return;
                queue = state.HistoryQueue(lists.SelectMany(l => state.Lists[l.Id].Games), now, true);
                if (queue.Count == 0) return;
            }
            client.Network = network;
            busy = true;
            status = T("Refreshing");
            Render();
            var token = shutdown.Token;
            var snapshots = new Dictionary<string, ListSnapshot>(StringComparer.OrdinalIgnoreCase);
            var ready = new List<WatchList>();
            var jobs = new Dictionary<string, WishlistGame>();
            int pagesRead = 0, checkedGames = 0, pending = 0;
            var candidates = new List<Deal>();
            var oldAlerts = state.Alerts;
            var nextAlerts = oldAlerts.ToDictionary(p => p.Key, p => new Dictionary<string, decimal>(p.Value));
            var notified = new HashSet<string>(oldAlerts.Where(p => preferences.Notify &&
                preferences.Lists.Any(l => l.Id == p.Key && l.Enabled && l.Notify))
                .SelectMany(a => a.Value.Select(p => OfferRules.PriceIdentity(p.Key, p.Value))));
            try
            {
                var owned = OwnedTitles();
                // Read all lists first so the first list cannot consume the entire detail budget.
                foreach (var list in lists)
                {
                    token.ThrowIfCancellationRequested();
                    if (preferences != settings.Current || state.RetryAfter > utcNow()) break;
                    if (historyOnly)
                    {
                        errors.Remove(list.Id);
                        ready.Add(list);
                        continue;
                    }
                    errors.Remove(list.Id);
                    var url = AllKeyShopClient.NormalizeList(list.Url);
                    try
                    {
                        if (url == null) throw new InvalidDataException("URL de lista inválida.");
                        if (!snapshots.TryGetValue(url, out var snapshot))
                        {
                            var games = await client.WishlistAsync(url, token);
                            if (preferences != settings.Current) break;
                            snapshot = new ListSnapshot { AnnualTracking = true, Url = url, Games = games, Fetched = utcNow() };
                            state.Observe(snapshot);
                            pagesRead++;
                            snapshots[url] = snapshot;
                        }
                        state.Lists[list.Id] = snapshot;
                        ready.Add(list);
                        unavailableLists.Remove(list.Id);
                        foreach (var game in snapshot.Games.Where(g => g.Id != null))
                            jobs[game.Id] = game;
                    }
                    catch (Exception exception) when (!token.IsCancellationRequested)
                    {
                        Log.Warn(exception, "Could not refresh AllKeyShop wishlist.");
                        errors[list.Id] = Format("ListError", Describe(exception));
                        unavailableLists.Add(list.Id);
                        PauseOnFailure(exception);
                    }
                    due[list.Id] = utcNow().AddMinutes(Interval(list, preferences));
                }

                if (preferences != settings.Current) return;
                status = T("CheckingOffers");
                Render();
                if (!historyOnly)
                    queue = state.HistoryQueue(jobs.Values, utcNow(), false);
                pending = queue.Count;
                foreach (var game in queue)
                {
                    token.ThrowIfCancellationRequested();
                    if (preferences != settings.Current || !state.ReserveDetail(utcNow(), network)) break;
                    state.NextRotation = utcNow().AddHours(1);
                    state.Save(statePath);
                    try
                    {
                        var prices = await client.AnnualAsync(game.Id, utcNow(), token);
                        state.PricesFor(game.Id).MergeHistory(prices, utcNow());
                        state.NextRotation = utcNow().AddHours(1);
                        unavailable.Remove(game.Id);
                        checkedGames++;
                        pending--;
                    }
                    catch (Exception exception) when (!token.IsCancellationRequested)
                    {
                        unavailable.Add(game.Id);
                        Log.Warn(exception, "Could not refresh AllKeyShop annual history " + game.Id);
                        foreach (var list in ready.Where(l => state.Lists[l.Id].Games.Any(g => g.Id == game.Id)))
                            errors[list.Id] = Format("GameError", game.Name, Describe(exception));
                        state.Pause(utcNow(), utcNow() + client.RetryAfter, network);
                        break;
                    }
                    if (checkedGames == 1 || checkedGames % 5 == 0)
                    {
                        state.Save(statePath);
                        status = Format("Progress", pagesRead, checkedGames, pending);
                        Render();
                    }
                }
                if (preferences != settings.Current)
                {
                    state.Save(statePath);
                    return;
                }
                if (state.RetryAfter <= utcNow() && (pagesRead > 0 || checkedGames > 0))
                    state.FailedRuns = 0;
                foreach (var list in ready)
                {
                    if (state.RetryAfter > utcNow()) break;
                    if (historyOnly && state.Lists[list.Id].Fetched < utcNow().AddMinutes(-Interval(list, preferences))) continue;
                    if (!nextAlerts.TryGetValue(list.Id, out var alerts))
                        nextAlerts[list.Id] = alerts = new Dictionary<string, decimal>();
                    var eligible = new HashSet<string>();
                    foreach (var game in state.Lists[list.Id].Games)
                    {
                        if (game.Id == null || !list.Enabled || !list.Notify || !preferences.Notify ||
                            (list.IgnoreOwned && owned.Contains(OfferRules.TitleKey(game.Name)))) continue;
                        eligible.Add(OfferRules.AlertKey(game));
                        if (state.Prices.TryGetValue(game.Id, out var prices) && !unavailable.Contains(game.Id))
                            Evaluate(list, game, prices, utcNow(), alerts, candidates);
                    }
                    foreach (var key in alerts.Keys.Where(k => !eligible.Contains(k)).ToList()) alerts.Remove(key);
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
                    status = state.RetryAfter > utcNow() ? PauseMessage() :
                        Format("Progress", pagesRead, checkedGames, pending);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception exception)
            {
                Log.Error(exception, "AllKeyShop refresh failed.");
                status = T("RefreshError");
            }
            finally
            {
                busy = false;
                if (!token.IsCancellationRequested)
                {
                    if (preferences != settings.Current) status = T("Saved");
                    Render();
                }
            }
        }

        private void PauseOnFailure(Exception error)
        {
            if (error is HttpRequestException || error is TaskCanceledException)
                state.Pause(utcNow(), utcNow() + client.RetryAfter, client.Network);
        }

        private string PauseMessage() =>
            Format("Paused", state.RetryAfter.ToLocalTime());

        private string Describe(Exception error)
        {
            if (client.Restricted) return T("Restricted");
            if (error is TaskCanceledException) return T("Timeout");
            if (error is HttpRequestException) return T("Offline");
            return T("InvalidData");
        }

        private static void Evaluate(WatchList list, WishlistGame game, GamePrices prices, DateTime now,
            Dictionary<string, decimal> alerts, List<Deal> candidates)
        {
            var current = game.ListPrice();
            var low = prices.Minimum(now);
            if (current == null || low == null || prices.NeedsAnnual(now)) return;
            var key = OfferRules.AlertKey(game);
            if (!OfferRules.IsOffer(list, current, low))
            {
                alerts.Remove(key);
                return;
            }

            if (alerts.TryGetValue(key, out var previous) && previous <= current.Amount) return;
            alerts[key] = current.Amount;
            candidates.Add(new Deal { Key = key, Game = game, Current = current, Low = low });
        }

        private void Notify(Deal deal)
        {
            PlayniteApi.Notifications.Add(new NotificationMessage(
                Id + ":" + deal.Game.Id,
                Format("Deal", deal.Game.Name, deal.Current.Amount, T("Annual"), deal.Low.Amount, T("PriceHint")),
                NotificationType.Info, () => Open(deal.Game.Url)));
        }

        internal void Open(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception exception)
            {
                Log.Warn(exception, "Could not open AllKeyShop.");
                PlayniteApi.Dialogs.ShowMessage(T("LinkError"));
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
                        state.RetryAfter > utcNow() || unavailableLists.Contains(list.Id) ||
                        (game.Id != null && unavailable.Contains(game.Id)), utcNow()));
                }
            }

            var details = lists.Where(l => errors.ContainsKey(l.Id)).Select(l => l.Name + " · " + errors[l.Id]);
            var message = lists.Count == 0 ? T("Empty") : status;
            view.Update(lists.ToList(), rows, string.Join("\n", new[] { message }.Concat(details).Where(s => !string.IsNullOrEmpty(s))),
                busy, settings.Current.Columns);
        }

        private sealed class Deal
        {
            public string Key { get; set; }
            public WishlistGame Game { get; set; }
            public PricePoint Current { get; set; }
            public PricePoint Low { get; set; }
        }
    }
}
