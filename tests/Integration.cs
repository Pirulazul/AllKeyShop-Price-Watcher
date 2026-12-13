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

internal static class Integration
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
        var handler = new Quotes();
        var plugin = new PriceWatcher(api, new AllKeyShopClient(handler));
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
            settings.Draft.Lists.Add(new WatchList { Name = "Primera lista", Url = Program.Example });
            settings.Draft.Lists.Add(new WatchList { Name = "Otra lista", Url = Program.Example, IgnoreOwned = true });
            settings.Draft.Lists[0].Margin = 0;
            settings.Draft.Lists[1].Margin = 10;
            settings.Draft.Columns.Move(settings.Draft.Columns.ToList().FindIndex(c => c.Id == "discount"), 0);
            settings.Draft.Columns.Single(column => column.Id == "low").Visible = false;
            settings.EndEdit();
            plugin.GetSidebarItems().Single().Opened();
            await plugin.RefreshAsync(null, true);
            Check(handler.PriceRequests == 1 && handler.Pages == 1 && handler.ListRequests == 1 && messages.Count == 1,
                "Dos listas, una petición por recurso y márgenes independientes");
            await plugin.RefreshAsync(null, true);
            Check(messages.Count == 1, "La segunda actualización omite el aviso duplicado");

            plugin.OnApplicationStopped(new OnApplicationStoppedEventArgs());
            handler = new Quotes();
            plugin = new PriceWatcher(api, new AllKeyShopClient(handler));
            var restoredColumns = ((WatchSettings)plugin.GetSettings(false)).Current.Columns;
            Check(restoredColumns.First().Id == "discount" && !restoredColumns.Single(column => column.Id == "low").Visible,
                "La configuración de columnas se conserva al reiniciar");
            await plugin.RefreshAsync(null, true);
            Check(messages.Count == 1, "La deduplicación sobrevive a reiniciar el complemento");
            handler.Amount = 12;
            await plugin.RefreshAsync(null, true);
            Check(messages.Count == 1, "Salir del margen no notifica");
            handler.Amount = 10.5m;
            await plugin.RefreshAsync(null, true);
            Check(messages.Count == 2, "Volver al margen vuelve a notificar");
            handler.Amount = 10;
            await plugin.RefreshAsync(null, true);
            Check(messages.Count == 3, "Una bajada compartida genera un aviso");
            handler.Amount = 9;
            handler.Fail = true;
            await plugin.RefreshAsync(null, true);
            Check(messages.Count == 3, "Un fallo HTTP conserva el estado y no avisa");
            handler.Fail = false;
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
            await plugin.RefreshAsync(null, false, atStartup: true);
            Check(handler.ListRequests == ++requests, "El arranque puede actualizar las listas pausadas");
            await plugin.RefreshAsync(null, true);
            Check(handler.ListRequests == ++requests, "La actualización manual sigue disponible");

            settings.BeginEdit();
            settings.Draft.Lists[0].Url = "https://www.allkeyshop.com/blog/list/demo/1/";
            settings.Draft.Lists[0].Interval = 30;
            settings.EndEdit();
            await plugin.RefreshAsync(null, false);
            Check(handler.ListRequests == ++requests, "La lista con intervalo propio sigue actualizándose");
            settings.BeginEdit();
            settings.Draft.UseGeneralInterval = true;
            settings.EndEdit();
            await plugin.RefreshAsync(null, false);
            Check(handler.ListRequests == requests + 2, "Reactivar el intervalo general vuelve a programar ambas listas");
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
        internal int Pages;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri.AbsolutePath == "/blog/demo/")
            {
                Pages++;
                return Result("productId = 698\nvar gamePageTrans = " + Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    prices = new[] { new { id = 100, account = false, priceCard = Amount, isOfficial = true,
                        allowCard = true, dispo = 1, merchantName = "Demo", region = "1", edition = "1", activationPlatform = "steam" } },
                    regions = new Dictionary<string, object> { ["1"] = new { filter_name = "STEAM GLOBAL" } },
                    editions = new Dictionary<string, object> { ["1"] = new { name = "Standard" } }
                }) + ";");
            }
            if (request.RequestUri.AbsolutePath.StartsWith("/blog/"))
            {
                ListRequests++;
                return Result(@"<div class='akswl-page'><span data-akswl-count>1 game</span>
<div class='akswl-list'><article class='akswl-row' data-game-id='42'><a href='/blog/demo/' class='akswl-row__title'>Demo</a>
<div data-metacritic data-product-id='698'></div></article></div></div>");
            }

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
