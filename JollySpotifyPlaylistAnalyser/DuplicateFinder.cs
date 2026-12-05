namespace JollySpotifyPlaylistAnalyser
{
    public sealed record Result(string Match, string Playlist, int Position, string Name, string Artist, string Album, string Duration, string Url, Track Source) : System.ComponentModel.INotifyPropertyChanged
    {
        private bool selected;
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        public bool Selected
        {
            get => selected;
            set
            {
                if (selected == value)
                {
                    return;
                }
                selected = value;
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Selected)));
            }
        }

        public int GroupId { get; set; }
        public string GroupLabel => GroupId == 0 ? "" : GroupId.ToString();
        public int Copies { get; set; }
        public string TrackId => Source.Id;
        public string Isrc => Source.Isrc;
        public string Recommendation { get; set; } = "Unique";
        public DateTime? AddedAt => Source.AddedAt?.LocalDateTime;
    }

    public static class DuplicateFinder
    {
        public static List<Result> Find(IEnumerable<Track> tracks, bool possible, bool across, bool exactOnly)
        {
            var rows = new List<Result>();
            int groupId = 0;
            foreach (var scope in tracks.GroupBy(t => across ? "" : t.PlaylistId))
            {
                var remaining = scope.ToList();
                void AddGroups(Func<Track, string> key, string reason)
                {
                    var groups = remaining.GroupBy(key, StringComparer.Ordinal).Where(g => g.Key.Length > 0 && g.Count() > 1).ToList();
                    foreach (var group in groups)
                    {
                        groupId++;
                        foreach (var track in group)
                        {
                            rows.Add(new Result(reason, track.Playlist, track.Position, track.Name, track.Artist, track.Album, track.Duration, track.Url, track)
                            {
                                GroupId = groupId,
                                Copies = group.Count()
                            });
                            remaining.Remove(track);
                        }
                    }
                }

                AddGroups(TrackKey, "Exact track ID");
                if (!exactOnly)
                {
                    AddGroups(RecordingKey, "Same ISRC");
                    if (possible)
                    {
                        AddGroups(t => string.IsNullOrWhiteSpace(t.Name) || string.IsNullOrWhiteSpace(t.Artist) ? "" : Normalise(t.Name) + "|" + Normalise(t.Artist), "Possible match");
                    }
                }
            }
            return rows;
        }

        public static void AutoSelect(List<Result> rows)
        {
            foreach (var row in rows)
            {
                row.Selected = false;
                row.Recommendation = row.GroupId == 0 ? "Unique" : "Keep / review";
            }

            foreach (var group in rows.Where(r => r.GroupId != 0 && r.Match != "Possible match").GroupBy(r => (r.GroupId, r.Source.PlaylistId)))
            {
                foreach (var row in group.OrderBy(r => r.Source.AddedAt ?? DateTimeOffset.MaxValue).ThenBy(r => r.Position).Skip(1))
                {
                    bool safe = row.Source.Uri.StartsWith("spotify:track:", StringComparison.Ordinal) && rows.Count(r => r.Source.PlaylistId == row.Source.PlaylistId && r.Source.Uri == row.Source.Uri) == 1;
                    row.Recommendation = safe ? "Redundant" : "Remove in Spotify";
                    row.Selected = true;
                }
            }
        }

        private static string TrackKey(Track track)
        {
            return track.Id.Length == 22 && track.Id.All(char.IsAsciiLetterOrDigit) ? track.Id : "";
        }

        private static string RecordingKey(Track track)
        {
            string code = track.Isrc.Trim().ToUpperInvariant();
            if (!System.Text.RegularExpressions.Regex.IsMatch(code, @"^[A-Z]{2}[A-Z0-9]{3}[0-9]{7}$") || string.IsNullOrWhiteSpace(track.Name) || string.IsNullOrWhiteSpace(track.Artist) || track.Milliseconds <= 0)
            {
                return "";
            }
            return code + "|" + Normalise(track.Name) + "|" + Normalise(track.Artist);
        }

        private static string Normalise(string value) => string.Join(" ", value.ToUpperInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
