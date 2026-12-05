# JollySpotifyPlaylistAnalyser
WPF .NET 10 desktop application for identifying repeated Spotify playlist tracks. No third-party NuGet dependencies.

## Setup
1. Open https://developer.spotify.com/dashboard and create a Web API app (development mode requires the app owner to have Premium).
2. Register the exact redirect URI `http://127.0.0.1:53682/callback/` and save. Ensure your account is authorised for the app.
3. Open the csproj in Visual Studio with .NET 10 desktop development installed and run.
4. Paste the Client ID (not the secret), connect, and approve in the browser.
5. Select a playlist and scan, or scan all. Enable across-playlist matching if desired. Export CSV or open a selected track in Spotify.

Exact ID and ISRC matches are prioritised over case-insensitive title/artist matches. Possible matches require manual review; different recordings can share titles. All matching entries including originals are displayed with one-based playlist positions. Episodes and unavailable entries are skipped. The current Spotify API only permits reading owned or collaborative playlist contents; failures are reported. Tokens remain in memory and refresh during the session; only the client ID persists. Tracks are modified only after explicit confirmation. The project has not been compiled or live-tested in this Linux environment. Spotify attribution/logo integration should be completed before distribution.

## Template integration

Version 1.1.0 uses the uploaded JollyTemplateAppCreator non-engine templates, original icon, themes and window commands. Open the root .slnx in Visual Studio. Implicit usings are enabled for the existing Spotify code. No engine is included.

## Version 1.2
Reconnect to grant playlist modification scopes. Tick rows and click Remove Selected. Date Added is local time, unknown if Spotify omits it. CSV includes the date. The current documented API removes by URI, not individual occurrence; partial selection of identical URIs is blocked to protect the retained copy. Use Spotify itself for those cases. Removal is not atomic across playlists; rescan after errors.
