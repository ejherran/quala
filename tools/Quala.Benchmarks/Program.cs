// SPDX-License-Identifier: GPL-3.0-or-later
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Quala.Core;
using SkiaSharp;

// Run in Release in a fresh process. No UI, user settings or external services.
using var process = Process.GetCurrentProcess();
var samples = new List<object>();
const string sentence = "Before you close the document, make sure you have saved your changes.";
bool game = args.Contains("--game");
using var small = game ? GameCrop() : Page(500, 80, 2);
using var large = Page(1280, 720, 14);
await using var pipeline = new Pipeline(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
await Measure("startup", 1, async () =>
{
    await pipeline.PrepareAsync(Engine.Local, true, default);
    return "";
});
await Measure("first", 1, Translate);
// Vary a corner outside the text, so the OCR measurements never hit the
// identical-frame optimization. Measure exact repeats independently.
int revision = 0;
string? lastSmall = null;
async Task<string> Changed(SKBitmap frame)
{
    frame.SetPixel(0, 0, new SKColor((byte)++revision, 25, 41));
    var text = await pipeline.ReadAsync(frame, default);
    if (frame == small) lastSmall = text;
    return text;
}
await Measure("ocrSmall", 7, () => Changed(small));
await Measure("repeat", 15, () => pipeline.ReadAsync(small, default));
GC.KeepAlive(lastSmall); // Simulate a visible original while testing the weak cache.
await Measure("ocrPage", 5, () => Changed(large));
await Measure("translation", 7, Translate, () => pipeline.ClearCacheAsync(default));
await Measure("cached", 31, Translate);
await Measure("unload", 1, async () =>
{
    await pipeline.UnloadLocalAsync(default);
    return "";
});
process.Refresh();
Console.WriteLine(JsonSerializer.Serialize(new
{
    Version = typeof(Pipeline).Assembly.GetName().Version!.ToString(3),
    Processors = Environment.ProcessorCount, Game = game,
    PeakMiB = Math.Round(process.PeakWorkingSet64 / 1048576d, 1), Samples = samples
}, new JsonSerializerOptions { WriteIndented = true }));

Task<string> Translate() => pipeline.TranslateAsync([sentence], default);

async Task Measure(string name, int count, Func<Task<string>> action, Func<Task>? prepare = null)
{
    var times = new List<double>();
    var allocations = new List<long>();
    string? result = null;
    var cpu = process.TotalProcessorTime;
    for (int i = 0; i < count; i++)
    {
        if (prepare != null) await prepare();
        long before = GC.GetTotalAllocatedBytes(true);
        long start = Stopwatch.GetTimestamp();
        string value = await action();
        times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        allocations.Add(GC.GetTotalAllocatedBytes(true) - before);
        result ??= value;
        if (value != result || (count > 1 && value.Length == 0))
            throw new InvalidDataException($"Salida vacía o inestable en {name}.");
    }
    process.Refresh();
    samples.Add(new
    {
        Name = name,
        MedianMs = Math.Round(times.Order().ElementAt(count / 2), 3),
        MeanCpuMs = Math.Round((process.TotalProcessorTime - cpu).TotalMilliseconds / count, 2),
        AllocatedKiB = Math.Round(allocations.Order().ElementAt(count / 2) / 1024d, 1),
        WorkingMiB = Math.Round(process.WorkingSet64 / 1048576d, 1),
        Output = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(result!)))
    });
}

static SKBitmap Page(int width, int height, int lines)
{
    var frame = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
    using var canvas = new SKCanvas(frame);
    using var font = new SKFont(SKTypeface.Default, 24);
    using var paint = new SKPaint { Color = SKColors.White, IsAntialias = true };
    canvas.Clear(new SKColor(23, 25, 41));
    for (int i = 0; i < lines; i++)
        canvas.DrawText($"{i + 1}. " + (width < 600 ? "Please save your changes." : sentence),
            10, 29 + i * (height / lines), SKTextAlign.Left, font, paint);
    return frame;
}

static SKBitmap GameCrop()
{
    var path = Environment.GetEnvironmentVariable("QUALA_TEST_SCREENSHOT");
    if (string.IsNullOrEmpty(path)) throw new InvalidOperationException("Falta QUALA_TEST_SCREENSHOT.");
    using var image = SKBitmap.Decode(path);
    if (image is not { Width: 1271, Height: 982 }) throw new InvalidDataException("Captura de prueba inesperada.");
    var result = new SKBitmap(500, 80, SKColorType.Bgra8888, SKAlphaType.Opaque);
    using var pixels = image.PeekPixels();
    if (!pixels.ReadPixels(result.Info, result.GetPixels(), result.RowBytes, 320, 390))
        throw new InvalidDataException("No se pudo recortar la captura de prueba.");
    return result;
}
