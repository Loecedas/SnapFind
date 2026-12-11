using System;

namespace SnapFind
{
    public static partial class PluginManager
    {
        public static void NotifyIdleTrim()
        {
            foreach (LoadedPluginInstance instance in SnapshotLoadedPlugins())
            {
                try
                {
                    instance.Plugin.OnIdleTrim();
                }
                catch (Exception ex)
                {
                    try
                    {
                        DiagLog.Warn("Plugin", $"OnIdleTrim failed for {instance.Manifest.Id}: {ex.Message}");
                    }
                    catch { }
                }
            }
        }
    }
}
