using System.IO;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace JollySpotifyPlaylistAnalyser
{
    public sealed record Playlist(string Id, string Name);
    public sealed record Track(string PlaylistId, string Playlist, int Position, string Id, string Name, string Artist, string Album, string Isrc, int Milliseconds, string Url, string Uri, DateTimeOffset? AddedAt)
    {
        public string ArtistKeys { get; init; } = "";
        public string Duration => TimeSpan.FromMilliseconds(Milliseconds).ToString(@"m\:ss");
    }

    public sealed class SpotifyClient
    {
        private readonly HttpClient http = new();
        private string token = "";
        private string refresh = "";
        private string clientId = "";
        private DateTimeOffset expiry;
        public const string Redirect = "http://127.0.0.1:53682/callback/";
        private static string Base64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        public async Task Login(string id)
        {
            if (clientId != id)
            {
                token = "";
                refresh = "";
                expiry = default;
            }

            clientId = id;
            if (token.Length > 0 && expiry > DateTimeOffset.UtcNow)
            {
                return;
            }

            if (refresh.Length == 0)
            {
                try
                {
                    refresh = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(CredentialPath), Encoding.UTF8.GetBytes(id), DataProtectionScope.CurrentUser));
                }
                catch (IOException)
                { 
                }
                catch (CryptographicException) 
                { 
                }
            }

            if (refresh.Length > 0)
            {
                try
                {
                    await Token(new() { ["grant_type"] = "refresh_token", ["refresh_token"] = refresh, ["client_id"] = id });
                    return;
                }
                catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.BadRequest)
                {
                    refresh = "";
                }
            }

            string verifier = Base64(RandomNumberGenerator.GetBytes(48));
            string state = Base64(RandomNumberGenerator.GetBytes(32));
            string challenge = Base64(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
            using var listener = new HttpListener();
            listener.Prefixes.Add(Redirect);
            listener.Start();
            string url = "https://accounts.spotify.com/authorize?response_type=code&client_id=" + Uri.EscapeDataString(id) + "&redirect_uri=" + Uri.EscapeDataString(Redirect) + "&scope=playlist-read-private%20playlist-read-collaborative%20playlist-modify-public%20playlist-modify-private&code_challenge_method=S256&code_challenge=" + challenge + "&state=" + state;
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            var context = await listener.GetContextAsync().WaitAsync(TimeSpan.FromMinutes(3));
            string? code = context.Request.QueryString["code"];
            bool valid = context.Request.QueryString["state"] == state && !string.IsNullOrEmpty(code);
            byte[] body = Encoding.UTF8.GetBytes(valid ? "Authorisation received. Return to the application." : "Authorisation failed. Return to the application.");
            await context.Response.OutputStream.WriteAsync(body);
            context.Response.Close();
            if (!valid)
            {
                throw new InvalidOperationException("Spotify authorisation denied or invalid state.");
            }

            await Token(new() { ["grant_type"] = "authorization_code", ["client_id"] = id, ["code"] = code!, ["redirect_uri"] = Redirect, ["code_verifier"] = verifier });
        }
        private static string CredentialPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JollySpotifyPlaylistAnalyser", "spotify-token.bin");
        private async Task Token(Dictionary<string, string> fields)
        {
            using var response = await http.PostAsync("https://accounts.spotify.com/api/token", new FormUrlEncodedContent(fields));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            response.EnsureSuccessStatusCode();
            token = S(json.RootElement, "access_token");
            string next = S(json.RootElement, "refresh_token");
            if (next.Length > 0)
            {
                refresh = next;
                Directory.CreateDirectory(Path.GetDirectoryName(CredentialPath)!);
                File.WriteAllBytes(CredentialPath, ProtectedData.Protect(Encoding.UTF8.GetBytes(refresh), Encoding.UTF8.GetBytes(clientId), DataProtectionScope.CurrentUser));
            }
            expiry = DateTimeOffset.UtcNow.AddSeconds(N(json.RootElement, "expires_in") - 60);
        }

        private async Task<JsonElement> Get(string url)
        {
            if (expiry <= DateTimeOffset.UtcNow && refresh.Length > 0)
            {
                await Token(new() { ["grant_type"] = "refresh_token", ["refresh_token"] = refresh, ["client_id"] = clientId });
            }

            for (int attempt = 0; ; attempt++)
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.Host != "api.spotify.com")
                {
                    throw new InvalidOperationException("Invalid Spotify API URL.");
                }

                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var response = await http.SendAsync(request);
                if ((int)response.StatusCode == 429 && attempt < 3)
                {
                    await Task.Delay(response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5));
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                {
                    throw new HttpRequestException($"Spotify returned {(int)response.StatusCode}. {await response.Content.ReadAsStringAsync()}");
                }

                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return json.RootElement.Clone();
            }
        }

        private async IAsyncEnumerable<JsonElement> Pages(string url)
        {
            while (url.Length > 0)
            {
                var page = await Get(url);
                foreach (var item in P(page, "items").EnumerateArray())
                {
                    yield return item;
                }

                url = S(page, "next");
            }
        }
        public async Task<List<Playlist>> Playlists()
        {
            var result = new List<Playlist>();
            await foreach (var item in Pages("https://api.spotify.com/v1/me/playlists?limit=50"))
            {
                if (S(item, "id").Length > 0)
                {
                    result.Add(new(S(item, "id"), S(item, "name")));
                }
            }

            return result;
        }
        public async Task<List<Track>> Tracks(Playlist playlist)
        {
            var result = new List<Track>();
            int position = 0;
            await foreach (var entry in Pages($"https://api.spotify.com/v1/playlists/{Uri.EscapeDataString(playlist.Id)}/items?limit=50"))
            {
                position++;
                var item = P(entry, "item");
                if (item.ValueKind != JsonValueKind.Object)
                {
                    item = P(entry, "track");
                }

                if (S(item, "type") != "track")
                {
                    continue;
                }

                var artists = P(item, "artists");
                string artist = artists.ValueKind == JsonValueKind.Array ? string.Join(", ", artists.EnumerateArray().Select(a => S(a, "name"))) : "";
                result.Add(new(playlist.Id, playlist.Name, position, S(item, "id"), S(item, "name"), artist, S(P(item, "album"), "name"), S(P(item, "external_ids"), "isrc"), N(item, "duration_ms"), S(P(item, "external_urls"), "spotify"), S(item, "uri"), DateTimeOffset.TryParse(S(entry, "added_at"), out var added) ? added : null)
                {
                    ArtistKeys = artists.ValueKind == JsonValueKind.Array ? string.Join("\u001f", artists.EnumerateArray().Select(a => S(a, "id").Length > 0 ? "id:" + S(a, "id") : "name:" + S(a, "name")).Where(a => a != "name:")) : ""
                });
            }
            return result;
        }
        public async Task<string> Snapshot(string playlistId)
        {
            var data = await Get($"https://api.spotify.com/v1/playlists/{Uri.EscapeDataString(playlistId)}?fields=snapshot_id");
            string snapshot = S(data, "snapshot_id");
            if (snapshot.Length == 0)
            {
                throw new InvalidOperationException("Missing playlist snapshot.");
            }

            return snapshot;
        }

        public async Task Remove(string playlistId, string snapshot, IEnumerable<string> uris)
        {
            if (expiry <= DateTimeOffset.UtcNow && refresh.Length > 0)
            {
                await Token(new() { ["grant_type"] = "refresh_token", ["refresh_token"] = refresh, ["client_id"] = clientId });
            }

            using var request = new HttpRequestMessage(HttpMethod.Delete, $"https://api.spotify.com/v1/playlists/{Uri.EscapeDataString(playlistId)}/items");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Content = new StringContent(JsonSerializer.Serialize(new { items = uris.Select(uri => new { uri }).ToArray(), snapshot_id = snapshot }), Encoding.UTF8, "application/json");
            using var response = await http.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"Spotify returned {(int)response.StatusCode}. {await response.Content.ReadAsStringAsync()}");
            }
        }

        private static JsonElement P(JsonElement e, string key) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) ? v : default;
        private static string S(JsonElement e, string key) => P(e, key).ValueKind == JsonValueKind.String ? P(e, key).GetString() ?? "" : "";
        private static int N(JsonElement e, string key) => P(e, key).ValueKind == JsonValueKind.Number && P(e, key).TryGetInt32(out int n) ? n : 0;
    }
}
