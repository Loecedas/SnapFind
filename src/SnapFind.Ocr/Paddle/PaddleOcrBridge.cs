using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;

namespace SnapFind
{
    internal sealed record PaddleRecognitionResult(string Text, List<(OcrBlockInfo Block, float Score)> Blocks);

    internal static class PaddleOcrBridge
    {
        private static readonly object AssemblyLock = new();
        private static Assembly? _assembly;
        private static Type? _engineType;
        private static Type? _configType;
        private static Type? _parameterType;

        public static object CreateEngine(string runtimeDirectory, string model)
        {
            return CreateEngine(runtimeDirectory, model, null, null);
        }

        public static object CreateEngine(string runtimeDirectory, string model, string? recDirectory, string? dictionaryFile)
        {
            string assemblyPath = Path.Combine(runtimeDirectory, "PaddleOCRSharp.dll");
            if (!File.Exists(assemblyPath))
            {
                throw new FileNotFoundException("PaddleOCRSharp.dll is missing.", assemblyPath);
            }

            EnsureTypes(assemblyPath);
            string inferenceDirectory = Path.Combine(runtimeDirectory, "inference");
            string size = string.Equals(model, "PP-OCRv6_tiny", StringComparison.OrdinalIgnoreCase) ? "tiny" : "small";
            string detDirectory = $"PP-OCRv6_{size}_det_infer";
            string recDirectoryName = recDirectory ?? $"PP-OCRv6_{size}_rec_infer";
            string dictFile = dictionaryFile ?? (size == "tiny" ? "ppocrv6_tiny_dict.txt" : "ppocrv6_dict.txt");

            object config = Activator.CreateInstance(_configType!)!;
            SetProperty(config, "det_infer", Path.Combine(inferenceDirectory, detDirectory));
            SetProperty(config, "cls_infer", Path.Combine(inferenceDirectory, "PP-OCRv5_mobile_cls_infer"));
            SetProperty(config, "rec_infer", Path.Combine(inferenceDirectory, recDirectoryName));
            SetProperty(config, "keys", Path.Combine(inferenceDirectory, dictFile));

            object parameters = Activator.CreateInstance(_parameterType!)!;
            SetProperty(parameters, "cpu_math_library_num_threads", Math.Min(4, Environment.ProcessorCount));
            SetProperty(parameters, "enable_mkldnn", true);
            SetProperty(parameters, "cls", false);
            SetProperty(parameters, "det", true);
            SetProperty(parameters, "rec", true);
            SetProperty(parameters, "max_side_len", 960);

            return Activator.CreateInstance(_engineType!, new[] { config, parameters })
                ?? throw new InvalidOperationException("PaddleOCR engine could not be created.");
        }

        public static PaddleRecognitionResult Recognize(object engine, Bitmap bitmap)
        {
            EnsureTypesForEngine(engine);
            MethodInfo detect = _engineType!.GetMethod("DetectText", new[] { typeof(Bitmap) })
                ?? throw new MissingMethodException("PaddleOCRSharp.PaddleOCREngine", "DetectText(Bitmap)");
            object? result = detect.Invoke(engine, new object[] { bitmap });
            if (result == null)
            {
                return new PaddleRecognitionResult(string.Empty, new List<(OcrBlockInfo Block, float Score)>());
            }

            try
            {
                var blocks = ReadBlocks(result);
                string text = blocks.Count > 0
                    ? OcrLayoutEngine.FormatBlocks(blocks.Select(item => item.Block).ToList())
                    : ReadString(result, "Text")?.Trim() ?? string.Empty;
                return new PaddleRecognitionResult(text, blocks);
            }
            finally
            {
                (result as IDisposable)?.Dispose();
            }
        }

        public static void DisposeEngine(object engine)
        {
            try
            {
                if (engine is IDisposable disposable)
                {
                    disposable.Dispose();
                    return;
                }

                engine.GetType().GetMethod("Dispose", Type.EmptyTypes)?.Invoke(engine, null);
            }
            catch
            {
            }
        }

        private static List<(OcrBlockInfo Block, float Score)> ReadBlocks(object result)
        {
            var blocks = new List<(OcrBlockInfo Block, float Score)>();
            object? textBlocks = GetProperty(result, "TextBlocks");
            if (textBlocks is not IEnumerable enumerable)
            {
                return blocks;
            }

            foreach (object? item in enumerable)
            {
                if (item == null)
                {
                    continue;
                }

                var (x, y, width, height) = ReadBounds(GetProperty(item, "BoxPoints"));
                blocks.Add((
                    new OcrBlockInfo
                    {
                        Text = ReadString(item, "Text") ?? string.Empty,
                        X = x,
                        Y = y,
                        Width = width,
                        Height = height
                    },
                    ReadSingle(item, "Score")));
            }

            return blocks;
        }

        private static (double X, double Y, double Width, double Height) ReadBounds(object? points)
        {
            if (points is not IEnumerable enumerable)
            {
                return (0, 0, 0, 0);
            }

            var values = new List<(double X, double Y)>();
            foreach (object? point in enumerable)
            {
                if (point == null)
                {
                    continue;
                }

                values.Add((ReadDouble(point, "X"), ReadDouble(point, "Y")));
            }

            if (values.Count == 0)
            {
                return (0, 0, 0, 0);
            }

            double minX = values.Min(value => value.X);
            double maxX = values.Max(value => value.X);
            double minY = values.Min(value => value.Y);
            double maxY = values.Max(value => value.Y);
            return (minX, minY, Math.Max(0, maxX - minX), Math.Max(0, maxY - minY));
        }

        private static void EnsureTypes(string assemblyPath)
        {
            lock (AssemblyLock)
            {
                if (_assembly != null)
                {
                    return;
                }

                AssemblyName name = AssemblyName.GetAssemblyName(assemblyPath);
                _assembly = AssemblyLoadContext.Default.Assemblies.FirstOrDefault(assembly =>
                    string.Equals(assembly.GetName().Name, name.Name, StringComparison.OrdinalIgnoreCase))
                    ?? AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
                _engineType = FindType("PaddleOCRSharp.PaddleOCREngine");
                _configType = FindType("PaddleOCRSharp.OCRModelConfig");
                _parameterType = FindType("PaddleOCRSharp.OCRParameter");
            }
        }

        private static void EnsureTypesForEngine(object engine)
        {
            Assembly assembly = engine.GetType().Assembly;
            _assembly ??= assembly;
            _engineType ??= assembly.GetType("PaddleOCRSharp.PaddleOCREngine", true);
        }

        private static Type FindType(string fullName)
        {
            return _assembly?.GetType(fullName, false)
                ?? Type.GetType($"{fullName}, PaddleOCRSharp", false)
                ?? throw new TypeLoadException(fullName);
        }

        private static void SetProperty(object target, string name, object value)
        {
            PropertyInfo property = target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)
                ?? throw new MissingMemberException(target.GetType().FullName, name);
            property.SetValue(target, value);
        }

        private static object? GetProperty(object target, string name)
        {
            return target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)?.GetValue(target);
        }

        private static string? ReadString(object target, string name)
        {
            return Convert.ToString(GetProperty(target, name), CultureInfo.InvariantCulture);
        }

        private static float ReadSingle(object target, string name)
        {
            object? value = GetProperty(target, name);
            return value == null ? 0 : Convert.ToSingle(value, CultureInfo.InvariantCulture);
        }

        private static double ReadDouble(object target, string name)
        {
            object? value = GetProperty(target, name);
            return value == null ? 0 : Convert.ToDouble(value, CultureInfo.InvariantCulture);
        }
    }
}
