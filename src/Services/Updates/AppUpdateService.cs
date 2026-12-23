using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;

using VR.WolverineTool.Interfaces;
using VR.WolverineTool.Models.Settings;
using VR.WolverineTool.Models.Updates;

namespace VR.WolverineTool.Services.Updates
{
    public sealed class AppUpdateService : IAppUpdateService, IDisposable
    {
        private const string ReleaseAddress = "https://api.github.com/repos/Dorennor/VR.WolverineTool/releases/latest";
        private const string DownloadAddress = "https://github.com/Dorennor/VR.WolverineTool/releases/download/";
        private const string Uninstaller = "unins000.exe";
        private const int BufferSize = 128 * 1024;

        /// <summary>For an answer, and for each next piece of a download.</summary>
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

        private readonly AppLocations locations;
        private readonly IAppLog log;
        private readonly HttpClient client;

        public AppUpdateService(AppLocations locations, IAppLog log)
            : this(locations, log, new HttpClientHandler())
        {
        }

        internal AppUpdateService(AppLocations locations, IAppLog log, HttpMessageHandler handler)
        {
            this.locations = locations;
            this.log = log;
            this.client = new(handler) { Timeout = Timeout };

            // GitHub answers only clients that name themselves
            this.client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("WolverineTool", null));
        }

        public bool CanInstall => File.Exists(Path.Combine(AppContext.BaseDirectory, Uninstaller));

        public async Task<AppUpdate?> FindAsync(Version current, CancellationToken cancellationToken)
        {
            byte[] answer;

            try
            {
                answer = await this.client.GetByteArrayAsync(new Uri(ReleaseAddress), cancellationToken);
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                throw new HttpRequestException(ex.Message, ex);
            }

            var update = ReleaseReader.Read(answer, DownloadAddress);
            this.log.Write($"app update check: latest release {update.Version}, this is {current}");

            if (update.Version <= current)
                return null;

            return update;
        }

        public async Task<string> DownloadAsync(AppUpdate update, IProgress<int>? progress, CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(this.locations.UpdatesDir);
            var path = Path.Combine(this.locations.UpdatesDir, $"WolverineToolSetup-{update.Version}.exe");
            var isComplete = false;

            try
            {
                await this.DownloadAsync(update.Setup, path, progress, cancellationToken);

                await using (var setup = File.OpenRead(path))
                    await CheckAsync(setup, update, cancellationToken);

                isComplete = true;
                this.log.Write($"app update {update.Version} downloaded");

                return path;
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                throw new HttpRequestException(ex.Message, ex);
            }
            finally
            {
                if (!isComplete)
                    this.DeleteDownloads();
            }
        }

        public bool TryInstall(AppUpdate update, string setupPath)
        {
            try
            {
                // Held open from the check to the start, so that nobody puts another file there: it runs as administrator
                using var setup = new FileStream(setupPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                CheckAsync(setup, update, CancellationToken.None).GetAwaiter().GetResult();
                using var process = Process.Start(CreateStart(setupPath, AppContext.BaseDirectory));
                this.log.Write($"installing app update {update.Version}");

                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
            {
                this.log.Write($"app update {update.Version} could not be installed: {ex.Message}");

                return false;
            }
        }

        public void DeleteDownloads()
        {
            try
            {
                if (Directory.Exists(this.locations.UpdatesDir))
                    Directory.Delete(this.locations.UpdatesDir, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Right after an update the installer may still be closing: next time
                this.log.Write("downloaded installers stay for now: " + ex.Message);
            }
        }

        public void Dispose()
        {
            this.client.Dispose();
        }

        internal static ProcessStartInfo CreateStart(string setupPath, string folder)
        {
            // UPDATE is our own: the installer starts the app when it is done. Through the shell, which asks for administrator rights.
            string[] arguments = ["/SILENT", "/NORESTART", "/UPDATE=1", "/DIR=" + Path.TrimEndingDirectorySeparator(folder)];

            return new(setupPath, arguments) { UseShellExecute = true };
        }

        private static async Task CheckAsync(FileStream setup, AppUpdate update, CancellationToken cancellationToken)
        {
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(setup, cancellationToken).ConfigureAwait(false));

            if (!hash.Equals(update.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new IOException("The downloaded file is damaged.");
        }

        private async Task DownloadAsync(Uri address, string path, IProgress<int>? progress, CancellationToken cancellationToken)
        {
            using var stalled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            stalled.CancelAfter(Timeout);
            using var answer = await this.client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, stalled.Token);
            answer.EnsureSuccessStatusCode();
            var size = answer.Content.Headers.ContentLength;
            await using var source = await answer.Content.ReadAsStreamAsync(stalled.Token);
            await using var target = File.Create(path);
            var buffer = new byte[BufferSize];
            var percent = 0;
            int read;

            while ((read = await source.ReadAsync(buffer, stalled.Token)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), stalled.Token);
                stalled.CancelAfter(Timeout);

                if (size is not > 0 || (int)(target.Length * 100 / size.Value) is var now && now == percent)
                    continue;

                percent = now;
                progress?.Report(percent);
            }
        }
    }
}
