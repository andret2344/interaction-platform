using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using SkiaSharp;
using YoursRemotely.Core;

namespace YoursRemotely.Desktop.Platform;

internal static class LocalImage
{
    private const int FileLimit = 8 * 1024 * 1024;

    public static async Task<string?> Pick(Window owner)
    {
        var selection = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false, FileTypeFilter = [new FilePickerFileType("PNG / JPEG")
            {
                Patterns = ["*.png", "*.jpg", "*.jpeg"], MimeTypes = ["image/png", "image/jpeg"],
            }],
        });
        if (selection.Count == 0) return null;
        using var file = selection[0];
        await using var stream = await file.OpenReadAsync();
        if (stream.CanSeek && stream.Length > FileLimit) throw new InvalidDataException();
        using var buffer = new MemoryStream();
        var block = new byte[32768];
        int n;
        while ((n = await stream.ReadAsync(block)) > 0)
        {
            if (buffer.Length + n > FileLimit) throw new InvalidDataException();
            buffer.Write(block, 0, n);
        }
        buffer.Position = 0;
        return await Task.Run(() => Prepare(buffer));
    }

    private static string Prepare(Stream source)
    {
        // Only a user-selected file enters the local codec. Remote data never takes this path.
        using var codec = SKCodec.Create(source) ?? throw new InvalidDataException();
        var info = codec.Info;
        if (codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Jpeg) ||
            info.Width is < 1 or > 8192 || info.Height is < 1 or > 8192 ||
            info.Width * info.Height > 16_777_216 || codec.FrameCount > 1) throw new InvalidDataException();
        using var raw = new SKBitmap(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        if (codec.GetPixels(raw.Info, raw.GetPixels()) != SKCodecResult.Success) throw new InvalidDataException();
        var origin = codec.EncodedOrigin;
        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.LeftBottom or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom;
        var longest = Math.Max(info.Width, info.Height);
        // Keep simple transparent logos sharp. Downsample detailed photos to fit the same small wire budget.
        for (var side = Math.Min(longest, Watermark.MaxSide); side > 0; side = (int)(side * .72))
        {
            int Fit(int size) => Math.Max(1, (int)Math.Round((double)size * side / longest));
            var width = Fit(swap ? info.Height : info.Width);
            var height = Fit(swap ? info.Width : info.Height);
            using var raster = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
            using (var canvas = new SKCanvas(raster))
            {
                canvas.Clear(SKColors.Transparent);
                canvas.Translate(width / 2f, height / 2f);
                if (origin is SKEncodedOrigin.BottomRight or SKEncodedOrigin.BottomLeft) canvas.RotateDegrees(180);
                else if (origin is SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom) canvas.RotateDegrees(90);
                else if (origin is SKEncodedOrigin.LeftBottom or SKEncodedOrigin.LeftTop) canvas.RotateDegrees(-90);
                if (origin is SKEncodedOrigin.TopRight or SKEncodedOrigin.BottomLeft or SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightBottom)
                    canvas.Scale(-1, 1);
                var w = swap ? height : width;
                var h = swap ? width : height;
                using var image = SKImage.FromBitmap(raw);
                canvas.DrawImage(image, SKRect.Create(-w / 2f, -h / 2f, w, h), new SKSamplingOptions(SKFilterMode.Linear));
            }
            using var plane = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
            using var rasterImage = SKImage.FromBitmap(raster);
            if (!rasterImage.ReadPixels(plane.Info, plane.GetPixels(), plane.RowBytes, 0, 0)) throw new InvalidDataException();
            var value = Watermark.Encode(width, height, plane.GetPixelSpan());
            if (value != null) return value;
        }
        throw new InvalidDataException();
    }

    public static Bitmap ToBitmap(string value)
    {
        var image = Watermark.Decode(value) ?? throw new InvalidDataException();
        var target = new WriteableBitmap(new PixelSize(image.Width, image.Height), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Unpremul);
        using var surface = target.Lock();
        var stride = image.Width * 4;
        for (var y = 0; y < image.Height; y++)
            Marshal.Copy(image.Pixels, y * stride, surface.Address + y * surface.RowBytes, stride);
        return target;
    }
}
