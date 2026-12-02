using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading.Tasks;

namespace NWOPC.Services
{
    public sealed class UpdateCheckResult
    {
        public bool IsSuccess { get; set; }
        public bool IsUpdateAvailable { get; set; }
        public bool HasPublishedRelease { get; set; }
        public string CurrentVersion { get; set; }
        public string LatestVersion { get; set; }
        public string ReleaseUrl { get; set; }
        public string ReleaseNotes { get; set; }
        public string ErrorMessage { get; set; }
    }

    public static class UpdateCheckerService
    {
        public const string RepositoryUrl = "https://github.com/ismaillowkey/NWOPC";
        public const string ReleasesPageUrl = "https://github.com/ismaillowkey/NWOPC/releases";
        private const string LatestReleaseApiUrl = "https://api.github.com/repos/ismaillowkey/NWOPC/releases/latest";
        private const string TagsApiUrl = "https://api.github.com/repos/ismaillowkey/NWOPC/tags";

        private static readonly HttpClient _httpClient = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            // Pastikan TLS 1.2 aktif pada .NET Framework 4.7.2 agar permintaan ke GitHub API berhasil
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

            HttpClient client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(8);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("NWOPC/" + AppVersionInfo.VersionString);
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return client;
        }

        public static async Task<UpdateCheckResult> CheckForUpdateAsync()
        {
            UpdateCheckResult result = new UpdateCheckResult();
            result.CurrentVersion = AppVersionInfo.VersionString;
            result.ReleaseUrl = ReleasesPageUrl;

            try
            {
                using (HttpResponseMessage response = await _httpClient.GetAsync(LatestReleaseApiUrl).ConfigureAwait(false))
                {
                    if (response.IsSuccessStatusCode)
                    {
                        string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        GitHubReleaseDto release = DeserializeJson<GitHubReleaseDto>(json);

                        if (release != null && !string.IsNullOrWhiteSpace(release.TagName))
                        {
                            PopulateVersionComparison(result, release.TagName, release.HtmlUrl, release.Body);
                            return result;
                        }
                    }

                    // Jika belum ada GitHub Release (404), coba cek daftar Git Tags sebagai fallback
                    if (response.StatusCode == HttpStatusCode.NotFound)
                    {
                        return await CheckFromTagsFallbackAsync(result).ConfigureAwait(false);
                    }

                    result.IsSuccess = false;
                    result.ErrorMessage = "GitHub returned HTTP " + (int)response.StatusCode + " (" + response.ReasonPhrase + ").";
                    return result;
                }
            }
            catch (TaskCanceledException)
            {
                result.IsSuccess = false;
                result.ErrorMessage = "Connection timed out while checking for updates.";
                return result;
            }
            catch (Exception ex)
            {
                result.IsSuccess = false;
                result.ErrorMessage = ex.Message;
                return result;
            }
        }

        private static async Task<UpdateCheckResult> CheckFromTagsFallbackAsync(UpdateCheckResult result)
        {
            using (HttpResponseMessage tagResponse = await _httpClient.GetAsync(TagsApiUrl).ConfigureAwait(false))
            {
                if (!tagResponse.IsSuccessStatusCode)
                {
                    result.IsSuccess = true;
                    result.HasPublishedRelease = false;
                    result.IsUpdateAvailable = false;
                    result.LatestVersion = result.CurrentVersion;
                    return result;
                }

                string tagJson = await tagResponse.Content.ReadAsStringAsync().ConfigureAwait(false);
                GitHubTagDto[] tags = DeserializeJson<GitHubTagDto[]>(tagJson);

                if (tags == null || tags.Length == 0 || string.IsNullOrWhiteSpace(tags[0].Name))
                {
                    result.IsSuccess = true;
                    result.HasPublishedRelease = false;
                    result.IsUpdateAvailable = false;
                    result.LatestVersion = result.CurrentVersion;
                    return result;
                }

                PopulateVersionComparison(result, tags[0].Name, ReleasesPageUrl, string.Empty);
                return result;
            }
        }

        private static void PopulateVersionComparison(UpdateCheckResult result, string rawTagName, string htmlUrl, string releaseNotes)
        {
            string cleanLatest = NormalizeVersionText(rawTagName);
            Version latestParsed = ParseComparableVersion(cleanLatest);
            Version currentParsed = ParseComparableVersion(AppVersionInfo.VersionString);

            result.IsSuccess = true;
            result.HasPublishedRelease = true;
            result.LatestVersion = cleanLatest;
            result.ReleaseNotes = releaseNotes;

            if (!string.IsNullOrWhiteSpace(htmlUrl))
            {
                result.ReleaseUrl = htmlUrl;
            }
            else
            {
                result.ReleaseUrl = ReleasesPageUrl;
            }

            if (latestParsed != null && currentParsed != null)
            {
                result.IsUpdateAvailable = latestParsed > currentParsed;
            }
            else
            {
                result.IsUpdateAvailable = false;
            }
        }

        private static string NormalizeVersionText(string rawTag)
        {
            if (string.IsNullOrWhiteSpace(rawTag))
            {
                return string.Empty;
            }

            string trimmed = rawTag.Trim();
            if (trimmed.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(1);
            }

            // Buang suffix pre-release seperti -beta atau -rc1 agar bisa dibandingkan secara numerik
            int dashIndex = trimmed.IndexOf('-');
            if (dashIndex > 0)
            {
                trimmed = trimmed.Substring(0, dashIndex);
            }

            return trimmed.Trim();
        }

        private static Version ParseComparableVersion(string versionText)
        {
            if (string.IsNullOrWhiteSpace(versionText))
            {
                return null;
            }

            Version parsed;
            if (!Version.TryParse(versionText, out parsed))
            {
                return null;
            }

            int major = parsed.Major;
            int minor = parsed.Minor;
            int build = 0;
            int revision = 0;

            if (parsed.Build >= 0)
            {
                build = parsed.Build;
            }

            if (parsed.Revision >= 0)
            {
                revision = parsed.Revision;
            }

            return new Version(major, minor, build, revision);
        }

        private static T DeserializeJson<T>(string json) where T : class
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            using (MemoryStream ms = new MemoryStream(bytes))
            {
                return serializer.ReadObject(ms) as T;
            }
        }

        [DataContract]
        private sealed class GitHubReleaseDto
        {
            [DataMember(Name = "tag_name")]
            public string TagName { get; set; }

            [DataMember(Name = "html_url")]
            public string HtmlUrl { get; set; }

            [DataMember(Name = "body")]
            public string Body { get; set; }
        }

        [DataContract]
        private sealed class GitHubTagDto
        {
            [DataMember(Name = "name")]
            public string Name { get; set; }
        }
    }
}
