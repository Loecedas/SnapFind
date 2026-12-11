using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace SnapFind.Rapid
{
    public sealed class RapidOcr : IDisposable
    {
        private InferenceSession? _detSession;
        private InferenceSession? _clsSession;
        private InferenceSession? _recSession;
        private string _detInputName = "x";
        private string _clsInputName = "x";
        private string _recInputName = "x";
        private int _recInputHeight = 48;
        private List<string> _keys = new();
        private float[] _detMean = { 127.5f, 127.5f, 127.5f };
        private float[] _detStd = { 127.5f, 127.5f, 127.5f };

        public static SessionOptions GetDefaultSessionOptions(int intraOpNumThreads)
        {
            return new SessionOptions
            {
                IntraOpNumThreads = Math.Max(1, intraOpNumThreads),
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL
            };
        }

        public void InitModels(RapidOcrModelSet modelSet, SessionOptions sessionOptions)
        {
            if (modelSet == null) throw new ArgumentNullException(nameof(modelSet));
            if (sessionOptions == null) throw new ArgumentNullException(nameof(sessionOptions));

            Dispose();

            _detMean = modelSet.DetMean is { Length: 3 } ? modelSet.DetMean : new[] { 127.5f, 127.5f, 127.5f };
            _detStd = modelSet.DetStd is { Length: 3 } ? modelSet.DetStd : new[] { 127.5f, 127.5f, 127.5f };

            _detSession = new InferenceSession(modelSet.DetModelPath, sessionOptions);
            _detInputName = _detSession.InputMetadata.Keys.First();

            if (!string.IsNullOrWhiteSpace(modelSet.ClsModelPath) && File.Exists(modelSet.ClsModelPath))
            {
                _clsSession = new InferenceSession(modelSet.ClsModelPath, sessionOptions);
                _clsInputName = _clsSession.InputMetadata.Keys.First();
            }

            _recSession = new InferenceSession(modelSet.RecModelPath, sessionOptions);
            _recInputName = _recSession.InputMetadata.Keys.First();
            int[] recDims = _recSession.InputMetadata[_recInputName].Dimensions;
            _recInputHeight = recDims.Length >= 3 && recDims[2] > 0 ? recDims[2] : 48;

            _keys = LoadKeys(modelSet.KeysPath);
        }

        public OcrResult Detect(Bitmap bitmap, RapidOcrOptions? options = null, CancellationToken cancellationToken = default)
        {
            if (_detSession == null || _recSession == null)
            {
                throw new InvalidOperationException("RapidOcr models are not initialized.");
            }

            options ??= RapidOcrOptions.Default;
            cancellationToken.ThrowIfCancellationRequested();

            BgraImage src = BgraImage.FromBitmap(bitmap);

            int maxSideLen = Math.Max(options.ImgResize, options.LimitSideLen);
            DenseTensor<float> detTensor = RapidImageOps.PrepareDetTensor(
                src,
                options.Padding,
                maxSideLen,
                _detMean,
                _detStd,
                out _,
                out _,
                out int dstW,
                out int dstH,
                out float ratioW,
                out float ratioH);

            List<TextBox> boxes;
            using (IDisposableReadOnlyCollection<DisposableNamedOnnxValue> detOutputs = _detSession.Run(
                new[] { NamedOnnxValue.CreateFromTensor(_detInputName, detTensor) }))
            {
                Tensor<float> outTensor = detOutputs.First().AsTensor<float>();
                float[] probData = outTensor.ToArray();
                boxes = DbNetPostProcessor.ExtractBoxes(
                    probData,
                    dstW,
                    dstH,
                    src.Width,
                    src.Height,
                    options.Padding,
                    ratioW,
                    ratioH,
                    options.BoxThresh,
                    options.BoxScoreThresh,
                    options.UnClipRatio);
            }

            if (boxes.Count == 0)
            {
                return new OcrResult();
            }

            var results = new TextBlock?[boxes.Count];
            var parallelOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = Math.Max(1, options.RecMaxDegreeOfParallelism),
                CancellationToken = cancellationToken
            };

            Parallel.For(0, boxes.Count, parallelOptions, i =>
            {
                TextBox box = boxes[i];
                BgraImage crop = RapidImageOps.WarpPerspectiveCrop(src, box.Points);

                int angleIndex = 0;
                float angleScore = 1.0f;
                if (options.DoAngle && _clsSession != null)
                {
                    (angleIndex, angleScore) = RunClassifier(crop);
                    if (angleIndex % 2 == 1 && angleScore >= options.ClsThresh)
                    {
                        crop = RapidImageOps.Rotate180(crop);
                    }
                }

                (string text, float[] charScores) = RunRecognizer(crop);
                if (string.IsNullOrWhiteSpace(text)) return;
                if (options.TextScore > 0 && charScores.Length > 0 && charScores.Average() < options.TextScore) return;

                results[i] = new TextBlock
                {
                    BoxPoints = box.Points,
                    BoxScore = box.Score,
                    AngleIndex = angleIndex,
                    AngleScore = angleScore,
                    Text = text,
                    CharScores = charScores
                };
            });

            List<TextBlock> finalBlocks = results
                .Where(b => b != null)
                .Select(b => b!)
                .OrderBy(b => b.BoxPoints.Length > 0 ? b.BoxPoints[0].Y : 0)
                .ThenBy(b => b.BoxPoints.Length > 0 ? b.BoxPoints[0].X : 0)
                .ToList();

            var sb = new StringBuilder();
            foreach (TextBlock block in finalBlocks)
            {
                sb.AppendLine(block.Text);
            }

            return new OcrResult
            {
                TextBlocks = finalBlocks.ToArray(),
                StrRes = sb.ToString()
            };
        }

        private (int Index, float Score) RunClassifier(BgraImage crop)
        {
            if (_clsSession == null) return (0, 1.0f);

            DenseTensor<float> clsTensor = RapidImageOps.PrepareRecTensor(crop, 48, 192);
            using IDisposableReadOnlyCollection<DisposableNamedOnnxValue> outputs = _clsSession.Run(
                new[] { NamedOnnxValue.CreateFromTensor(_clsInputName, clsTensor) });

            Tensor<float> probs = outputs.First().AsTensor<float>();
            int count = (int)probs.Length;
            int bestIdx = 0;
            float bestVal = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                float v = probs.GetValue(i);
                if (v > bestVal)
                {
                    bestVal = v;
                    bestIdx = i;
                }
            }
            return (bestIdx, bestVal);
        }

        private (string Text, float[] Scores) RunRecognizer(BgraImage crop)
        {
            if (_recSession == null) return (string.Empty, Array.Empty<float>());

            DenseTensor<float> recTensor = RapidImageOps.PrepareRecTensor(crop, _recInputHeight);
            using IDisposableReadOnlyCollection<DisposableNamedOnnxValue> outputs = _recSession.Run(
                new[] { NamedOnnxValue.CreateFromTensor(_recInputName, recTensor) });

            Tensor<float> logits = outputs.First().AsTensor<float>();
            ReadOnlySpan<int> dims = logits.Dimensions;
            if (dims.Length != 3) return (string.Empty, Array.Empty<float>());

            int steps = dims[1];
            int vocabSize = dims[2];
            var sb = new StringBuilder();
            var scores = new List<float>();

            int prevIdx = 0;
            for (int t = 0; t < steps; t++)
            {
                int bestIdx = 0;
                float bestVal = float.MinValue;
                for (int c = 0; c < vocabSize; c++)
                {
                    float val = logits[0, t, c];
                    if (val > bestVal)
                    {
                        bestVal = val;
                        bestIdx = c;
                    }
                }

                if (bestIdx > 0 && bestIdx != prevIdx && bestIdx < _keys.Count)
                {
                    sb.Append(_keys[bestIdx]);
                    scores.Add(bestVal);
                }
                prevIdx = bestIdx;
            }

            return (sb.ToString(), scores.ToArray());
        }

        private static List<string> LoadKeys(string keysPath)
        {
            var keys = new List<string> { "#" };
            foreach (string line in File.ReadLines(keysPath, Encoding.UTF8))
            {
                keys.Add(line.TrimEnd('\r', '\n'));
            }
            keys.Add(" ");
            return keys;
        }

        public void Dispose()
        {
            _detSession?.Dispose();
            _detSession = null;
            _clsSession?.Dispose();
            _clsSession = null;
            _recSession?.Dispose();
            _recSession = null;
        }
    }
}
