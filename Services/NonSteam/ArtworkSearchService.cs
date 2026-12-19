using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace LocalAchievements.Services.NonSteam
{
    internal sealed class ArtworkSearchGame
    {
        internal string Id;
        internal string Name;
        internal string Source;
        public override string ToString() => $"{Name} ({Source})";
    }

    internal sealed class ArtworkCandidate
    {
        internal string Url;
        internal string ThumbUrl;
        internal int Width;
        internal int Height;
        internal string Source;
        internal string Label => Width > 0 && Height > 0 ? $"{Width}×{Height} · {Source}" : Source;
    }

    internal static class ArtworkSearchService
    {
        private const int MaxDownloadBytes = 16 * 1024 * 1024;

        static ArtworkSearchService()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
        }

        internal static string ResolveSteamGridDbKey(string configuredKey, string playniteConfigPath)
        {
            if (!string.IsNullOrWhiteSpace(configuredKey)) return configuredKey.Trim();
            if (string.IsNullOrWhiteSpace(playniteConfigPath)) return string.Empty;
            try
            {
                string extData = Path.Combine(playniteConfigPath, "ExtensionsData");
                if (!Directory.Exists(extData)) return string.Empty;
                foreach (string dir in Directory.GetDirectories(extData))
                {
                    string cfg = Path.Combine(dir, "config.json");
                    if (!File.Exists(cfg)) continue;
                    string text = File.ReadAllText(cfg);
                    if (text.IndexOf("steamgriddb", StringComparison.OrdinalIgnoreCase) < 0 &&
                        text.IndexOf("ApiKey", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var json = JObject.Parse(text);
                    string key = (string)json["ApiKey"];
                    if (!string.IsNullOrWhiteSpace(key) && key.Trim().Length >= 20 &&
                        (dir.IndexOf("steamgriddb", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         dir.IndexOf("501083b2", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         text.IndexOf("CoverDimension", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         text.IndexOf("HeroStyle", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        return key.Trim();
                    }
                }
            }
            catch { }
            return string.Empty;
        }

        internal static List<ArtworkSearchGame> SearchGames(string query, string sgdbKey)
        {
            var results = new List<ArtworkSearchGame>();
            string term = (query ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(term)) return results;

            if (!string.IsNullOrWhiteSpace(sgdbKey))
            {
                try
                {
                    string url = "https://www.steamgriddb.com/api/v2/search/autocomplete/" + Uri.EscapeDataString(term);
                    var json = GetJson(url, sgdbKey);
                    var items = json?["data"] as JArray;
                    if (items != null)
                    {
                        foreach (var item in items.Take(12))
                        {
                            string id = item["id"]?.ToString();
                            string name = (string)item["name"];
                            if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(name))
                                results.Add(new ArtworkSearchGame { Id = id, Name = name, Source = "SteamGridDB" });
                        }
                    }
                }
                catch (Exception ex)
                {
                    AdvancedLogger.Log("[NonSteam] SteamGridDB search error: " + ex.Message);
                }
            }

            try
            {
                string url = "https://store.steampowered.com/api/storesearch/?term=" + Uri.EscapeDataString(term) + "&l=english&cc=US";
                var json = GetJson(url, null);
                var items = json?["items"] as JArray;
                if (items != null)
                {
                    foreach (var item in items.Take(10))
                    {
                        string id = item["id"]?.ToString();
                        string name = (string)item["name"];
                        if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(name))
                            results.Add(new ArtworkSearchGame { Id = id, Name = name, Source = "Steam" });
                    }
                }
            }
            catch (Exception ex)
            {
                AdvancedLogger.Log("[NonSteam] Steam Store search error: " + ex.Message);
            }

            return results;
        }

        internal static List<ArtworkCandidate> FetchCandidates(ArtworkSearchGame game, int slotIndex, string sgdbKey)
        {
            if (game == null) return new List<ArtworkCandidate>();
            return game.Source == "SteamGridDB"
                ? FetchSteamGridDb(game.Id, slotIndex, sgdbKey)
                : FetchSteamStore(game.Id, slotIndex);
        }

        private static List<ArtworkCandidate> FetchSteamGridDb(string gameId, int slotIndex, string sgdbKey)
        {
            var list = new List<ArtworkCandidate>();
            if (string.IsNullOrWhiteSpace(sgdbKey)) return list;

            string endpoint;
            switch (slotIndex)
            {
                case 0: endpoint = $"grids/game/{gameId}?dimensions=600x900,660x930"; break;
                case 1: endpoint = $"grids/game/{gameId}?dimensions=460x215,920x430"; break;
                case 2: endpoint = $"heroes/game/{gameId}"; break;
                case 3: endpoint = $"logos/game/{gameId}"; break;
                case 4: endpoint = $"icons/game/{gameId}"; break;
                default: return list;
            }

            try
            {
                var json = GetJson("https://www.steamgriddb.com/api/v2/" + endpoint, sgdbKey);
                var items = json?["data"] as JArray;
                if (items == null) return list;
                foreach (var item in items.Take(24))
                {
                    string url = (string)item["url"];
                    string thumb = (string)item["thumb"] ?? url;
                    if (!IsSafeHttps(url)) continue;
                    list.Add(new ArtworkCandidate
                    {
                        Url = url,
                        ThumbUrl = IsSafeHttps(thumb) ? thumb : url,
                        Width = item["width"]?.Value<int>() ?? 0,
                        Height = item["height"]?.Value<int>() ?? 0,
                        Source = "SteamGridDB"
                    });
                }
            }
            catch (Exception ex)
            {
                AdvancedLogger.Log("[NonSteam] SteamGridDB fetch error: " + ex.Message);
            }
            return list;
        }

        private static List<ArtworkCandidate> FetchSteamStore(string appId, int slotIndex)
        {
            var list = new List<ArtworkCandidate>();
            string baseUrl = $"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appId}/";
            Tuple<string, int, int>[] candidates;
            switch (slotIndex)
            {
                case 0:
                    candidates = new[]
                    {
                        Tuple.Create(baseUrl + "library_600x900_2x.jpg", 600, 900),
                        Tuple.Create(baseUrl + "library_600x900.jpg", 300, 450)
                    };
                    break;
                case 1:
                    candidates = new[]
                    {
                        Tuple.Create(baseUrl + "header.jpg", 460, 215),
                        Tuple.Create(baseUrl + "library_header.jpg", 920, 430),
                        Tuple.Create(baseUrl + "capsule_616x353.jpg", 616, 353)
                    };
                    break;
                case 2:
                    candidates = new[]
                    {
                        Tuple.Create(baseUrl + "library_hero.jpg", 1920, 620),
                        Tuple.Create(baseUrl + "page_bg_generated_v6b.jpg", 1438, 810)
                    };
                    break;
                case 3:
                    candidates = new[]
                    {
                        Tuple.Create(baseUrl + "logo.png", 0, 0)
                    };
                    break;
                case 4:
                    candidates = new[]
                    {
                        Tuple.Create(baseUrl + "capsule_231x87.jpg", 231, 87),
                        Tuple.Create(baseUrl + "header.jpg", 460, 215)
                    };
                    break;
                default:
                    return list;
            }

            foreach (var item in candidates)
            {
                if (UrlExists(item.Item1))
                {
                    list.Add(new ArtworkCandidate
                    {
                        Url = item.Item1,
                        ThumbUrl = item.Item1,
                        Width = item.Item2,
                        Height = item.Item3,
                        Source = "Steam"
                    });
                }
            }
            return list;
        }

        internal static byte[] DownloadBytes(string url)
        {
            if (!IsSafeHttps(url)) return null;
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "LocalAchievements-ArtworkSearch";
            request.Timeout = 15000;
            request.ReadWriteTimeout = 15000;
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var stream = response.GetResponseStream())
            {
                if (stream == null) return null;
                using (var output = new MemoryStream())
                {
                    byte[] buffer = new byte[16384];
                    int read, total = 0;
                    while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        total += read;
                        if (total > MaxDownloadBytes) return null;
                        output.Write(buffer, 0, read);
                    }
                    return output.ToArray();
                }
            }
        }

        private static bool UrlExists(string url)
        {
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "HEAD";
                request.UserAgent = "LocalAchievements-ArtworkSearch";
                request.Timeout = 6000;
                using (var response = (HttpWebResponse)request.GetResponse())
                    return response.StatusCode == HttpStatusCode.OK;
            }
            catch
            {
                return false;
            }
        }

        private static JObject GetJson(string url, string bearerToken)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "LocalAchievements-ArtworkSearch";
            request.Accept = "application/json";
            request.Timeout = 12000;
            if (!string.IsNullOrWhiteSpace(bearerToken))
                request.Headers["Authorization"] = "Bearer " + bearerToken.Trim();
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var stream = response.GetResponseStream())
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                return JObject.Parse(reader.ReadToEnd());
            }
        }

        private static bool IsSafeHttps(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
    }
}
