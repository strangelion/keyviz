using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Keyviz.Models;

namespace Keyviz.Services
{
    public sealed record UpdateCheckResult(
        bool Success,
        bool HasUpdate,
        string CurrentVersion,
        string LatestVersion,
        string? ReleaseUrl,
        string? ReleaseTitle,
        string? ErrorMessage);

    public sealed class UpdateCheckService : IDisposable
    {
        public const string DefaultRepoSlug = "strangelion/keyviz";
        private static readonly TimeSpan AutoCheckInterval = TimeSpan.FromHours(6);
        private static readonly Regex RepoSlugRegex = new Regex(
            @"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$",
            RegexOptions.Compiled);

        private readonly HttpClient _http;
        private bool _disposed;

        public UpdateCheckResult? LastResult { get; private set; }
        public event Action<UpdateCheckResult>? CheckCompleted;

        public UpdateCheckService()
        {
            _http = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(10)
            };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd($"Keyviz-Native/{GetCurrentVersionString()}");
            _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        }

        public static string GetCurrentVersionString()
        {
            var v = Assembly.GetEntryAssembly()?.GetName().Version
                    ?? Assembly.GetExecutingAssembly().GetName().Version;
            if (v == null) return "2.2.8";
            return $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
        }

        public static bool IsValidRepoSlug(string? slug)
        {
            if (string.IsNullOrWhiteSpace(slug)) return false;
            string s = slug.Trim();
            if (s.Contains("..", StringComparison.Ordinal)) return false;
            return RepoSlugRegex.IsMatch(s);
        }

        public static bool ShouldRunAutoCheck(GeneralSettings general, DateTime utcNow)
        {
            if (!general.AutoCheckUpdates) return false;
            if (string.IsNullOrWhiteSpace(general.LastUpdateCheckUtc)) return true;
            if (!DateTime.TryParse(
                    general.LastUpdateCheckUtc,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out var lastUtc))
            {
                return true;
            }
            return utcNow - lastUtc >= AutoCheckInterval;
        }

        public static bool TryParseVersion(string? raw, out Version version)
        {
            version = new Version(0, 0, 0);
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(1);
            }
            int suffixIdx = s.IndexOfAny(new[] { '-', '+' });
            if (suffixIdx >= 0)
            {
                s = s.Substring(0, suffixIdx);
            }
            if (!Version.TryParse(s, out var parsed) || parsed == null)
            {
                return false;
            }
            version = new Version(
                Math.Max(0, parsed.Major),
                Math.Max(0, parsed.Minor),
                Math.Max(0, parsed.Build),
                Math.Max(0, parsed.Revision));
            return true;
        }

        public static int CompareVersions(string? a, string? b)
        {
            bool okA = TryParseVersion(a, out var va);
            bool okB = TryParseVersion(b, out var vb);
            if (!okA && !okB) return 0;
            if (!okA) return -1;
            if (!okB) return 1;
            return va.CompareTo(vb);
        }

        public static UpdateCheckResult ParseGitHubReleaseJson(string json, string currentVersion, string repoSlug)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string tag = root.TryGetProperty("tag_name", out var tagProp) ? (tagProp.GetString() ?? string.Empty) : string.Empty;
            string htmlUrl = root.TryGetProperty("html_url", out var urlProp) ? (urlProp.GetString() ?? string.Empty) : string.Empty;
            string name = root.TryGetProperty("name", out var nameProp) ? (nameProp.GetString() ?? string.Empty) : string.Empty;

            if (string.IsNullOrWhiteSpace(tag))
            {
                return new UpdateCheckResult(false, false, currentVersion, currentVersion, null, null, "发布信息缺少版本号标签。");
            }
            if (string.IsNullOrWhiteSpace(htmlUrl))
            {
                htmlUrl = $"https://github.com/{repoSlug}/releases/tag/{Uri.EscapeDataString(tag)}";
            }

            bool hasUpdate = CompareVersions(currentVersion, tag) < 0;
            return new UpdateCheckResult(true, hasUpdate, currentVersion, tag, htmlUrl, string.IsNullOrWhiteSpace(name) ? tag : name, null);
        }

        public static UpdateCheckResult ParseGitHubTagsJson(string json, string currentVersion, string repoSlug)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0)
            {
                return new UpdateCheckResult(true, false, currentVersion, currentVersion, $"https://github.com/{repoSlug}", null, null);
            }

            var first = root[0];
            string tag = first.TryGetProperty("name", out var nameProp) ? (nameProp.GetString() ?? string.Empty) : string.Empty;
            if (string.IsNullOrWhiteSpace(tag))
            {
                return new UpdateCheckResult(true, false, currentVersion, currentVersion, $"https://github.com/{repoSlug}", null, null);
            }

            bool hasUpdate = CompareVersions(currentVersion, tag) < 0;
            string url = $"https://github.com/{repoSlug}/tags";
            return new UpdateCheckResult(true, hasUpdate, currentVersion, tag, url, tag, null);
        }

        public async Task<UpdateCheckResult> CheckForUpdatesAsync(string? repoSlug, CancellationToken cancellationToken = default)
        {
            string current = GetCurrentVersionString();
            string slug = string.IsNullOrWhiteSpace(repoSlug) ? DefaultRepoSlug : repoSlug.Trim();
            if (!IsValidRepoSlug(slug))
            {
                var invalid = new UpdateCheckResult(false, false, current, current, null, null, "仓库格式无效，应为 owner/repo。");
                Publish(invalid);
                return invalid;
            }

            try
            {
                string releaseApi = $"https://api.github.com/repos/{slug}/releases/latest";
                using var resp = await _http.GetAsync(releaseApi, cancellationToken).ConfigureAwait(false);
                if (resp.StatusCode == HttpStatusCode.NotFound)
                {
                    // Repo has no GitHub Release yet; fall back to latest tag
                    string tagsApi = $"https://api.github.com/repos/{slug}/tags?per_page=1";
                    using var tagResp = await _http.GetAsync(tagsApi, cancellationToken).ConfigureAwait(false);
                    if (!tagResp.IsSuccessStatusCode)
                    {
                        var fail = new UpdateCheckResult(false, false, current, current, null, null, $"检查失败（HTTP {(int)tagResp.StatusCode}）。");
                        Publish(fail);
                        return fail;
                    }
                    string tagsJson = await tagResp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    var tagResult = ParseGitHubTagsJson(tagsJson, current, slug);
                    Publish(tagResult);
                    return tagResult;
                }

                if (!resp.IsSuccessStatusCode)
                {
                    var fail = new UpdateCheckResult(false, false, current, current, null, null, $"检查失败（HTTP {(int)resp.StatusCode}）。");
                    Publish(fail);
                    return fail;
                }

                string json = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                var result = ParseGitHubReleaseJson(json, current, slug);
                Publish(result);
                return result;
            }
            catch (TaskCanceledException)
            {
                var timeout = new UpdateCheckResult(false, false, current, current, null, null, "检查更新超时，请稍后重试。");
                Publish(timeout);
                return timeout;
            }
            catch (Exception ex)
            {
                var err = new UpdateCheckResult(false, false, current, current, null, null, $"检查更新失败：{ex.Message}");
                Publish(err);
                return err;
            }
        }

        private void Publish(UpdateCheckResult result)
        {
            LastResult = result;
            CheckCompleted?.Invoke(result);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _http.Dispose();
        }
    }
}
