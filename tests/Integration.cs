using AllKeyShopPriceWatcher;
using Playnite.SDK;
using Playnite.SDK.Data;
using Playnite.SDK.Events;
using Playnite.SDK.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

internal static partial class Integration
{
    internal static void Run(string packageAssembly = null)
    {
        LogManager.Init(Mock<ILogProvider>(_ => Mock<ILogger>(__ => null)));
        var serializer = Mock<IDataSerializer>(call =>
        {
            if (call.MethodName == "ToJson") return Newtonsoft.Json.JsonConvert.SerializeObject(call.Args[0]);
            if (call.MethodName == "FromJsonFile")
                return Newtonsoft.Json.JsonConvert.DeserializeObject(File.ReadAllText((string)call.Args[0]),
                    ((MethodInfo)call.MethodBase).GetGenericArguments()[0]);
            throw new NotSupportedException(call.MethodName);
        });
        typeof(Serialization).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Single(field => field.FieldType == typeof(IDataSerializer)).SetValue(null, serializer);
        new Application();
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var frame = new DispatcherFrame();
        var test = Exercise(packageAssembly);
        test.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
        Dispatcher.PushFrame(frame);
        test.GetAwaiter().GetResult();
    }

    private static async Task Exercise(string packageAssembly)
    {
        var folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var messages = new List<NotificationMessage>();
        var paths = Mock<IPlaynitePathsAPI>(_ => folder);
        var notifications = Mock<INotificationsAPI>(call =>
        {
            messages.Add((NotificationMessage)call.Args[0]);
            return null;
        });
        var databaseType = typeof(IGameDatabase).GetProperty("Games").PropertyType;
        var games = new List<Game>();
        var collection = new Stub(databaseType, _ => games.GetEnumerator()).GetTransparentProxy();
        var database = Mock<IGameDatabaseAPI>(_ => collection);
        var api = Mock<IPlayniteAPI>(call =>
        {
            switch (call.MethodName)
            {
                case "get_Paths": return paths;
                case "get_Notifications": return notifications;
                case "get_Database": return database;
                case "GetType": return typeof(IPlayniteAPI);
                default: throw new NotSupportedException(call.MethodName);
            }
        });
        var now = DateTime.UtcNow;
        var handler = new Quotes();
        var plugin = new PriceWatcher(api, new AllKeyShopClient(handler), () => now);
        try
        {
            if (packageAssembly != null)
            {
                var assembly = Assembly.LoadFrom(Path.GetFullPath(packageAssembly));
                var type = assembly.GetType("AllKeyShopPriceWatcher.PriceWatcher", true);
                var packaged = (Playnite.SDK.Plugins.GenericPlugin)Activator.CreateInstance(type, api);
                packaged.GetSettings(false).BeginEdit();
                Check(packaged.GetSettingsView(false) != null && packaged.GetSidebarItems().Single().Opened() != null,
                    "DLL empaquetada cargada y controles creados con bibliotecas de Playnite");
                packaged.GetSettings(false).CancelEdit();
                packaged.OnApplicationStopped(new OnApplicationStoppedEventArgs());
            }

            var settings = (WatchSettings)plugin.GetSettings(false);
            settings.BeginEdit();
            settings.Draft.Network.PauseMinutes = 500;
            Check(!settings.VerifySettings(out _), "Rechaza una pausa inicial superior al máximo");
            settings.CancelEdit();
            settings.BeginEdit();
            Check(settings.Draft.Network.PauseMinutes == 30, "Cancelar descarta cambios avanzados");
            var limits = new WatchState();
            var defaults = settings.Draft.Network;
            Check(Enumerable.Range(0, 30).All(i => limits.ReserveDetail(now, defaults)), "Admite 30 juegos");
            Check(!limits.ReserveDetail(now, defaults), "Presupuesto predeterminado de 30 juegos");
            defaults.GamesPerHour = 0;
            Check(limits.ReserveDetail(now, defaults), "Límite horario desactivado");
            limits.Pause(now, null, defaults);
            limits.Pause(now.AddMinutes(30), null, defaults);
            Check(limits.RetryAfter == now.AddMinutes(90), "Pausa progresiva");
            settings.Draft.Network = new NetworkOptions
            {
                GamesPerHour = 4, RequestDelaySeconds = 7, TimeoutSeconds = 33,
                PauseMinutes = 12,
                MaxPauseMinutes = 99, ProgressivePause = false
            };
            limits.Pause(now, null, settings.Draft.Network);
            Check(limits.RetryAfter == now.AddMinutes(12), "Pausa fija");
            settings.Draft.Lists.Add(new WatchList { Name = "Primera lista", Url = Program.Example });
            settings.Draft.Lists.Add(new WatchList { Name = "Otra lista", Url = Program.Example, IgnoreOwned = true });
            settings.Draft.Lists[0].Margin = 0;
            settings.Draft.Lists[1].Margin = 10;
            settings.Draft.Columns.Move(settings.Draft.Columns.ToList().FindIndex(c => c.Id == "observed"), 0);
            settings.Draft.Columns.Single(column => column.Id == "low-date").Visible = false;
            settings.EndEdit();
            plugin.GetSidebarItems().Single().Opened();
            await plugin.RefreshAsync(null, true);
            Check(handler.PriceRequests == 1 && handler.Pages == 0 && handler.ListRequests == 1 && messages.Count == 1,
                "Dos listas, una petición por recurso y márgenes independientes");
            await plugin.RefreshAsync(null, true);
            Check(messages.Count == 1 && handler.ListRequests == 2 && handler.Pages == 0, "La segunda actualización reutiliza la caché");

            plugin.OnApplicationStopped(new OnApplicationStoppedEventArgs());
            handler = new Quotes();
            plugin = new PriceWatcher(api, new AllKeyShopClient(handler), () => now);
            var saved = ((WatchSettings)plugin.GetSettings(false)).Current.Network;
            Check(saved.GamesPerHour == 4 && saved.RequestDelaySeconds == 7 && saved.TimeoutSeconds == 33 &&
                saved.PauseMinutes == 12 &&
                saved.MaxPauseMinutes == 99 && !saved.ProgressivePause,
                "Las opciones de red se conservan al reiniciar");
            var restoredColumns = ((WatchSettings)plugin.GetSettings(false)).Current.Columns;
            Check(restoredColumns.First().Id == "observed" && !restoredColumns.Single(column => column.Id == "low-date").Visible,
                "La configuración de columnas se conserva al reiniciar");
            await plugin.RefreshAsync(null, true);
            Check(messages.Count == 1 && handler.ListRequests == 1 && handler.Pages == 0, "Caché y deduplicación tras reiniciar");
            now = now.AddHours(1);
            handler.Amount = 12;
            await plugin.RefreshAsync(null, true);
            Check(messages.Count == 1, "Salir del margen no notifica");
            Check(handler.PriceRequests == 0 && handler.Pages == 0, "El cambio de precio reutiliza el histórico");
            now = now.AddHours(1);
            handler.Amount = 10.5m;
            await plugin.RefreshAsync(null, true);
            Check(messages.Count == 2, "Volver al margen vuelve a notificar");
            now = now.AddHours(1);
            handler.Amount = 10;
            await plugin.RefreshAsync(null, true);
            Check(messages.Count == 3, "Una bajada compartida genera un aviso");
            now = now.AddHours(1);
            handler.Amount = 9;
            handler.Fail = true;
            await plugin.RefreshAsync(null, true);
            Check(messages.Count == 3, "Un fallo HTTP conserva el estado y no avisa");
            handler.Fail = false;
            var beforePause = handler.ListRequests;
            now = now.AddMinutes(saved.PauseMinutes - 1);
            await plugin.RefreshAsync(null, true);
            Check(handler.ListRequests == beforePause, "Pausa tras error incluso en modo manual");
            now = now.AddMinutes(1);
            handler.Amount = 10;
            await plugin.RefreshAsync(null, true);
            Check(handler.ListRequests > beforePause, "Reintento al cumplirse la pausa configurada");
            now = now.AddMinutes(23);
            games.Add(new Game { Name = "Demo" });
            settings = (WatchSettings)plugin.GetSettings(false);
            settings.BeginEdit();
            settings.Draft.Lists[0].IgnoreOwned = true;
            settings.EndEdit();
            await plugin.RefreshAsync(null, true);
            Check(messages.Count == 3, "El toggle ignora una coincidencia de biblioteca");

            settings.BeginEdit();
            settings.Draft.UseGeneralInterval = false;
            settings.EndEdit();
            var requests = handler.ListRequests;
            await plugin.RefreshAsync(null, false);
            Check(handler.ListRequests == requests, "El interruptor pausa todas las listas que heredan el intervalo");
            now = now.AddMinutes(15);
            await plugin.RefreshAsync(null, false, atStartup: true);
            Check(handler.ListRequests == ++requests, "El arranque puede actualizar las listas pausadas");
            await plugin.RefreshAsync(null, true);
            Check(handler.ListRequests == ++requests, "La actualización manual vuelve a leer la lista");

            settings.BeginEdit();
            settings.Draft.Lists[0].Url = "https://www.allkeyshop.com/blog/list/demo/1/";
            settings.Draft.Lists[0].Interval = 30;
            settings.EndEdit();
            await plugin.RefreshAsync(null, false);
            Check(handler.ListRequests == ++requests, "La lista con intervalo propio sigue actualizándose");
            settings.BeginEdit();
            now = now.AddMinutes(15);
            settings.Draft.UseGeneralInterval = true;
            settings.EndEdit();
            await plugin.RefreshAsync(null, false);
            Check(handler.ListRequests == requests + 2, "Reactivar el intervalo general vuelve a programar ambas listas");

            settings.BeginEdit();
            settings.Draft.Lists.RemoveAt(0);
            settings.EndEdit();
            handler.Bulk = true;
            now = now.AddHours(1);
            var baseline = handler.Total;
            await plugin.RefreshAsync(null, true);
            Check(handler.Total - baseline == 6 && handler.Pages == 0, "54 juegos, 2 páginas y 4 históricos");
            plugin.OnApplicationStopped(new OnApplicationStoppedEventArgs());
            handler = new Quotes { Bulk = true, Amount = 10 };
            plugin = new PriceWatcher(api, new AllKeyShopClient(handler), () => now);
            await plugin.RefreshAsync(null, true);
            Check(handler.Total == 2, "Al reiniciar se lee la lista y se conserva el límite");
            settings = (WatchSettings)plugin.GetSettings(false);
            settings.BeginEdit();
            settings.Draft.Network.GamesPerHour = 0;
            settings.Draft.UseGeneralInterval = false;
            settings.EndEdit();
            await plugin.RefreshAsync(null, false, historyOnly: true);
            Check(handler.PriceRequests == 50 && handler.Pages == 0 && handler.ListRequests == 2, "Solo los 50 históricos que faltan");
            baseline = handler.Total;
            await plugin.RefreshAsync(null, false, historyOnly: true);
            Check(handler.Total == baseline, "Espera una hora después de completar los históricos");
            handler.Amount = 8;
            await plugin.RefreshAsync(null, true);
            Check(handler.Total - baseline == 2, "Una bajada solo descarga las dos páginas");
            baseline = handler.Total;
            now = now.AddHours(1);
            await plugin.RefreshAsync(null, false, historyOnly: true);
            Check(handler.Total - baseline == 5 && handler.PriceRequests == 55, "Rotación de cinco sin leer listas");
            await plugin.RefreshAsync(null, false, historyOnly: true);
            Check(handler.Total - baseline == 5, "No repite la rotación en la misma hora");
            plugin.OnApplicationStopped(new OnApplicationStoppedEventArgs());
            handler = new Quotes { Bulk = true };
            plugin = new PriceWatcher(api, new AllKeyShopClient(handler), () => now);
            await plugin.RefreshAsync(null, false, historyOnly: true);
            Check(handler.Total == 0, "La hora de rotación persiste tras reiniciar");
            now = now.AddHours(1);
            await plugin.RefreshAsync(null, false, historyOnly: true);
            Check(handler.Total == 5 && handler.HistoryIds.SequenceEqual(new[] { "6", "7", "8", "9", "10" }),
                "Segundo turno por antigüedad sin repetir");
            handler.Block = true;
            baseline = handler.Total;
            now = now.AddHours(1);
            await plugin.RefreshAsync(null, true);
            now = now.AddHours(1);
            await plugin.RefreshAsync(null, true);
            Check(handler.Total - baseline == 1, "HTTP 429 detiene la descarga y respeta Retry-After");
            handler.Block = false;
            await plugin.RefreshAsync(null, true);
            Check(handler.Total - baseline == 1, "Sin límite también respeta Retry-After");
            now = now.AddHours(4);
            baseline = handler.Total;
            await plugin.RefreshAsync(null, true);
            Check(handler.Total - baseline == 2, "Sin cambios tras el bloqueo solo pide las listas");
            baseline = handler.Total;
            await plugin.RefreshAsync(null, true);
            Check(handler.Total - baseline == 2, "Caché de listas desactivada sin repetir detalles");
        }
        finally
        {
            plugin.OnApplicationStopped(new OnApplicationStoppedEventArgs());
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new Exception(label);
        Console.WriteLine("OK " + label);
    }

    private static T Mock<T>(Func<IMethodCallMessage, object> handler) =>
        (T)new Stub(typeof(T), handler).GetTransparentProxy();

    private sealed class Stub : RealProxy
    {
        private readonly Func<IMethodCallMessage, object> handler;

        internal Stub(Type type, Func<IMethodCallMessage, object> handler) : base(type) => this.handler = handler;

        public override IMessage Invoke(IMessage message)
        {
            var call = (IMethodCallMessage)message;
            try { return new ReturnMessage(handler(call), null, 0, call.LogicalCallContext, call); }
            catch (Exception exception) { return new ReturnMessage(exception, call); }
        }
    }

    private sealed class Quotes : HttpMessageHandler
    {
        internal decimal Amount = 10.5m;
        internal bool Fail;
        internal int ListRequests;
        internal int PriceRequests;
        internal readonly List<string> HistoryIds = new List<string>();
        internal int Pages;
        internal bool Bulk, Block;
        internal int Total => Pages + ListRequests + PriceRequests;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri.AbsolutePath.StartsWith("/blog/demo/"))
            {
                Pages++;
                throw new Exception("Consulta inesperada a la ficha");
            }
            if (request.RequestUri.AbsolutePath.StartsWith("/blog/"))
            {
                ListRequests++;
                if (Fail) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
                if (Block)
                {
                    var response = new HttpResponseMessage((HttpStatusCode)429);
                    response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromHours(5));
                    return Task.FromResult(response);
                }
                if (Bulk)
                {
                    var second = request.RequestUri.AbsolutePath.EndsWith("/page/2/");
                    var rows = string.Concat(Enumerable.Range(second ? 51 : 1, second ? 4 : 50).Select(n =>
                        $"<article class='akswl-row' data-game-id='{n}' data-price='{(n == 54 ? Amount : 12).ToString(CultureInfo.InvariantCulture)}'>" +
                        $"<span class='game-best-price'>€</span><a class='akswl-row__title' href='/blog/demo/{n}/'>Game {n}</a>" +
                        $"<div data-metacritic data-product-id='{n}'></div></article>"));
                    var next = second ? "" : $"<a class='akswl-pagination-next' href='{Program.Example}page/2/'>Next</a>";
                    return Result($"<div class='akswl-page'><span data-akswl-count>54 games</span><div class='akswl-list'>{rows}</div>{next}</div>");
                }
                return Result(@"<div class='akswl-page'><span data-akswl-count>1 game</span>
<div class='akswl-list'><article class='akswl-row' data-game-id='42' data-price='AMOUNT'><span class='game-best-price'>€</span><a href='/blog/demo/' class='akswl-row__title'>Demo</a>
<div data-metacritic data-product-id='698'></div></article></div></div>".Replace("AMOUNT", Amount.ToString(CultureInfo.InvariantCulture)));
            }

            HistoryIds.Add(request.RequestUri.Query.Split('=')[1].Split('&')[0]);
            PriceRequests++;
            if (Fail) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            var stamp = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            return Result($@"{{""officialMerchants"":""1"",""merchants"":{{""1"":{{""name"":""Demo Store""}}}},
""editions"":{{""1"":{{""name"":""Standard Edition""}}}},""regions"":{{""1"":{{""name"":""Steam""}}}},
""history"":[{{""merchant_id"":1,""edition"":""1"",""region"":""1"",""min_discount_price"":10,""start"":""{stamp}"",""end"":""{stamp}""}}],
""lower_official_price"":{{""merchant_id"":1,""price"":""10"",""last_update"":""{stamp}""}},
""lower_keyshops_price"":null}}");
        }

        private static Task<HttpResponseMessage> Result(string content) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(content) });
    }
}
