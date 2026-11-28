namespace SnapFind.Plugin.Abstractions;

public enum LogLevel
{
    Debug,
    Info,
    Warn,
    Error
}

/// <summary>默认的空订阅句柄（旧宿主/未订阅时使用）。</summary>
public sealed class NoopDisposable : IDisposable
{
    public static readonly NoopDisposable Instance = new();
    private NoopDisposable() { }
    public void Dispose() { }
}
