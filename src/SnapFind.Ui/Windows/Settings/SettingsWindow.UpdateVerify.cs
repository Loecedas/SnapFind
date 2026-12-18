using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SnapFind
{
    public partial class SettingsWindow
    {
        private static bool VerifyFileIntegrity(string filePath)
        {
            if (!File.Exists(filePath)) return false;
            return new FileInfo(filePath).Length >= 1024 * 1024;
        }

        /// <summary>
        /// 下载后真校验：按所选下载源拉 Release 的 SHA256SUMS.txt 比对 SHA-256，
        /// 并用 GitHub Release API 的资产 digest 做第二道校验；不一致 / 无法校验则删除文件、不执行。
        /// </summary>
        private async Task<bool> VerifyDownloadedPackageAsync(string filePath)
        {
            if (!VerifyFileIntegrity(filePath)) return false;

            string fileName = Path.GetFileName(filePath);
            string? sumsUrl = _releaseInfo?.Sha256SumsUrl;
            if (string.IsNullOrWhiteSpace(sumsUrl))
            {
                try { DiagLog.Error("Update", "Release has no checksum information; refusing to install unverified package"); } catch { }
                return false;
            }

            string expected;
            try
            {
                using var client = UpdateHelper.CreateClient(TimeSpan.FromSeconds(15));
                string? sums = await UpdateHelper.TryDownloadTextAsync(
                    client, sumsUrl, CancellationToken.None,
                    ConfigManager.Current.UpdateDownloadSource,
                    ConfigManager.Current.LastGoodUpdateSource);

                if (string.IsNullOrWhiteSpace(sums))
                {
                    try { DiagLog.Error("Update", "Checksum list unavailable; refusing to install unverified package"); } catch { }
                    return false;
                }

                expected = UpdateHelper.FindSha256For(sums, fileName) ?? "";
            }
            catch (Exception ex)
            {
                try { DiagLog.Error("Update", "Checksum verification failed; refusing to install unverified package", ex); } catch { }
                return false;
            }

            if (string.IsNullOrWhiteSpace(expected))
            {
                try { DiagLog.Error("Update", $"No checksum entry for {fileName}; refusing to install unverified package"); } catch { }
                return false;
            }

            string actual = await UpdateHelper.ComputeSha256Async(filePath, CancellationToken.None);
            if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
            {
                try { DiagLog.Error("Update", $"SHA-256 mismatch; expected={expected} actual={actual}"); } catch { }
                try { File.Delete(filePath); } catch { }
                return false;
            }

            // GitHub API 提供的资产摘要（来自元数据源）作为第二道校验，防止镜像同时替换包与 SHA256SUMS.txt。
            string? assetDigest = _releaseInfo?.Assets?
                .FirstOrDefault(a => string.Equals(a.Name, fileName, StringComparison.OrdinalIgnoreCase))?.Digest;
            string expectedDigest = UpdateHelper.NormalizeSha256Digest(assetDigest);
            if (expectedDigest.Length > 0 && !string.Equals(expectedDigest, actual, StringComparison.OrdinalIgnoreCase))
            {
                try { DiagLog.Error("Update", "Release asset digest mismatch; refusing to install"); } catch { }
                try { File.Delete(filePath); } catch { }
                return false;
            }

            try { DiagLog.Info("Update", "SHA-256 verified"); } catch { }
            return true;
        }
    }
}
