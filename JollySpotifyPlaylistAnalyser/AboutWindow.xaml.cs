using System.Reflection;
using System.Windows;

namespace JollySpotifyPlaylistAnalyser
{
    public partial class AboutWindow : Window
    {
        public AboutWindow()
        {
            InitializeComponent();
            VersionText.Text = $"Version {ApplicationVersion}";
        }

        public static string ApplicationVersion
        {
            get
            {
                Version? version = typeof(AboutWindow).Assembly.GetName().Version;
                return version?.ToString(3) ?? "Unknown";
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
