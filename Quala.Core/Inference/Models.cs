// SPDX-License-Identifier: GPL-3.0-or-later
using Microsoft.ML.OnnxRuntime;

namespace Quala.Core;

public static class Models
{
    public static string FilePath(string name) => Path.Combine(AppContext.BaseDirectory, "Models", name);

    internal static InferenceSession OpenDecoder() => Open("decoder_model_merged_quantized.onnx", 2, decoder: true);
    internal static InferenceSession OpenEncoder() => Open("encoder_model_quantized.onnx", 2);
    public static InferenceSession Open(string name) => Open(name, 4);

    static InferenceSession Open(string name, int maxThreads, bool decoder = false)
    {
        using var options = new SessionOptions
        {
            InterOpNumThreads = 1,
            IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount / 3, 1, maxThreads),
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            EnableMemoryPattern = false
        };
        options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
        if (decoder)
        {
            // Let ORT fold the constant vocabulary dequantization once, instead of
            // expanding 65,001 x 512 weights on every token. Avoid a second packed copy.
            options.AddSessionConfigEntry("session.disable_quant_qdq", "1");
            options.AddSessionConfigEntry("session.disable_prepacking", "1");
        }
        return new InferenceSession(FilePath(name), options);
    }
}
