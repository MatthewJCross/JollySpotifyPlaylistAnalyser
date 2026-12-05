using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace JollySpotifyPlaylistAnalyser
{
    public partial class MainWindow : Window
    {
        private readonly SpotifyClient spotify = new();
        private readonly List<Track> tracks = new();
        private List<Result> rows = new();
        private List<Result> visibleRows = new();
        private List<Playlist> playlists = new();
        private bool busy;
        private readonly string settings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JollySpotifyPlaylistAnalyser", "client.txt");
        public MainWindow()
        {
            InitializeComponent();
            StateChanged += MainWindow_StateChanged;
            UpdateWindowButtons();
            if (File.Exists(settings))
            {
                ClientId.Text = File.ReadAllText(settings);
                Loaded += (sender, e) => Connect(sender, e);
            }
        }

        private async Task Run(Func<Task> action)
        {
            if (busy)
            {
                return;
            }
            busy = true;
            MainContent.IsEnabled = false;
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                StatusText.Text = ex.Message;
            }
            finally
            {
                busy = false;
                MainContent.IsEnabled = true;
            }
        }

        private async void Connect(object sender, RoutedEventArgs e) => await Run(async () =>
        {
            string id = ClientId.Text.Trim();
            if (id.Length == 0)
            {
                throw new InvalidOperationException("Enter a Spotify Client ID.");
            }
            StatusText.Text = "Connecting to Spotify…";
            TrackCount.Text = TotalTime.Text = ArtistCount.Text = "—";
            await spotify.Login(id);
            Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
            File.WriteAllText(settings, id);
            playlists = await spotify.Playlists();
            Playlists.ItemsSource = playlists;
            tracks.Clear();
            Analyse();
            StatusText.Text = $"Loaded {playlists.Count} playlists. Select one or scan all.";
            if (playlists.Count > 0)
            {
                Playlists.SelectedIndex = 0;
                await UpdateStatistics();
            }
        });

        private async void PlaylistChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (!busy)
            {
                await Run(async () =>
                {
                    tracks.Clear();
                    Analyse();
                    await UpdateStatistics();
                });
            }
        }

        private async Task UpdateStatistics()
        {
            TrackCount.Text = TotalTime.Text = ArtistCount.Text = "—";
            if (Playlists.SelectedItem is not Playlist playlist)
            {
                return;
            }
            var items = await spotify.Tracks(playlist);
            if (ShowWhole.IsChecked == true && !tracks.Any(t => t.PlaylistId == playlist.Id))
            {
                tracks.Clear();
                tracks.AddRange(items);
                Analyse();
            }
            var duration = TimeSpan.FromMilliseconds(items.Sum(t => (long)t.Milliseconds));
            TrackCount.Text = items.Count.ToString("N0");
            TotalTime.Text = $"{(long)duration.TotalHours}h {duration.Minutes:D2}m {duration.Seconds:D2}s";
            ArtistCount.Text = items.SelectMany(t => t.ArtistKeys.Split('\u001f', StringSplitOptions.RemoveEmptyEntries)).Distinct(StringComparer.Ordinal).Count().ToString("N0");
        }

        private async void ScanSelected(object sender, RoutedEventArgs e)
        {
            if (Playlists.SelectedItem is Playlist playlist)
            {
                await Scan(new[] { playlist });
            }
        }

        private async void ScanAll(object sender, RoutedEventArgs e) => await Scan(playlists);
        private Task Scan(IEnumerable<Playlist> selection) => Run(async () =>
        {
            tracks.Clear();
            var failures = new List<string>();
            foreach (var playlist in selection)
            {
                StatusText.Text = "Reading " + playlist.Name;
                try
                {
                    tracks.AddRange(await spotify.Tracks(playlist));
                }
                catch (Exception ex)
                {
                    failures.Add(playlist.Name + ": " + ex.Message);
                }
            }

            Analyse();
            if (failures.Count > 0)
            {
                StatusText.Text += $" | {failures.Count} playlists failed; results are partial.";
                MessageBox.Show(string.Join("\n", failures), "Skipped playlists");
            }
        });

        private void FilterChanged(object sender, RoutedEventArgs e)
        {
            if (Results != null && !busy)
            {
                Analyse();
            }
        }

        private async void WholeChanged(object sender, RoutedEventArgs e)
        {
            if (busy || Results == null)
            {
                return;
            }

            if (ShowWhole.IsChecked == true && Playlists.SelectedItem is Playlist playlist && !tracks.Any(t => t.PlaylistId == playlist.Id))
            {
                await Scan(new[] { playlist });
                return;
            }

            ApplyView();
        }

        private void Analyse()
        {
            var matches = DuplicateFinder.Find(tracks, Possible.IsChecked == true, Across.IsChecked == true, ExactOnly.IsChecked == true).ToDictionary(r => r.Source);
            rows = tracks.Select(t => matches.TryGetValue(t, out var row) ? row : new Result("Unique", t.Playlist, t.Position, t.Name, t.Artist, t.Album, t.Duration, t.Url, t)).ToList();
            DuplicateFinder.AutoSelect(rows);
            foreach (var row in rows)
            {
                row.PropertyChanged += (sender, e) => UpdateSelection();
            }

            ApplyView();
            StatusText.Text = $"Scanned {tracks.Count} tracks | {matches.Count} matching entries (including originals).";
        }

        private void ApplyView()
        {
            visibleRows = rows.Where(r => ShowWhole.IsChecked == true ? Playlists.SelectedItem is Playlist p && r.Source.PlaylistId == p.Id : r.Match != "Unique").ToList();
            if (ShowWhole.IsChecked != true)
            {
                visibleRows = visibleRows.OrderBy(r => r.GroupId).ThenBy(r => r.Playlist).ThenBy(r => r.Selected).ThenBy(r => r.AddedAt ?? DateTime.MaxValue).ThenBy(r => r.Position).ToList();
            }

            Results.ItemsSource = visibleRows;
            UpdateSelection();
        }

        private void UpdateSelection()
        {
            int manual = visibleRows.Count(r => r.Selected && r.Recommendation == "Remove in Spotify");
            SelectionCount.Text = $"{visibleRows.Where(r => r.GroupId != 0).Select(r => r.GroupId).Distinct().Count()} groups | {visibleRows.Count(r => r.Selected)} selected ({manual} require Spotify)";
        }

        private void ClearSelection(object sender, RoutedEventArgs e)
        {
            foreach (var row in rows)
            {
                row.Selected = false;
            }
        }

        private async void RemoveSelected(object sender, RoutedEventArgs e) => await Run(async () =>
        {
            var selected = visibleRows.Where(r => r.Selected).Select(r => r.Source).ToList();
            if (selected.Count == 0)
            {
                StatusText.Text = "Tick the entries to remove first.";
                return;
            }

            var selectedSet = selected.ToHashSet();
            if (rows.Where(r => r.GroupId != 0).GroupBy(r => (r.GroupId, r.Source.PlaylistId)).Any(g => g.All(r => selectedSet.Contains(r.Source))))
            {
                throw new InvalidOperationException("Keep at least one copy in each duplicate group in each playlist.");
            }

            var plans = selected.GroupBy(t => t.PlaylistId).ToList();
            var snapshots = new Dictionary<string, string>();
            foreach (var plan in plans)
            {
                var playlist = playlists.Single(p => p.Id == plan.Key);
                string snapshot = await spotify.Snapshot(plan.Key);
                var current = await spotify.Tracks(playlist);
                if (snapshot != await spotify.Snapshot(plan.Key) || !current.SequenceEqual(tracks.Where(t => t.PlaylistId == plan.Key)))
                {
                    throw new InvalidOperationException("Playlist changed. Scan again before removing entries.");
                }

                foreach (var group in plan.GroupBy(t => t.Uri))
                {
                    if (!group.Key.StartsWith("spotify:track:", StringComparison.Ordinal) || current.Count(t => t.Uri == group.Key) != group.Count())
                    {
                        throw new InvalidOperationException("Spotify removes by URI and may remove every identical copy. To keep one exact copy, remove the extra occurrence in Spotify itself. No changes made.");
                    }
                }

                snapshots.Add(plan.Key, snapshot);
            }

            string preview = string.Join("\n", selected.Take(15).Select(t => $"{t.Playlist}: {t.Position} - {t.Name} / {t.Artist}"));
            if (selected.Count > 15)
            {
                preview += $"\n... and {selected.Count - 15} more.";
            }

            if (MessageBox.Show(this, $"Remove {selected.Count} entries from {plans.Count} playlists?\n\n{preview}", "Confirm removal", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                foreach (var plan in plans)
                {
                    string snapshot = snapshots[plan.Key];
                    foreach (var batch in plan.Select(t => t.Uri).Distinct().Chunk(100))
                    {
                        if (snapshot != await spotify.Snapshot(plan.Key))
                        {
                            throw new InvalidOperationException("Playlist changed during removal. Scan again.");
                        }

                        await spotify.Remove(plan.Key, snapshot, batch);
                        snapshot = await spotify.Snapshot(plan.Key);
                    }
                }
            }
            finally
            {
                foreach (var plan in plans)
                {
                    tracks.RemoveAll(t => t.PlaylistId == plan.Key);
                }

                Analyse();
                foreach (var plan in plans)
                {
                    tracks.AddRange(await spotify.Tracks(playlists.Single(p => p.Id == plan.Key)));
                    Analyse();
                }
            }
            await UpdateStatistics();
            StatusText.Text = $"Removal completed. {rows.Count(r => r.Match != "Unique")} matching entries remain.";
        });

        private void OpenTrack(object sender, RoutedEventArgs e)
        {
            if (Results.SelectedItem is Result row && Uri.TryCreate(row.Url, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.Host == "open.spotify.com")
            {
                Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            }
        }

        private static string Csv(string value)
        {
            if (value.TrimStart().StartsWith('=') || value.TrimStart().StartsWith('+') || value.TrimStart().StartsWith('-') || value.TrimStart().StartsWith('@'))
            {
                value = "'" + value;
            }

            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        private void Export(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog { Filter = "CSV files|*.csv", FileName = "duplicates.csv" };
            if (dialog.ShowDialog() != true)
            {
                return;
            }

            try
            {
                File.WriteAllLines(dialog.FileName, new[] { "Match,Playlist,Position,Track,Artist,Album,Duration,Date Added,Spotify URL" }.Concat(visibleRows.Select(r => string.Join(",", new[] { r.Match, r.Playlist, r.Position.ToString(), r.Name, r.Artist, r.Album, r.Duration, r.AddedAt?.ToString("yyyy-MM-dd HH:mm:ss") ?? "", r.Url }.Select(Csv)))), new System.Text.UTF8Encoding(true));
                StatusText.Text = "Report exported.";
            }
            catch (Exception ex)
            {
                StatusText.Text = ex.Message;
            }
        }

        private void About(object sender, RoutedEventArgs e)
        {
            AboutWindow window = new AboutWindow();
            window.Owner = this;
            window.ShowDialog();
        }

        #region Window Commands
        private void CommandBinding_CanExecute(object sender, CanExecuteRoutedEventArgs e)
        {
            e.CanExecute = true;
            e.Handled = true;
        }

        private void CommandBinding_Executed_Close(object sender, ExecutedRoutedEventArgs e)
        {
            SystemCommands.CloseWindow(this);
        }

        private void CommandBinding_Executed_Minimize(object sender, ExecutedRoutedEventArgs e)
        {
            SystemCommands.MinimizeWindow(this);
        }

        private void CommandBinding_Executed_Maximize(object sender, ExecutedRoutedEventArgs e)
        {
            SystemCommands.MaximizeWindow(this);
        }

        private void CommandBinding_Executed_Restore(object sender, ExecutedRoutedEventArgs e)
        {
            SystemCommands.RestoreWindow(this);
        }
        #endregion

        #region Window State
        private void MainWindow_StateChanged(object? sender, EventArgs e)
        {
            UpdateWindowButtons();
        }

        private void UpdateWindowButtons()
        {
            if (WindowState == WindowState.Maximized)
            {
                MaximizeButton.Visibility = Visibility.Collapsed;
                RestoreButton.Visibility = Visibility.Visible;
            }
            else
            {
                MaximizeButton.Visibility = Visibility.Visible;
                RestoreButton.Visibility = Visibility.Collapsed;
            }
        }
        #endregion

        #region Status Bar
        public void SetStatus(string message)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.Invoke(() => SetStatus(message));
                return;
            }

            StatusText.Text = message;
        }
        #endregion
    }
}
