using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace HanHuaWang.Services;

public static class OcrService
{
    private static readonly Dictionary<string, OcrEngine> Engines = new();

    public static List<(string Tag, string Display, string Native)> GetAvailableLanguages()
    {
        var list = new List<(string, string, string)>();
        try
        {
            foreach (var l in OcrEngine.AvailableRecognizerLanguages)
                list.Add((l.LanguageTag, l.DisplayName, l.NativeName));
        }
        catch { }
        return list;
    }

    public static async Task<string?> RecognizeAsync(Rectangle rectPx, string languageTag)
    {
        if (rectPx.Width < 8 || rectPx.Height < 8) return null;
        int maxDim = (int)OcrEngine.MaxImageDimension;
        int w = Math.Min(rectPx.Width, maxDim);
        int h = Math.Min(rectPx.Height, maxDim);

        byte[] png;
        using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(rectPx.X, rectPx.Y, 0, 0, new Size(w, h), CopyPixelOperation.SourceCopy);
            }
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            png = ms.ToArray();
        }

        return await Task.Run(async () =>
        {
            var engine = GetEngine(languageTag);
            using var ras = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(ras.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(png);
                await writer.StoreAsync();
                await writer.FlushAsync();
                writer.DetachStream();
            }
            ras.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(ras);
            using var sb = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
            var result = await engine.RecognizeAsync(sb);
            var lines = result.Lines.Select(l => l.Text.Trim()).Where(t => t.Length > 0).ToList();
            return lines.Count == 0 ? null : string.Join("\n", lines);
        });
    }

    private static OcrEngine GetEngine(string languageTag)
    {
        lock (Engines)
        {
            if (Engines.TryGetValue(languageTag, out var cached)) return cached;
            OcrEngine? engine = null;
            try
            {
                engine = OcrEngine.TryCreateFromLanguage(new global::Windows.Globalization.Language(languageTag));
            }
            catch { }
            engine ??= OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null) throw new InvalidOperationException("系统没有可用的 OCR 语言包");
            Engines[languageTag] = engine;
            return engine;
        }
    }
}
