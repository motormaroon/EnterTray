using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

internal sealed class UpdateRelease
{
    private const string Repository = "https://github.com/motormaroon/MouseReturn";
    private const string LatestRelease = "https://api.github.com/repos/motormaroon/MouseReturn/releases/latest";
    // Matches ProductId in installer/MouseReturn.iss, which keeps its Enter Tray id so installs upgrade in place.
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\EnterTray-3F6C2B1E-8A4D-4E57-9C0B-6D2E1A7F5B93_is1";
    private const string DigestPrefix = "sha256:";
    private const int MaxInstallerBytes = 32 * 1024 * 1024;
    private readonly Asset installer;

    private UpdateRelease(Version version, Asset installer)
    {
        Version = version;
        this.installer = installer;
    }

    internal Version Version { get; private set; }
    internal string PageUrl { get { return Repository + "/releases/tag/v" + Version; } }
    internal bool CanInstall { get { return installer != null; } }

    internal bool IsNewerThan(Version current)
    {
        // The release tag has three components and the assembly version has four.
        return Version > new Version(current.Major, current.Minor, current.Build);
    }

    internal static async Task<UpdateRelease> GetLatest()
    {
        using (HttpClient client = CreateClient())
        {
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return Parse(await client.GetStringAsync(LatestRelease).ConfigureAwait(false));
        }
    }

    internal static UpdateRelease Parse(string json)
    {
        Release release = new JavaScriptSerializer().Deserialize<Release>(json);
        Version version;
        if (release == null || release.draft || release.prerelease || release.tag_name == null
            || !release.tag_name.StartsWith("v", StringComparison.Ordinal)
            || !System.Version.TryParse(release.tag_name.Substring(1), out version)
            || version.Build < 0 || version.Revision >= 0 || release.tag_name != "v" + version)
            throw new InvalidDataException("GitHub did not return a valid stable release.");

        string name = "MouseReturn-Setup-" + version + ".exe";
        string url = Repository + "/releases/download/" + release.tag_name + "/" + name;
        Asset installer = Array.Find(release.assets ?? new Asset[0], asset =>
            asset != null && asset.name == name && asset.browser_download_url == url
            && asset.size > 0 && asset.size <= MaxInstallerBytes
            && asset.digest != null && asset.digest.StartsWith(DigestPrefix, StringComparison.Ordinal)
            && asset.digest.Length == DigestPrefix.Length + 64);
        return new UpdateRelease(version, installer);
    }

    internal static string GetInstalledDirectory(string executable)
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(UninstallKey))
            {
                string directory = key == null ? null : key.GetValue("InstallLocation") as string;
                if (string.IsNullOrWhiteSpace(directory))
                    return null;

                string installedExe = Path.GetFullPath(Path.Combine(directory, "MouseReturn.exe"));
                return string.Equals(installedExe, Path.GetFullPath(executable), StringComparison.OrdinalIgnoreCase)
                    ? Path.GetDirectoryName(installedExe) : null;
            }
        }
        catch (Exception error)
        {
            if (!(error is ArgumentException) && !(error is NotSupportedException) && !(error is IOException)
                && !(error is UnauthorizedAccessException) && !(error is SecurityException))
                throw;
            return null;
        }
    }

    internal async Task<string> DownloadInstaller()
    {
        byte[] bytes;
        using (HttpClient client = CreateClient())
        using (HttpResponseMessage response = await client.GetAsync(installer.browser_download_url).ConfigureAwait(false))
        {
            response.EnsureSuccessStatusCode();
            if (response.RequestMessage.RequestUri.Scheme != Uri.UriSchemeHttps)
                throw new InvalidDataException("The installer download did not use HTTPS.");
            bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        }

        using (SHA256 sha256 = SHA256.Create())
        {
            string digest = DigestPrefix + BitConverter.ToString(sha256.ComputeHash(bytes)).Replace("-", "");
            if (bytes.Length != installer.size || !string.Equals(digest, installer.digest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The installer did not match the GitHub release checksum.");
        }

        string path = Path.Combine(Path.GetTempPath(), "MouseReturn-Update-" + Guid.NewGuid().ToString("N") + ".exe");
        using (FileStream file = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            await file.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
        return path;
    }

    internal static Process StartInstaller(string installerPath, string installedDirectory)
    {
        var setupInfo = new ProcessStartInfo(installerPath, "/SILENT /NORESTART /SP- /DIR=\"" + installedDirectory + "\"")
        {
            UseShellExecute = false
        };
        return Process.Start(setupInfo);
    }

    private static HttpClient CreateClient()
    {
        // The inbox compiler's framework defaults can predate TLS 1.2.
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = MaxInstallerBytes };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MouseReturn");
        return client;
    }

    private sealed class Release
    {
        public string tag_name { get; set; }
        public bool draft { get; set; }
        public bool prerelease { get; set; }
        public Asset[] assets { get; set; }
    }

    private sealed class Asset
    {
        public string name { get; set; }
        public string browser_download_url { get; set; }
        public int size { get; set; }
        public string digest { get; set; }
    }
}
