using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;

namespace RepoHub
{
    // Работает только с GitHub API и файлами релизов. Никаких других адресов.
    public class GitHubClient
    {
        private static readonly HttpClient Http = CreateHttp();
        private readonly string _token;

        public GitHubClient(string token)
        {
            _token = token;
        }

        private static HttpClient CreateHttp()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("RepoHub/1.0");
            client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
            return client;
        }

        private HttpRequestMessage Request(string url, string accept)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Accept.ParseAdd(accept);
            if (!string.IsNullOrEmpty(_token))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
            return req;
        }

        private async Task<JsonDocument> GetJsonAsync(string url)
        {
            using var req = Request(url, "application/vnd.github+json");
            using var resp = await Http.SendAsync(req);
            if (resp.StatusCode == HttpStatusCode.NotFound) return null;
            resp.EnsureSuccessStatusCode();
            return JsonDocument.Parse(await resp.Content.ReadAsByteArrayAsync());
        }

        // Загружаем описание репозитория и последний релиз.
        public async Task<RepoCard> LoadCardAsync(RepoEntry entry)
        {
            var card = new RepoCard { Entry = entry };
            try
            {
                using var repoDoc = await GetJsonAsync("https://api.github.com/repos/" + entry.FullName);
                if (repoDoc == null)
                {
                    card.Error = "Репозиторий не найден или нет доступа (для приватных нужен токен)";
                    ReadInstalled(card);
                    return card;
                }

                var repo = repoDoc.RootElement;
                card.Description = Str(repo, "description");
                if (repo.TryGetProperty("stargazers_count", out var stars)) card.Stars = stars.GetInt32();

                using var relDoc = await GetJsonAsync("https://api.github.com/repos/" + entry.FullName + "/releases/latest");
                if (relDoc != null)
                {
                    var rel = relDoc.RootElement;
                    card.LatestTag = Str(rel, "tag_name");
                    if (rel.TryGetProperty("published_at", out var pub) && pub.ValueKind == JsonValueKind.String)
                        card.PublishedAt = pub.GetDateTime();
                    card.Asset = PickAsset(rel);
                }
            }
            catch (Exception ex)
            {
                card.Error = ex.Message;
            }

            ReadInstalled(card);
            return card;
        }

        // Предпочитаем .exe, если его нет, берём .zip.
        private static ReleaseAsset PickAsset(JsonElement rel)
        {
            if (!rel.TryGetProperty("assets", out var assets)) return null;

            ReleaseAsset exe = null, zip = null;
            foreach (var a in assets.EnumerateArray())
            {
                string name = Str(a, "name");
                var asset = new ReleaseAsset
                {
                    Name = name,
                    Url = Str(a, "browser_download_url"),
                    Size = a.TryGetProperty("size", out var size) ? size.GetInt64() : 0
                };
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe ??= asset;
                else if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) zip ??= asset;
            }
            return exe ?? zip;
        }

        private static string Str(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : "";

        public static string FolderFor(RepoEntry e) =>
            Path.Combine(Paths.InstallRoot, e.Owner + "_" + e.Repo);

        // Что установлено на этом ПК: версия из version.txt и путь к exe.
        public static void ReadInstalled(RepoCard card)
        {
            string folder = FolderFor(card.Entry);
            string versionFile = Path.Combine(folder, "version.txt");
            card.InstalledTag = File.Exists(versionFile) ? File.ReadAllText(versionFile).Trim() : "";
            card.ExePath = Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder, "*.exe", SearchOption.AllDirectories).FirstOrDefault() ?? ""
                : "";
        }

        public async Task DownloadAsync(RepoCard card, IProgress<double> progress)
        {
            if (card.Asset == null) throw new InvalidOperationException("В релизе нет файла для скачивания.");

            string tmp = Path.Combine(Path.GetTempPath(),
                "repohub_" + Guid.NewGuid().ToString("N") + "_" + card.Asset.Name);
            try
            {
                await DownloadFileAsync(card.Asset.Url, tmp, card.Asset.Size, progress);

                string folder = FolderFor(card.Entry);
                try
                {
                    if (Directory.Exists(folder)) Directory.Delete(folder, true);
                }
                catch (IOException)
                {
                    throw new IOException("Программа сейчас запущена. Закройте её и попробуйте снова.");
                }
                Directory.CreateDirectory(folder);

                if (card.Asset.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    ZipFile.ExtractToDirectory(tmp, folder);
                else
                    File.Move(tmp, Path.Combine(folder, card.Asset.Name), true);

                File.WriteAllText(Path.Combine(folder, "version.txt"), card.LatestTag);
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }

            ReadInstalled(card);
        }

        private async Task DownloadFileAsync(string url, string path, long size, IProgress<double> progress)
        {
            using var req = Request(url, "application/octet-stream");
            using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
            resp.EnsureSuccessStatusCode();

            long total = resp.Content.Headers.ContentLength ?? size;
            using var src = await resp.Content.ReadAsStreamAsync();
            using var dst = File.Create(path);

            var buffer = new byte[81920];
            long read = 0;
            int n;
            while ((n = await src.ReadAsync(buffer)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, n));
                read += n;
                if (total > 0) progress?.Report((double)read / total);
            }
        }
    }
}
