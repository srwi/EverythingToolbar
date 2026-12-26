using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using EverythingToolbar.Properties;
using NLog;

namespace EverythingToolbar.Services
{
    public enum UpdateState
    {
        None,
        Available,
        Downloading,
        Installing,
        Failed,
    }

    /// <summary>
    /// Finds new releases on GitHub and installs them on request. Shared by the search window and the settings,
    /// so both show the same progress. Must be used from the UI thread.
    /// </summary>
    public sealed partial class UpdateService : ObservableObject
    {
        private const string LatestReleaseApiUrl =
            "https://api.github.com/repos/srwi/EverythingToolbar/releases/latest";
        private const string LatestReleaseUrl = "https://github.com/srwi/EverythingToolbar/releases/latest";

        // See CODE_SIGNING.md
        private const string InstallerPublisher = "SignPath Foundation";

        private const string DigestPrefix = "sha256:";

        // Setup was cancelled before it changed anything, which in a silent installation means that the elevation
        // prompt was declined.
        private const int SetupCancelledExitCode = 2;

        private static readonly TimeSpan DownloadStallTimeout = TimeSpan.FromSeconds(60);
        private static readonly string DownloadRoot = Path.Combine(Path.GetTempPath(), "EverythingToolbar.Update");
        private static readonly ILogger Logger = ToolbarLogger.GetLogger<UpdateService>();
        private static readonly HttpClient HttpClient = new();

        // The deskband is hosted by Explorer, which has no WPF application
        private static bool IsDeskband => System.Windows.Application.Current == null;

        private ReleaseAsset? _installer;
        private InstallScope _installScope;
        private int _lastLookup;
        private CancellationTokenSource? _downloadCancellation;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(StatusText))]
        private UpdateState _state;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(StatusText))]
        private int _downloadProgress;

        /// <summary>The newer version that was found, or null.</summary>
        public Version? LatestVersion { get; private set; }

        /// <summary>
        /// Whether the update can be installed from within the app. Otherwise the user has to get it from the
        /// release page.
        /// </summary>
        public bool CanInstall => _installer != null && _installScope != InstallScope.None;

        public string StatusText =>
            State switch
            {
                UpdateState.Available when CanInstall && IsDeskband =>
                    $"{Resources.UpdateBannerText} {LatestVersion}\n{Resources.UpdateRestartsExplorer}",
                UpdateState.Available => $"{Resources.UpdateBannerText} {LatestVersion}",
                UpdateState.Downloading => Resources.UpdateDownloading.Replace("{progress}", $"{DownloadProgress}"),
                UpdateState.Installing => Resources.UpdateInstalling,
                UpdateState.Failed => Resources.UpdateFailed,
                _ => "",
            };

        static UpdateService()
        {
            HttpClient.DefaultRequestHeaders.UserAgent.ParseAdd("EverythingToolbar");
        }

        public UpdateService()
        {
            // The installer that updated to the running version could not be deleted while it was in use.
            DeleteDownloads(DownloadRoot);
        }

        public void OpenReleasePage()
        {
            // Getting the update manually is the way out after a failure, so offer to skip it again.
            if (State == UpdateState.Failed)
                State = UpdateState.Available;

            Process.Start(new ProcessStartInfo(LatestReleaseUrl) { UseShellExecute = true });
        }

        public async Task CheckForUpdateAsync()
        {
            if (State is UpdateState.Downloading or UpdateState.Installing)
                return;

            var lookup = ++_lastLookup;
            var release = await GetLatestReleaseAsync(CancellationToken.None);

            // Ignore the result if another check or an installation was started in the meantime
            if (release != null && lookup == _lastLookup)
            {
                SetRelease(release);
                State = LatestVersion != null ? UpdateState.Available : UpdateState.None;
            }
        }

        private void SetRelease(Release release)
        {
            _installer = release.IsNewer ? release.FindInstaller() : null;
            _installScope = InstallationInfo.GetScope();
            LatestVersion = release.IsNewer ? release.Version : null;

            // The state stays the same if another version was available before
            OnPropertyChanged(nameof(CanInstall));
            OnPropertyChanged(nameof(StatusText));
        }

        private static async Task<Release?> GetLatestReleaseAsync(CancellationToken cancellationToken)
        {
            try
            {
                var json = await HttpClient.GetStringAsync(LatestReleaseApiUrl, cancellationToken);
                var release = JsonSerializer.Deserialize<Release>(json);
                if (release != null)
                    release.Version = new Version(release.TagName.TrimStart('v', 'V'));

                return release;
            }
            catch (Exception e)
            {
                Logger.Info(e, "Failed to get latest release version.");
                return null;
            }
        }

        /// <summary>
        /// Downloads the installer and runs it silently. When everything goes well this never returns, because the
        /// installer ends the process hosting EverythingToolbar and starts it again afterwards.
        /// </summary>
        public async Task DownloadAndInstallAsync()
        {
            if (!CanInstall || State is not (UpdateState.Available or UpdateState.Failed))
                return;

            using var cancellation = new CancellationTokenSource();
            _downloadCancellation = cancellation;
            var directory = Path.Combine(DownloadRoot, Path.GetRandomFileName());

            try
            {
                _lastLookup++;
                DownloadProgress = 0;
                State = UpdateState.Downloading;

                if (!await RefreshReleaseAsync(cancellation.Token))
                    return;

                var installerPath = Path.Combine(directory, "EverythingToolbar-Setup.exe");
                await DownloadAsync(_installer!, installerPath, cancellation.Token);

                // Keep the file open so that it cannot be replaced between being verified and being run.
                await using var installerFile = new FileStream(
                    installerPath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read
                );
                await VerifyAsync(_installer!, installerFile, cancellation.Token);
                VerifyProduct(installerPath, LatestVersion!);
                cancellation.Token.ThrowIfCancellationRequested();

                State = UpdateState.Installing;
                var exitCode = await RunInstallerAsync(installerPath);

                if (exitCode != SetupCancelledExitCode)
                    throw new InvalidOperationException($"The installer ended with exit code {exitCode}.");

                State = UpdateState.Available;
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                State = UpdateState.Available;
            }
            catch (Exception e)
            {
                Logger.Error(e, "Failed to update to version {version}.", LatestVersion);
                State = UpdateState.Failed;
            }
            finally
            {
                _downloadCancellation = null;
                DeleteDownloads(directory);
            }
        }

        /// <summary>
        /// The release was found when the app started, which can be a long time ago. Returns false if the offer
        /// changed, so that only the version the user agreed to gets installed.
        /// </summary>
        private async Task<bool> RefreshReleaseAsync(CancellationToken cancellationToken)
        {
            var release = await GetLatestReleaseAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (release == null)
                return true;

            var offeredVersion = LatestVersion;
            SetRelease(release);
            if (CanInstall && LatestVersion == offeredVersion)
                return true;

            State = LatestVersion != null ? UpdateState.Available : UpdateState.None;
            return false;
        }

        public void CancelDownload()
        {
            if (State == UpdateState.Downloading)
                _downloadCancellation?.Cancel();
        }

        private async Task DownloadAsync(ReleaseAsset installer, string path, CancellationToken cancellationToken)
        {
            using var stallCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            stallCancellation.CancelAfter(DownloadStallTimeout);
            var token = stallCancellation.Token;

            using var response = await HttpClient.GetAsync(
                installer.DownloadUrl,
                HttpCompletionOption.ResponseHeadersRead,
                token
            );
            response.EnsureSuccessStatusCode();

            await using var source = await response.Content.ReadAsStreamAsync(token);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);

            var buffer = new byte[81920];
            int read;
            while ((read = await source.ReadAsync(buffer, token)) > 0)
            {
                stallCancellation.CancelAfter(DownloadStallTimeout);
                await target.WriteAsync(buffer.AsMemory(0, read), token);

                if (target.Length > installer.Size)
                    break;

                DownloadProgress = (int)(target.Length * 100 / installer.Size);
            }

            if (target.Length != installer.Size)
                throw new InvalidDataException("The downloaded installer does not have the expected size.");
        }

        private static async Task VerifyAsync(
            ReleaseAsset installer,
            FileStream file,
            CancellationToken cancellationToken
        )
        {
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(file, cancellationToken));
            if (!string.Equals(installer.Digest, DigestPrefix + hash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The downloaded installer does not match its checksum.");

            if (!await Task.Run(() => Authenticode.IsSignedBy(file.Name, InstallerPublisher), cancellationToken))
                throw new InvalidDataException($"The downloaded installer is not signed by {InstallerPublisher}.");
        }

        /// <summary>The publisher signs other projects as well, and older versions stay signed.</summary>
        private static void VerifyProduct(string path, Version version)
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            var productVersion = info.ProductVersion?.Trim();
            if (
                info.ProductName?.Trim() != "EverythingToolbar"
                || (productVersion != $"{version}" && productVersion != $"{version}.0")
            )
                throw new InvalidDataException(
                    $"The downloaded installer is for {info.ProductName?.Trim()} {productVersion}."
                );
        }

        private async Task<int> RunInstallerAsync(string installerPath)
        {
            var startInfo = new ProcessStartInfo(installerPath)
            {
                UseShellExecute = false,
                WorkingDirectory = Environment.SystemDirectory,
                ArgumentList =
                {
                    "/VERYSILENT",
                    "/SUPPRESSMSGBOXES",
                    "/NORESTART",
                    // Setup asks for elevation by itself when installing for all users
                    _installScope == InstallScope.AllUsers
                        ? "/ALLUSERS"
                        : "/CURRENTUSER",
                    IsDeskband ? "/mode=deskband" : "/mode=launcher",
                    "/inappupdate=1",
                    $"/LOG={Path.Combine(Path.GetTempPath(), "EverythingToolbar.Setup.log")}",
                },
            };

            Logger.Info("Installing version {version}.", LatestVersion);
            using var process = Process.Start(startInfo)!;
            await process.WaitForExitAsync();
            return process.ExitCode;
        }

        private static void DeleteDownloads(string directory)
        {
            try
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Logger.Debug(e, "Failed to delete downloaded updates.");
            }
        }

        private sealed class Release
        {
            [JsonPropertyName("tag_name")]
            public string TagName { get; set; } = "";

            [JsonPropertyName("assets")]
            public ReleaseAsset[] Assets { get; set; } = [];

            [JsonIgnore]
            public Version Version { get; set; } = new();

            [JsonIgnore]
            public bool IsNewer => Assembly.GetExecutingAssembly().GetName().Version?.CompareTo(Version) < 0;

            public ReleaseAsset? FindInstaller()
            {
                // The installer refuses to run on a different architecture than the one it was built for.
                var architecture = RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant();
                return Assets.FirstOrDefault(asset =>
                    asset.Size > 0
                    && asset.Digest?.StartsWith(DigestPrefix, StringComparison.Ordinal) == true
                    && asset.Name.StartsWith("EverythingToolbar-", StringComparison.OrdinalIgnoreCase)
                    && asset.Name.EndsWith($"-{architecture}.exe", StringComparison.OrdinalIgnoreCase)
                );
            }
        }

        private sealed class ReleaseAsset
        {
            [JsonPropertyName("name")]
            public string Name { get; set; } = "";

            [JsonPropertyName("size")]
            public long Size { get; set; }

            [JsonPropertyName("digest")]
            public string? Digest { get; set; }

            [JsonPropertyName("browser_download_url")]
            public string DownloadUrl { get; set; } = "";
        }
    }
}
