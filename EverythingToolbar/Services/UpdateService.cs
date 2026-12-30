using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace EverythingToolbar.Services
{
    internal sealed record UpdateOffer(Version Version, InstallScope Scope, ReleaseAsset? Installer)
    {
        public bool CanInstall => Scope != InstallScope.None && Installer != null;
    }

    internal sealed record ReleaseAsset(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("size")] long Size,
        [property: JsonPropertyName("digest")] string? Digest,
        [property: JsonPropertyName("browser_download_url")] string DownloadUrl
    );

    internal sealed class UpdateService
    {
        private const string LatestReleaseApiUrl =
            "https://api.github.com/repos/srwi/EverythingToolbar/releases/latest";
        private readonly HttpClient _client;
        public bool IsDeskband { get; }

        public UpdateService(HttpClient client, bool isDeskband)
        {
            _client = client;
            _client.DefaultRequestHeaders.UserAgent.ParseAdd("EverythingToolbar");
            IsDeskband = isDeskband;
            _ = Task.Run(UpdateInstaller.CleanUpOldDownloads);
        }

        // Only a successful check can report that the installed version is current.
        public async Task<UpdateOffer?> CheckAsync(CancellationToken token = default)
        {
            Release release =
                await _client.GetFromJsonAsync<Release>(LatestReleaseApiUrl, token)
                ?? throw new InvalidDataException("Missing release information.");
            Version version = new(release.TagName.TrimStart('v', 'V'));
            if (version <= Assembly.GetExecutingAssembly().GetName().Version)
                return null;

            string architecture = RuntimeInformation.OSArchitecture.ToString();
            ReleaseAsset? installer = release.Assets.FirstOrDefault(asset =>
                asset.Size > 0
                && asset.Digest?.StartsWith("sha256:", StringComparison.Ordinal) == true
                && asset.Name.StartsWith("EverythingToolbar-", StringComparison.OrdinalIgnoreCase)
                && asset.Name.EndsWith($"-{architecture}.exe", StringComparison.OrdinalIgnoreCase)
            );
            return new UpdateOffer(version, InstallationInfo.GetScope(), installer);
        }

        public async Task<UpdateOffer?> InstallAsync(
            UpdateOffer offered,
            IProgress<int> progress,
            Action installing,
            CancellationToken token
        )
        {
            // The host may have been running for days. Only install a freshly confirmed offer.
            UpdateOffer? latest = await CheckAsync(token);
            token.ThrowIfCancellationRequested();
            if (latest is { CanInstall: true } && latest.Version == offered.Version && latest.Scope == offered.Scope)
                await UpdateInstaller.RunAsync(_client, latest, IsDeskband, progress, installing, token);

            return latest;
        }

        private sealed record Release(
            [property: JsonPropertyName("tag_name")] string TagName,
            [property: JsonPropertyName("assets")] ReleaseAsset[] Assets
        );
    }
}
