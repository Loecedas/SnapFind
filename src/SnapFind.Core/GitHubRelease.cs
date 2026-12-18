namespace SnapFind
{
    /// <summary>GitHub Release 单个附件资产信息。</summary>
    public class GitHubReleaseAsset
    {
        public string Name { get; set; } = "";
        public string DownloadUrl { get; set; } = "";
        public long Size { get; set; }

        /// <summary>GitHub Release API 返回的摘要，格式如 sha256:&lt;hex&gt;；旧数据可能为空。</summary>
        public string Digest { get; set; } = "";
    }

    /// <summary>GitHub Release 的轻量模型（更新检查与发布说明共用）。</summary>
    public class GitHubRelease
    {
        public string TagName { get; set; } = "";
        public string Body { get; set; } = "";
        public string HtmlUrl { get; set; } = "";
        public string DownloadUrl { get; set; } = "";

        /// <summary>Release 里 SHA256SUMS.txt 的下载地址（没有则为空）。</summary>
        public string Sha256SumsUrl { get; set; } = "";

        /// <summary>本次信息的来源：github / gitee / mirror / cache。</summary>
        public string Source { get; set; } = "";
        public System.DateTimeOffset? PublishedAt { get; set; }

        public long Size { get; set; }
        public long DurationMs { get; set; }

        /// <summary>Release 下所有附件资产列表。</summary>
        public System.Collections.Generic.List<GitHubReleaseAsset> Assets { get; set; } = new();
    }
}
