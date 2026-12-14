using Playnite.SDK;
using Playnite.SDK.Data;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;

namespace GamePassCatalogue
{
    // Downloads the country's game list and the shared game details, each with a local copy so Playnite works offline
    // and the API is asked at most once per CacheHours. ETags make an unchanged file cost a tiny 304 response.
    public class ApiClient
    {
        private static readonly ILogger logger = LogManager.GetLogger();
        private const long MaxResponseBytes = 40 * 1024 * 1024;
        private readonly string cacheDir;
        private readonly string userAgent;

        // The version goes in the User-Agent so the API can tell plugin versions apart (nothing about the user is sent).
        public ApiClient(string cacheDir, Version pluginVersion)
        {
            this.cacheDir = cacheDir;
            userAgent = "GamePassCataloguePlaynite/" + (pluginVersion?.ToString() ?? "unknown");
        }

        public class Result
        {
            public MarketFile Market;
            public Dictionary<string, GameDetails> Details;
            public bool FromStaleCache;   // network failed, older copy used
            public string Error;
        }

        public Result Load(GamePassSettings s)
        {
            // Only known country codes reach the file name and the URL (no path tricks from an edited settings file).
            var country = Options.IsKnown(s.Country) ? s.Country : "US";
            var hours = Math.Min(168, Math.Max(1, s.CacheHours));
            var market = Get<MarketFile>(s.ApiUrl, $"gamepass/{country}.json", $"gamepass_{country}.json", hours, m => m?.games?.Count > 0);
            var details = Details(s.ApiUrl, hours);
            return new Result
            {
                Market = market.Data,
                Details = details.Data ?? new Dictionary<string, GameDetails>(),
                FromStaleCache = market.Stale || details.Stale,
                Error = market.Error ?? details.Error,
            };
        }

        // One country's list only, for the settings page (which plans and lists that country offers). null if unavailable.
        public MarketFile LoadMarket(GamePassSettings s, string country)
        {
            if (!Options.IsKnown(country)) return null;
            var hours = Math.Min(168, Math.Max(1, s.CacheHours));
            return Get<MarketFile>(s.ApiUrl, $"gamepass/{country}.json", $"gamepass_{country}.json", hours, m => m?.games?.Count > 0).Data;
        }

        // A base frozen for 3 months plus the few games added or changed since, merged here: a new game no longer means
        // downloading every game's details again (1.3-1.5 MB). games.json (all details) if the API doesn't have them.
        private Fetched<Dictionary<string, GameDetails>> Details(string apiUrl, int hours)
        {
            var all = Get<Dictionary<string, GameDetails>>(apiUrl, "gamepass/details_base.json", "gamepass_details_base.json", hours, d => d?.Count > 0);
            var fresh = all.Data == null ? null : Get<Dictionary<string, GameDetails>>(apiUrl, "gamepass/details_new.json", "gamepass_details_new.json", hours, d => d != null);
            if (fresh?.Data == null)
                return Get<Dictionary<string, GameDetails>>(apiUrl, "gamepass/games.json", "gamepass_games.json", hours, d => d?.Count > 0);
            foreach (var kv in fresh.Data) all.Data[kv.Key] = kv.Value;
            return new Fetched<Dictionary<string, GameDetails>> { Data = all.Data, Stale = all.Stale || fresh.Stale, Error = all.Error ?? fresh.Error };
        }

        private class Fetched<T>
        {
            public T Data;
            public bool Stale;
            public string Error;
        }

        private Fetched<T> Get<T>(string apiUrl, string path, string cacheName, int hours, Func<T, bool> valid) where T : class
        {
            var cacheFile = Path.Combine(cacheDir, cacheName);
            var etagFile = cacheFile + ".etag";
            var age = File.Exists(cacheFile) ? DateTime.UtcNow - File.GetLastWriteTimeUtc(cacheFile) : TimeSpan.MaxValue;
            if (age < TimeSpan.FromHours(hours))
            {
                var cached = Read<T>(cacheFile);
                if (valid(cached)) return new Fetched<T> { Data = cached };
            }

            try
            {
                var etag = File.Exists(cacheFile) && File.Exists(etagFile) ? File.ReadAllText(etagFile).Trim() : null;
                var download = Download(apiUrl, path, etag);
                if (download.NotModified)
                {
                    var cached = Read<T>(cacheFile);
                    if (valid(cached))
                    {
                        File.SetLastWriteTimeUtc(cacheFile, DateTime.UtcNow); // fresh again for CacheHours
                        return new Fetched<T> { Data = cached };
                    }
                    download = Download(apiUrl, path, null); // copy vanished: fetch in full
                }

                var data = Serialization.FromJson<T>(download.Body);
                if (!valid(data)) throw new Exception($"the API sent an empty {path}");
                Directory.CreateDirectory(cacheDir);
                var tmp = cacheFile + ".tmp";
                File.WriteAllText(tmp, download.Body);
                if (File.Exists(cacheFile)) File.Delete(cacheFile);
                File.Move(tmp, cacheFile);
                if (download.ETag != null) File.WriteAllText(etagFile, download.ETag);
                return new Fetched<T> { Data = data };
            }
            catch (Exception e)
            {
                logger.Error(e, "Game Pass API request failed: " + path);
                var cached = Read<T>(cacheFile);
                return valid(cached)
                    ? new Fetched<T> { Data = cached, Stale = true, Error = Friendly(e) }
                    : new Fetched<T> { Error = Friendly(e) };
            }
        }

        // .NET's own wording ("An error occurred while sending the request") means nothing to a user.
        private static string Friendly(Exception e) =>
            e is HttpRequestException ? "couldn't reach the catalogue server (no internet connection, or the server is down). Try again later." :
            e is System.Threading.Tasks.TaskCanceledException ? "the catalogue server took too long to answer. Try again later." :
            e.Message;

        private class Download_
        {
            public bool NotModified;
            public string Body;
            public string ETag;
        }

        private Download_ Download(string apiUrl, string path, string etag)
        {
            if (!Uri.TryCreate(apiUrl, UriKind.Absolute, out var baseUri) || baseUri.Scheme != Uri.UriSchemeHttps)
                throw new Exception("API URL must be https");

            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            // Compressed transfer: games.json is several MB raw, much less gzipped (.NET Framework doesn't ask for it by default).
            var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate };
            using (var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60), MaxResponseContentBufferSize = MaxResponseBytes })
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
                var request = new HttpRequestMessage(HttpMethod.Get, apiUrl.TrimEnd('/') + "/" + path);
                if (etag != null) request.Headers.TryAddWithoutValidation("If-None-Match", etag);

                var response = http.SendAsync(request).GetAwaiter().GetResult();
                if (response.StatusCode == HttpStatusCode.NotModified)
                    return new Download_ { NotModified = true };
                if ((int)response.StatusCode == 429)
                    throw new Exception("the catalogue API is busy (rate limited); try again in a minute");
                if (response.StatusCode == HttpStatusCode.NotFound)
                    throw new Exception($"the catalogue API has no {path}. Check for a plugin update, or pick another country in the settings.");
                response.EnsureSuccessStatusCode();
                return new Download_
                {
                    Body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult(),
                    ETag = response.Headers.ETag?.ToString(),
                };
            }
        }

        private static T Read<T>(string file) where T : class
        {
            try
            {
                return File.Exists(file) ? Serialization.FromJsonFile<T>(file) : null;
            }
            catch (Exception e)
            {
                logger.Error(e, "Game Pass cache unreadable: " + file);
                return null;
            }
        }
    }
}
