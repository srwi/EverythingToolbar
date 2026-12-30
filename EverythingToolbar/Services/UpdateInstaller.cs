using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using NLog;

namespace EverythingToolbar.Services
{
    internal static class UpdateInstaller
    {
        private const string InstallerPublisher = "SignPath Foundation";
        private const int SetupCancelledExitCode = 2;
        private static readonly TimeSpan DownloadStallTimeout = TimeSpan.FromSeconds(60);
        private static readonly string DownloadRoot = Path.Combine(Path.GetTempPath(), "EverythingToolbar.Update");
        private static readonly ILogger Logger = ToolbarLogger.GetLogger(nameof(UpdateInstaller));

        public static async Task RunAsync(
            HttpClient client,
            UpdateOffer offer,
            bool isDeskband,
            IProgress<int> progress,
            Action installing,
            CancellationToken token
        )
        {
            if (offer.Installer is not { } installer || offer.Scope == InstallScope.None)
                throw new InvalidOperationException("No installer available.");

            string path = Path.Combine(DownloadRoot, $"EverythingToolbar-Setup-{Guid.NewGuid():N}.exe");
            try
            {
                await Task.Run(() => DownloadAsync(client, installer, path, progress, token), token);
                // Keep the verified file locked until Setup exits or replaces the host.
                await using FileStream file = File.OpenRead(path);
                await Task.Run(() => VerifyAsync(installer, file, offer.Version, token), token);
                token.ThrowIfCancellationRequested();

                installing();
                int exitCode = await RunInstallerAsync(path, offer, isDeskband);
                // A successful installation closes the host. Only declined elevation returns normally.
                if (exitCode != SetupCancelledExitCode)
                    throw new InvalidOperationException($"The installer ended with exit code {exitCode}.");
            }
            finally
            {
                DeleteDownload(path);
            }
        }

        private static async Task DownloadAsync(
            HttpClient client,
            ReleaseAsset installer,
            string path,
            IProgress<int> progress,
            CancellationToken cancellationToken
        )
        {
            using CancellationTokenSource stallCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken
            );
            stallCancellation.CancelAfter(DownloadStallTimeout);
            CancellationToken token = stallCancellation.Token;

            using HttpResponseMessage response = await client.GetAsync(
                installer.DownloadUrl,
                HttpCompletionOption.ResponseHeadersRead,
                token
            );
            response.EnsureSuccessStatusCode();

            await using Stream source = await response.Content.ReadAsStreamAsync(token);
            Directory.CreateDirectory(DownloadRoot);
            await using FileStream target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);

            byte[] buffer = new byte[81920];
            int lastProgress = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, token)) > 0)
            {
                stallCancellation.CancelAfter(DownloadStallTimeout);
                await target.WriteAsync(buffer.AsMemory(0, read), token);

                if (target.Length > installer.Size)
                    break;

                int percent = (int)(target.Length * 100 / installer.Size);
                if (percent != lastProgress)
                {
                    progress.Report(percent);
                    lastProgress = percent;
                }
            }

            if (target.Length != installer.Size)
                throw new InvalidDataException("The downloaded installer does not have the expected size.");
        }

        private static async Task VerifyAsync(
            ReleaseAsset installer,
            FileStream file,
            Version version,
            CancellationToken cancellationToken
        )
        {
            string hash = Convert.ToHexString(await SHA256.HashDataAsync(file, cancellationToken));
            if (!string.Equals(installer.Digest, "sha256:" + hash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The downloaded installer does not match its checksum.");

            if (!Authenticode.IsSignedBy(file.Name, InstallerPublisher))
                throw new InvalidDataException($"The downloaded installer is not signed by {InstallerPublisher}.");
            VerifyProduct(file.Name, version);
        }

        /// <summary>The publisher signs other projects as well, and older versions stay signed.</summary>
        private static void VerifyProduct(string path, Version version)
        {
            FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
            string? productVersion = info.ProductVersion?.Trim();
            if (
                info.ProductName?.Trim() != "EverythingToolbar"
                || (productVersion != $"{version}" && productVersion != $"{version}.0")
            )
                throw new InvalidDataException(
                    $"The downloaded installer is for {info.ProductName?.Trim()} {productVersion}."
                );
        }

        private static async Task<int> RunInstallerAsync(string installerPath, UpdateOffer offer, bool isDeskband)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo(installerPath)
            {
                UseShellExecute = false,
                WorkingDirectory = Environment.SystemDirectory,
                ArgumentList =
                {
                    "/VERYSILENT",
                    "/SUPPRESSMSGBOXES",
                    "/NORESTART",
                    "/NOCLOSEAPPLICATIONS",
                    // Setup asks for elevation by itself when installing for all users
                    offer.Scope == InstallScope.AllUsers
                        ? "/ALLUSERS"
                        : "/CURRENTUSER",
                    isDeskband ? "/mode=deskband" : "/mode=launcher",
                    "/inappupdate=1",
                    $"/updatepid={Environment.ProcessId}",
                    $"/LOG={Path.Combine(Path.GetTempPath(), "EverythingToolbar.Setup.log")}",
                },
            };

            Logger.Info("Installing version {version}.", offer.Version);
            using Process process = Process.Start(startInfo)!;
            await process.WaitForExitAsync();
            return process.ExitCode;
        }

        // Setup terminates its parent on success. Leave recent files from other hosts alone.
        public static void CleanUpOldDownloads()
        {
            try
            {
                if (!Directory.Exists(DownloadRoot))
                    return;

                foreach (string path in Directory.EnumerateFiles(DownloadRoot, "EverythingToolbar-Setup-*.exe"))
                    if (File.GetLastWriteTimeUtc(path) < DateTime.UtcNow.AddDays(-1))
                        DeleteDownload(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Logger.Debug(e, "Failed to enumerate downloaded updates.");
            }
        }

        private static void DeleteDownload(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Logger.Debug(e, "Failed to delete downloaded update.");
            }
        }
    }
}
