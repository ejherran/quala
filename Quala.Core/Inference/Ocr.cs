// SPDX-License-Identifier: GPL-3.0-or-later
using System.Numerics.Tensors;
using System.Text;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace Quala.Core;

public record Line(SKRectI Box, string Text, float Confidence);

public sealed class Ocr : IDisposable
{
    readonly InferenceSession detector;
    readonly InferenceSession reader;
    readonly string[] alphabet;

    public Ocr() : this(CancellationToken.None) { }

    internal Ocr(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        reader = Models.Open("en_PP-OCRv5_rec_mobile.onnx");
        try
        {
            token.ThrowIfCancellationRequested();
            string keys = reader.ModelMetadata.CustomMetadataMap["character"];
            alphabet = ["", .. keys.TrimEnd('\n').Split('\n'), " "];
            detector = Models.Open("ch_PP-OCRv5_det_mobile.onnx");
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    // Paddle's mobile models expect planar BGR, normalized to [-1,1].
    // Fill an ORT-owned input directly. Only a scaled crop is materialized,
    // and the source image is shared across detection and all recognized rows.
    static IDisposableReadOnlyCollection<OrtValue> Run(InferenceSession model, SKImage image,
        SKRectI crop, int width, int height, RunOptions options, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var scaled = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using (var canvas = new SKCanvas(scaled))
            canvas.DrawImage(image, crop, SKRect.Create(width, height), new SKSamplingOptions(SKCubicResampler.Mitchell));
        int size = width * height;
        var bytes = scaled.GetPixelSpan();
        using var input = OrtValue.CreateAllocatedTensorValue(OrtAllocator.DefaultInstance, TensorElementType.Float,
            [1, 3, height, width]);
        var data = input.GetTensorMutableDataAsSpan<float>();
        for (int i = 0; i < size; i++)
        {
            data[i] = bytes[4 * i] / 127.5f - 1f;
            data[size + i] = bytes[4 * i + 1] / 127.5f - 1f;
            data[2 * size + i] = bytes[4 * i + 2] / 127.5f - 1f;
        }
        token.ThrowIfCancellationRequested();
        // Terminate only this run, never the shared model. The next capture
        // gets fresh options even when it follows a cancelled large page.
        using var registration = token.UnsafeRegister(static state => ((RunOptions)state!).Terminate = true, options);
        try { return model.Run(options, model.InputNames, [input], model.OutputNames); }
        catch (OnnxRuntimeException) when (token.IsCancellationRequested)
        {
            throw new OperationCanceledException(token);
        }
    }

    public List<SKRectI> Detect(SKBitmap frame)
    {
        using var image = SKImage.FromBitmap(frame);
        return Detect(image, default);
    }

    List<SKRectI> Detect(SKImage frame, CancellationToken token)
    {
        double scale = Math.Min(2.4, 1280.0 / Math.Max(frame.Width, frame.Height));
        int Round(int n) => 32 * Math.Max(1, (int)Math.Round(scale * n / 32));
        int w = Round(frame.Width), h = Round(frame.Height);
        using var options = new RunOptions();
        // Avoid retaining a page-sized detector arena for the rest of the
        // session. The line recognizer keeps its small, frequently reused arena.
        if (w * h > 384 * 1024)
            options.AddRunConfigEntry("memory.enable_memory_arena_shrinkage", "cpu:0");
        using var outputs = Run(detector, frame, frame.Info.Rect, w, h, options, token);
        // The detector's output belongs exclusively to this invocation. Mark
        // visits in place and queue only the active frontier of each component.
        var map = outputs[0].GetTensorMutableDataAsSpan<float>();
        if (map.Length != w * h) throw new InvalidDataException("Dimensiones inesperadas del detector.");
        var queue = new Queue<int>();
        var boxes = new List<SKRectI>();
        // Find the connected high-probability cores of horizontal text lines.
        for (int start = 0; start < map.Length; start++)
        {
            if ((start & 16383) == 0) token.ThrowIfCancellationRequested();
            if (map[start] < .30f) continue;
            int left = w, right = 0, top = h, bottom = 0, count = 0;
            float total = 0;
            void Visit(Span<float> scores, int i)
            {
                if (scores[i] < .30f) return;
                total += scores[i];
                scores[i] = 0;
                queue.Enqueue(i);
                count++;
            }
            Visit(map, start);
            while (queue.TryDequeue(out int i))
            {
                if ((count & 16383) == 0) token.ThrowIfCancellationRequested();
                int x = i % w, y = i / w;
                left = Math.Min(x, left); right = Math.Max(x, right);
                top = Math.Min(y, top); bottom = Math.Max(y, bottom);
                if (x > 0) Visit(map, i - 1);
                if (x + 1 < w) Visit(map, i + 1);
                if (y > 0) Visit(map, i - w);
                if (y + 1 < h) Visit(map, i + w);
            }
            if (count < 24 || total < .48 * count || bottom - top < 3 || right - left < 5) continue;
            // Expand the shrunk text cores to include descenders and punctuation.
            double length = right - left + 1, height = bottom - top + 1;
            double margin = .82 * length * height / (length + height);
            var box = new SKRectI((int)((left - margin) * frame.Width / w),
                (int)((top - margin) * frame.Height / h),
                (int)Math.Ceiling((right + 1 + margin) * frame.Width / w),
                (int)Math.Ceiling((bottom + 1 + margin) * frame.Height / h));
            box.Intersect(frame.Info.Rect);
            if (box.Width >= 6 && box.Height >= 5) boxes.Add(box);
        }
        return MergeRows(boxes);
    }

    static List<SKRectI> MergeRows(List<SKRectI> boxes)
    {
        var rows = new List<SKRectI>();
        foreach (var b in boxes.OrderBy(b => b.Left))
        {
            int i = rows.FindIndex(a =>
                Math.Abs(a.Top + a.Bottom - b.Top - b.Bottom) < .65 * Math.Max(a.Height, b.Height)
                && b.Left - a.Right < Math.Max(a.Height, b.Height) * 1.3);
            if (i == -1) rows.Add(b);
            else rows[i] = SKRectI.Union(rows[i], b);
        }
        return rows.OrderBy(b => b.Top).ThenBy(b => b.Left).ToList();
    }

    public Line Recognize(SKBitmap frame, SKRectI box)
    {
        using var image = SKImage.FromBitmap(frame);
        using var options = new RunOptions();
        return Recognize(image, box, options, default);
    }

    Line Recognize(SKImage frame, SKRectI box, RunOptions options, CancellationToken token)
    {
        int width = Math.Clamp((int)Math.Ceiling(48.0 * box.Width / box.Height), 16, 2400);
        using var results = Run(reader, frame, box, width, 48, options, token);
        var tensor = results[0];
        var data = tensor.GetTensorDataAsSpan<float>();
        int classes = checked((int)tensor.GetTensorTypeAndShape().Shape[2]);
        if (alphabet.Length != classes)
            throw new InvalidDataException($"Alfabeto {alphabet.Length} / {classes}");
        var text = new StringBuilder();
        int last = 0, count = 0;
        float confidence = 0;
        for (int i = 0; i < data.Length; i += classes)
        {
            int best = TensorPrimitives.IndexOfMax(data.Slice(i, classes));
            if (best != 0 && best != last)
            {
                text.Append(alphabet[best]);
                confidence += data[i + best];
                count++;
            }
            last = best;
        }
        return new Line(box, text.ToString().Trim(), confidence / Math.Max(1, count));
    }

    public List<Line> Read(SKBitmap frame, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        using var image = SKImage.FromBitmap(frame);
        using var options = new RunOptions();
        var rows = Detect(image, token);
        // A recognizer forced to guess at an empty crop can return confident
        // punctuation or even a word. Only trust regions found by the detector.
        var lines = new List<Line>();
        foreach (var box in rows)
        {
            token.ThrowIfCancellationRequested();
            var result = Recognize(image, box, options, token);
            bool hasWords = result.Text.Any(char.IsLetter);
            bool hasNumber = result.Text.Any(char.IsDigit) &&
                             (result.Text.Length > 1 || result.Confidence >= .96);
            if (result.Confidence >= .64 && (hasWords || hasNumber))
                lines.Add(result);
        }
        return lines;
    }

    public void Dispose() { reader.Dispose(); detector.Dispose(); }
}
