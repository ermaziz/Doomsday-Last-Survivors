using System.Diagnostics;
using System.Net.Http;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using FesticalDoomsday.Client.Services;

namespace FesticalDoomsday.Client.Views;

public partial class WebView2InstallWindow : Window
{
    private readonly bool _forceInstall;

    public WebView2InstallWindow() : this(false)
    {
    }

    public WebView2InstallWindow(bool forceInstall)
    {
        InitializeComponent();
        _forceInstall = forceInstall;
        Opened += (_, _) =>
        {
            if (_forceInstall)
                _ = InstallAsync();
        };
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close();

    private void Install_Click(object? sender, RoutedEventArgs e) => _ = InstallAsync();

    private async Task InstallAsync()
    {
        InstallButton.IsEnabled = false;
        CancelButton.IsEnabled = false;
        MessageText.Text = Localizer.Instance["WebView2Downloading"];
        InstallProgress.IsVisible = true;

        using var installMutex = new Mutex(false, "FesticalDoomsday-WebView2-Installer");
        if (!installMutex.WaitOne(0))
        {
            SetStatus(Localizer.Instance["WebView2AnotherInstall"]);
            CancelButton.IsEnabled = true;
            CancelButton.Content = Localizer.Instance["WebView2Close"];
            return;
        }

        var installerPath = Path.Combine(Path.GetTempPath(), "MicrosoftEdgeWebview2Setup.exe");
        try
        {
            SetStatus(Localizer.Instance["WebView2DownloadEvergreen"]);
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            using var response = await http.GetAsync(
                "https://go.microsoft.com/fwlink/p/?LinkId=2124703",
                HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength;
            await using var source = await response.Content.ReadAsStreamAsync();
            await using var destination = new FileStream(
                installerPath, FileMode.Create, FileAccess.Write, FileShare.None);

            var buffer = new byte[81920];
            long downloaded = 0;
            int read;
            while ((read = await source.ReadAsync(buffer)) > 0)
            {
                await destination.WriteAsync(buffer.AsMemory(0, read));
                downloaded += read;

                if (totalBytes is > 0)
                {
                    var percent = (int)(downloaded * 100 / totalBytes.Value);
                    SetStatus(Localizer.Instance["WebView2DownloadEvergreen"] + $" {percent}%");
                    InstallProgress.IsIndeterminate = false;
                    InstallProgress.Maximum = 100;
                    InstallProgress.Value = percent;
                }
            }

            await destination.FlushAsync();
            await destination.DisposeAsync();

            SetStatus(Localizer.Instance["WebView2Installing"]);
            InstallProgress.IsIndeterminate = true;

            var startInfo = new ProcessStartInfo
            {
                FileName = installerPath,
                Arguments = "/silent /install",
                UseShellExecute = true,
                Verb = "runas"
            };

            using var installer = Process.Start(startInfo);
            if (installer is null)
                throw new InvalidOperationException(Localizer.Instance["WebView2InstallerStartFailed"]);

            await installer.WaitForExitAsync();

            if (Program.IsWebView2RuntimeInstalled())
            {
                Program.WriteDiagnostic("WebView2", "Runtime installed successfully.");
                SetStatus(Localizer.Instance["WebView2Installed"]);
                InstallProgress.IsIndeterminate = false;
                InstallProgress.Value = 100;
                MessageText.Text = Localizer.Instance["WebView2InstallComplete"];
                CancelButton.IsEnabled = true;
                CancelButton.Content = Localizer.Instance["WebView2Close"];
                InstallButton.IsVisible = false;
            }
            else
            {
                throw new InvalidOperationException(Localizer.Instance.Format("WebView2InstallerDetectedFailure", installer.ExitCode));
            }
        }
        catch (Exception exception)
        {
            Program.WriteDiagnostic("WebView2", "Automatic installation failed: " + exception);
            SetStatus(Localizer.Instance.Format("WebView2InstallFailed", exception.Message));
            MessageText.Text = Localizer.Instance["WebView2ManualInstall"];
            InstallProgress.IsVisible = false;
            CancelButton.IsEnabled = true;
            CancelButton.Content = Localizer.Instance["WebView2Close"];
            InstallButton.IsVisible = false;
        }
    }

    private void SetStatus(string status)
    {
        Dispatcher.UIThread.Post(() => StatusText.Text = status);
    }
}
