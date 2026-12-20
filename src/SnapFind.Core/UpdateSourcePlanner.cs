using System;
using System.Collections.Generic;

namespace SnapFind
{
    /// <summary>
    /// 更新源选择策略（纯逻辑，便于单测）：
    /// - official：只访问 GitHub；
    /// - mirror：镜像优先，GitHub 兜底；
    /// - auto：记住的上次成功源优先；无记忆时 GitHub → 加速镜像。
    /// 不做 IP 地区探测。
    /// </summary>
    public static class UpdateSourcePlanner
    {
        public const string GitHub = "github";
        public const string Mirror = "mirror";

        public static IReadOnlyList<string> BuildOrder(string? endpoint, string? lastGoodSource)
        {
            string mode = (endpoint ?? "auto").Trim().ToLowerInvariant();
            string last = (lastGoodSource ?? "").Trim().ToLowerInvariant();
            if (last != GitHub && last != Mirror) last = "";

            if (mode == "official") return new[] { GitHub };
            if (mode == "mirror") return new[] { Mirror, GitHub };

            var order = new List<string>(2);
            if (last.Length > 0)
            {
                order.Add(last);
            }

            foreach (string source in new[] { GitHub, Mirror })
            {
                if (!order.Contains(source)) order.Add(source);
            }

            return order;
        }
    }
}
