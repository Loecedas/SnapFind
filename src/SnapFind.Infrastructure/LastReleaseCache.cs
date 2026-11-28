using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace SnapFind
{
    public sealed class ReleaseCacheEntry
    {
        public string TagName { get; set; } = "";
        public string Body { get; set; } = "";
        public string DownloadUrl { get; set; } = "";
        public string HtmlUrl { get; set; } = "";
        public string Source { get; set; } = "";
        public long Size { get; set; }
        public DateTimeOffset? PublishedAt { get; set; }
        public DateTime CachedAtUtc { get; set; } = DateTime.UtcNow;

        public GitHubRelease ToRelease()
        {
            return new GitHubRelease
            {
                TagName = TagName,
                Body = Body,
                DownloadUrl = DownloadUrl,
                HtmlUrl = HtmlUrl,
                Source = "cache",
                Size = Size,
                PublishedAt = PublishedAt
            };
        }

        public static ReleaseCacheEntry FromRelease(GitHubRelease release)
        {
            return new ReleaseCacheEntry
            {
                TagName = release.TagName ?? "",
                Body = release.Body ?? "",
                DownloadUrl = release.DownloadUrl ?? "",
                HtmlUrl = release.HtmlUrl ?? "",
                Source = release.Source ?? "",
                Size = release.Size,
                PublishedAt = release.PublishedAt,
                CachedAtUtc = DateTime.UtcNow
            };
        }
    }

    public static class LastReleaseCache
    {
        private static readonly object _ioLock = new object();

        public static string GetCacheFilePath()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            return Path.Combine(baseDir, "cache", "last_release.json");
        }

        public static ReleaseCacheEntry? Load()
        {
            lock (_ioLock)
            {
                try
                {
                    string path = GetCacheFilePath();
                    if (!File.Exists(path))
                    {
                        return null;
                    }

                    string json = File.ReadAllText(path);
                    if (string.IsNullOrWhiteSpace(json))
                    {
                        return null;
                    }

                    return JsonSerializer.Deserialize<ReleaseCacheEntry>(json);
                }
                catch
                {
                    return null;
                }
            }
        }

        public static Task SaveAsync(string tagName, string body) =>
            SaveAsync(new ReleaseCacheEntry { TagName = tagName ?? "", Body = body ?? "" });

        public static Task SaveAsync(GitHubRelease release) =>
            SaveAsync(ReleaseCacheEntry.FromRelease(release));

        private static async Task SaveAsync(ReleaseCacheEntry entry)
        {
            if (string.IsNullOrWhiteSpace(entry.TagName) && string.IsNullOrWhiteSpace(entry.Body))
            {
                return;
            }

            await Task.Run(() =>
            {
                lock (_ioLock)
                {
                    try
                    {
                        string path = GetCacheFilePath();
                        string? dir = Path.GetDirectoryName(path);
                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        {
                            Directory.CreateDirectory(dir);
                        }

                        string json = JsonSerializer.Serialize(entry, new JsonSerializerOptions { WriteIndented = true });
                        string tmpPath = path + ".tmp";
                        File.WriteAllText(tmpPath, json);

                        File.Move(tmpPath, path, overwrite: true);
                    }
                    catch
                    {
                        // Best effort cache; do not fail caller
                    }
                }
            });
        }
    }
}
