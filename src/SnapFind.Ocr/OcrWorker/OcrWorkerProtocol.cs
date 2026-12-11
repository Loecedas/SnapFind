using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SnapFind.OcrWorker
{
    internal sealed class WorkerRequest
    {
        [JsonPropertyName("warmup")]
        public bool Warmup { get; set; }

        [JsonPropertyName("image")]
        public string? ImagePath { get; set; }

        [JsonPropertyName("mmf")]
        public string? MemoryMapName { get; set; }

        [JsonPropertyName("w")]
        public int Width { get; set; }

        [JsonPropertyName("h")]
        public int Height { get; set; }

        [JsonPropertyName("stride")]
        public int Stride { get; set; }

        [JsonPropertyName("bytes")]
        public long ByteLength { get; set; }
    }

    internal sealed class WorkerBlockDto
    {
        [JsonPropertyName("text")] public string Text { get; set; } = "";
        [JsonPropertyName("x")] public double X { get; set; }
        [JsonPropertyName("y")] public double Y { get; set; }
        [JsonPropertyName("w")] public double Width { get; set; }
        [JsonPropertyName("h")] public double Height { get; set; }
        [JsonPropertyName("score")] public float Score { get; set; }
    }

    internal sealed class WorkerResponse
    {
        [JsonPropertyName("ok")] public bool Ok { get; set; }
        [JsonPropertyName("error")] public string? Error { get; set; }
        [JsonPropertyName("text")] public string? Text { get; set; }
        [JsonPropertyName("ms")] public long ElapsedMs { get; set; }
        [JsonPropertyName("blocks")] public List<WorkerBlockDto>? Blocks { get; set; }
    }

    internal static class WorkerJson
    {
        internal static readonly JsonSerializerOptions Options = new()
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };

        internal static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

        internal static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);
    }
}
