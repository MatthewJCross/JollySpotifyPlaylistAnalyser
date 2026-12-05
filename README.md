# JollySpotifyPlaylistAnalyser

A Windows desktop application for analysing Spotify playlists, identifying duplicate tracks and helping users keep their music collections organised.

Built using C#, WPF and .NET 10, with the standard JollyTemplateAppCreator dark theme and custom window chrome.

## Features

- Browse accessible Spotify playlists and scan individual playlists or all playlists.
- Display track count, total playing time and distinct artists, including collaborators.
- View duplicate groups or the entire selected playlist.
- Identify exact Spotify track ID matches, matching recordings by ISRC and optional title/artist matches.
- Automatically select redundant confirmed matches while retaining one copy per group per playlist.
- Display date added, playlist position, track, artist, album, duration, match reason, group number, copy count, Spotify ID and ISRC.
- Review and remove selected entries with explicit confirmation and safety checks.
- Compare tracks across playlists without automatically removing cross-playlist-only matches.
- Export visible results to CSV and open tracks in Spotify.
- Securely retain authorisation for silent reconnection.
- View application information through Help > About.

## Requirements

- Windows with the .NET 10 desktop runtime for running a framework-dependent build.
- Visual Studio with .NET desktop development and the .NET 10 SDK for building the solution.
- Spotify account and an authorised Spotify Developer application.
- Internet connection.

The project targets x64 and does not require Jolly2DEngine. Windows DPAPI credential storage uses the `System.Security.Cryptography.ProtectedData` package.

## Spotify configuration

1. Visit the [Spotify Developer Dashboard](https://developer.spotify.com/dashboard).
2. Create a Web API application and name it `JollySpotifyPlaylistAnalyser`.
3. Register this exact redirect URI, including the trailing slash:

   ```text
   http://127.0.0.1:53682/callback/
   ```

4. Save the configuration and ensure your Spotify account is authorised to use the developer application.
5. Copy the Client ID. A client secret is not required.
6. Open `JollySpotifyPlaylistAnalyser.slnx` in Visual Studio, build and run.
7. Enter the Client ID, click **Connect / Refresh** and approve the requested permissions in your browser.

Spotify development-mode eligibility and playlist access depend on Spotify's current API rules. The developer application owner may need Premium; consult the [Spotify developer documentation](https://developer.spotify.com/documentation/web-api) for current requirements.

### Authentication

The application uses OAuth authorisation code flow with PKCE. Refresh tokens are protected with Windows DPAPI for the current Windows user and stored locally under `%LOCALAPPDATA%\JollySpotifyPlaylistAnalyser`. Subsequent connections can refresh silently; browser authorisation is required if credentials are missing or no longer usable.

Requested permissions:

| Scope | Purpose |
| --- | --- |
| `playlist-read-private` | Read private playlists |
| `playlist-read-collaborative` | Read collaborative playlists |
| `playlist-modify-public` | Remove selected entries from editable public playlists |
| `playlist-modify-private` | Remove selected entries from editable private playlists |

## Using the application

1. Select a playlist to view its track count, total duration and distinct artist count.
2. Leave **Exact Spotify ID only** enabled for the strictest scan.
3. Click **Scan selected** or **Scan all**.
4. Review the numbered duplicate groups and automatically checked entries.
5. Enable **Show whole playlist** to inspect unique tracks as well as duplicates.
6. Adjust the removal checkboxes as required, or use **Clear selection**.
7. Use **Remove Selected** to review and confirm a removal, or **Export CSV** to save the visible results.

Statistics cover available music tracks rather than podcast episodes or unavailable entries. Dates are displayed in local time; missing dates appear as unknown.

## Duplicate detection

| Match reason | Meaning | Automatic selection |
| --- | --- | --- |
| Exact track ID | Identical valid, case-sensitive Spotify track ID | Yes |
| Same ISRC | Valid matching recording identifier with matching full title and artist metadata | Yes, when exact-only mode is disabled |
| Possible match | Matching normalised title and artist | No; manual review |

Exact ID matching is enabled by default. To include ISRC matches, disable **Exact Spotify ID only**. To include less certain matches, also enable **Include possible matches by song and artist**.

Groups are disjoint and prioritise exact IDs before ISRC and possible matches. This conservative approach may omit overlapping matches. Different releases, remasters and live recordings should be reviewed carefully; metadata alone is not proof of audio equivalence.

### Understanding duplicate groups

The results include the retained copy as well as the redundant copies. For a confirmed group within a single playlist:

| Total copies | Checked | Retained |
| ---: | ---: | ---: |
| 2 | 1 | 1 |
| 3 | 2 | 1 |
| 4 | 3 | 1 |

The oldest known addition date is retained by default, with playlist position as the tie-breaker. Unknown dates sort last. Unique tracks and possible matches remain unchecked automatically. Cross-playlist comparison does not automatically select a track solely because it exists in another playlist. Copy counts can span multiple playlists when cross-playlist comparison is enabled.

## Safe removal and limitations

**No tracks are deleted automatically during scanning.**

Removal operates on checked, visible rows and requires explicit confirmation. The application checks current playlist contents and snapshots, and prevents removing every entry in a recognised group within a playlist.

Spotify's removal API operates on track URIs. When multiple occurrences share the same URI, partial removal is blocked to avoid deleting the retained copy. These redundant entries are labelled **Remove in Spotify** and must be removed manually using Spotify. Checked entries are therefore not necessarily eligible for API removal.

Playlist access and editing are subject to Spotify permissions and API restrictions. Some playlists may be inaccessible. Removal across multiple playlists is not atomic; rescan after an error or partial operation. Refresh and review results before making further changes.

## Project structure

```text
JollySpotifyPlaylistAnalyser.slnx
JollySpotifyPlaylistAnalyser/
    App.xaml
    MainWindow.xaml
    MainWindow.xaml.cs
    SpotifyClient.cs
    DuplicateFinder.cs
    AboutWindow.xaml
    AboutWindow.xaml.cs
    ViewModels/
    Themes/
        DarkTheme.xaml
        ButtonTheme.xaml
    Resources/
        App.ico
```

`SpotifyClient` handles authentication and Web API communication. `DuplicateFinder` handles matching and automatic selection. `MainWindow` coordinates playlist browsing, statistics, results and removal safeguards. The About dialog retrieves application version information from the assembly.

## Development status

The application is under active development. Source and archive checks have been performed, but Windows compilation and live Spotify API behaviour have not been independently verified in the generation environment.

## Author

**Matthew Cross MSc**  
Jolly application suite

## Disclaimer

This is an independent application using the Spotify Web API. It is not affiliated with or endorsed by Spotify. Spotify names and trademarks belong to their respective owners. Review Spotify's developer terms and branding requirements before distributing the application.
