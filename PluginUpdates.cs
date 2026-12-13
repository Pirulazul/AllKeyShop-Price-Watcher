using static AllKeyShopPriceWatcher.Labels;
using Newtonsoft.Json.Linq;
using Playnite.SDK;
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AllKeyShopPriceWatcher
{
    internal sealed class PluginUpdates : IDisposable
    {
        private const string Repo = "Pirulazul/AllKeyShop-Price-Watcher";
        private const string Releases = "https://github.com/" + Repo + "/releases";
        private const int Limit = 8 * 1024 * 1024;
        private const string Module = "AllKeyShopPriceWatcher.dll";
        internal static readonly Version Installed = typeof(PriceWatcher).Assembly.GetName().Version;
        private readonly HttpClient github = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = Limit
        };
        private readonly IPlayniteAPI api;
        private readonly Guid id;
        private readonly Func<int> mode;
        private readonly CancellationToken token;
        private readonly Action<string> open;
        private bool checking, downloading;
        private JObject pending;
        private string MessageId => id + ":release";

        internal PluginUpdates(IPlayniteAPI api, Guid id, Func<int> mode, Action<string> open, CancellationToken token)
        {
            this.api = api;
            this.id = id;
            this.mode = mode;
            this.open = open;
            this.token = token;
            github.DefaultRequestHeaders.UserAgent.ParseAdd("AllKeyShopPriceWatcher/" + Installed.ToString(3));
        }

        internal static Version Candidate(JObject data, Version current)
        {
            if (data.Value<bool>("draft") || data.Value<bool>("prerelease")) return null;
            var tag = data.Value<string>("tag_name") ?? "";
            if (!Regex.IsMatch(tag, @"^v\d+\.\d+\.\d+$") ||
                !Version.TryParse(tag.Substring(1), out var version) || tag != "v" + version)
                throw new InvalidDataException("Etiqueta de versión no válida.");
            return version.CompareTo(new Version(current.Major, current.Minor, current.Build)) > 0 ? version : null;
        }

        internal async Task<string> Search(bool manual)
        {
            if (token.IsCancellationRequested || (!manual && mode() == 0)) return "";
            if (checking) return T("Busy");
            checking = true;
            try
            {
                using (var response = await github.GetAsync("https://api.github.com/repos/" + Repo + "/releases/latest", token))
                {
                    response.EnsureSuccessStatusCode();
                    var release = JObject.Parse(await response.Content.ReadAsStringAsync());
                    if (token.IsCancellationRequested || (!manual && mode() == 0)) return "";
                    var next = Candidate(release, Installed);
                    if (next == null) return T("UpToDate");
                    pending = release;
                    Announce(next);
                    return Format("Available", next);
                }
            }
            catch (Exception) { return T("GitHubError"); }
            finally { checking = false; }
        }

        internal void RefreshNotification()
        {
            if (pending == null || !api.Notifications.Messages.Any(m => m.Id == MessageId)) return;
            if (mode() == 0) api.Notifications.Remove(MessageId);
            else Announce(Candidate(pending, Installed));
        }

        private void Announce(Version version)
        {
            var install = mode() == 2;
            var text = "AllKeyShop Price Watcher · " + Format("Available", version) + ". " +
                (install ? T("ClickInstall") : T("ClickOpen"));
            var old = api.Notifications.Messages.FirstOrDefault(m => m.Id == MessageId);
            if (old?.Text == text) return;
            if (old != null) api.Notifications.Remove(MessageId);
            var release = pending;
            api.Notifications.Add(new NotificationMessage(MessageId, text, NotificationType.Info, async () =>
            {
                if (token.IsCancellationRequested) return;
                if (install && mode() == 2) await Download(release, version);
                else open(Releases);
            }));
        }

        internal static JObject Asset(JObject release, Version version)
        {
            var file = $"AllKeyShopWatcher_{version}.pext";
            var asset = (release["assets"] as JArray)?.OfType<JObject>()
                .SingleOrDefault(item => item.Value<string>("name") == file);
            if (asset == null || release.Value<string>("tag_name") != "v" + version ||
                asset.Value<string>("browser_download_url") != $"{Releases}/download/v{version}/{file}" ||
                asset.Value<long>("size") <= 0 || asset.Value<long>("size") > Limit ||
                !Regex.IsMatch(asset.Value<string>("digest") ?? "", @"\Asha256:[a-f0-9]{64}\z"))
                throw new InvalidDataException("Paquete no reconocido.");
            return asset;
        }

        internal static bool ValidEntry(string path) =>
            path == Module || path == "extension.yaml" || path == "LICENSE" ||
            path == "THIRD-PARTY-NOTICES.md" || path == "icon.png" ||
            Regex.IsMatch(path, @"\ALocalization/[a-z]{2}_[A-Z]{2}\.xaml\z");

        internal static void Verify(byte[] bytes, JObject asset, Version version, Guid id)
        {
            using (var hash = SHA256.Create())
            {
                var digest = string.Concat(hash.ComputeHash(bytes).Select(b => b.ToString("x2")));
                if (bytes.LongLength != asset.Value<long>("size") || asset.Value<string>("digest") != "sha256:" + digest)
                    throw new InvalidDataException("Descarga incompleta o modificada.");
            }
            using (var archive = new ZipArchive(new MemoryStream(bytes)))
            {
                if (archive.Entries.Any(e => !ValidEntry(e.FullName.Replace('\\', '/')) || e.Length > Limit) ||
                    archive.Entries.GroupBy(e => e.FullName.Replace('\\', '/'), StringComparer.OrdinalIgnoreCase).Any(g => g.Count() != 1) ||
                    !(archive.GetEntry(Module)?.Length > 0))
                    throw new InvalidDataException("Contenido de paquete inesperado.");
                var manifest = archive.GetEntry("extension.yaml");
                if (manifest == null || manifest.Length > 16384) throw new InvalidDataException();
                using (var reader = new StreamReader(manifest.Open(), Encoding.UTF8))
                {
                    var fields = reader.ReadToEnd().Split('\n').Where(l => !string.IsNullOrWhiteSpace(l))
                        .Select(l => l.Split(new[] { ':' }, 2)).ToDictionary(p => p[0].Trim(), p => p[1].Trim(),
                            StringComparer.OrdinalIgnoreCase);
                    if (fields["Id"] != id.ToString() || fields["Version"] != version.ToString() ||
                        fields["Module"] != Module || fields["Type"] != "GenericPlugin")
                        throw new InvalidDataException("El manifiesto no coincide.");
                }
            }
        }

        private async Task Download(JObject release, Version version)
        {
            if (downloading) return;
            downloading = true;
            try
            {
                var asset = Asset(release, version);
                using (var response = await github.GetAsync(asset.Value<string>("browser_download_url"), token))
                {
                    response.EnsureSuccessStatusCode();
                    var bytes = await response.Content.ReadAsByteArrayAsync();
                    Verify(bytes, asset, version, id);
                    if (token.IsCancellationRequested || mode() != 2) return;
                    var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "AKS-" + Guid.NewGuid()));
                    var file = Path.Combine(folder.FullName, asset.Value<string>("name"));
                    File.WriteAllBytes(file, bytes);
                    var exe = Path.Combine(api.Paths.ApplicationPath, "Playnite.DesktopApp.exe");
                    Process.Start(new ProcessStartInfo(exe, "--installext \"" + file + "\"") { UseShellExecute = false })?.Dispose();
                }
            }
            catch (Exception)
            {
                if (!token.IsCancellationRequested)
                    api.Notifications.Add(new NotificationMessage(MessageId + ":error",
                        T("InstallError"),
                        NotificationType.Error, () => open(Releases)));
            }
            finally { downloading = false; }
        }

        public void Dispose() => github.Dispose();
    }
}
