using SkiaSharp;

namespace SupportHub.Core.Images;

/// <summary>An image ready to send to Claude and to store for operators.</summary>
public sealed record PreparedImage(byte[] Bytes, string MimeType, int Width, int Height);

/// <summary>
/// IMG-012: decodes any format SkiaSharp reads (JPEG, PNG, WebP, GIF first frame, …), applies the EXIF orientation,
/// scales the long edge down to the limit (never up), and re-encodes. Re-encoding drops all metadata (EXIF, GPS).
/// </summary>
public static class ImagePreparer
{
    /// <summary>The Messages API rejects base64 images over 5 MB; stay clearly below it.</summary>
    internal const int MaxEncodedBytes = 4_500_000;

    private const int JpegQuality = 85;

    /// <returns>Null when the bytes are not an image SkiaSharp can decode.</returns>
    public static PreparedImage? Prepare(byte[] input, int maxLongEdge)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLongEdge, 1);

        using var data = SKData.CreateCopy(input);
        using var codec = SKCodec.Create(data);
        if (codec is null)
        {
            return null;
        }

        var decoded = SKBitmap.Decode(codec);
        if (decoded is null)
        {
            return null;
        }

        using var oriented = Orient(decoded, codec.EncodedOrigin);
        if (!ReferenceEquals(oriented, decoded))
        {
            decoded.Dispose();
        }

        using var scaled = ScaleDown(oriented, maxLongEdge);
        var transparent = HasTransparency(scaled);
        var bytes = Encode(scaled, transparent ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg);
        if (transparent && bytes.Length > MaxEncodedBytes)
        {
            // A large photo with an alpha channel: flatten it so JPEG can keep it small.
            transparent = false;
            bytes = EncodeOnWhite(scaled);
        }
        return new PreparedImage(bytes, transparent ? "image/png" : "image/jpeg", scaled.Width, scaled.Height);
    }

    /// <summary>The scaled size: the long edge at most <paramref name="maxLongEdge"/>, aspect ratio kept, never enlarged.</summary>
    public static (int Width, int Height) TargetSize(int width, int height, int maxLongEdge)
    {
        var longEdge = Math.Max(width, height);
        if (longEdge <= maxLongEdge)
        {
            return (width, height);
        }
        var scale = (double)maxLongEdge / longEdge;
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    private static SKBitmap ScaleDown(SKBitmap source, int maxLongEdge)
    {
        var (width, height) = TargetSize(source.Width, source.Height, maxLongEdge);
        if (width == source.Width && height == source.Height)
        {
            return source.Copy();
        }
        return source.Resize(new SKImageInfo(width, height, source.ColorType, source.AlphaType), new SKSamplingOptions(SKCubicResampler.Mitchell))
               ?? throw new InvalidOperationException("Could not scale the image");
    }

    /// <summary>Applies the EXIF orientation, so the image is upright for Claude and operators.</summary>
    private static SKBitmap Orient(SKBitmap source, SKEncodedOrigin origin)
    {
        if (origin == SKEncodedOrigin.TopLeft)
        {
            return source;
        }

        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var width = swap ? source.Height : source.Width;
        var height = swap ? source.Width : source.Height;
        var result = new SKBitmap(width, height, source.ColorType, source.AlphaType);
        using var canvas = new SKCanvas(result);
        switch (origin)
        {
            case SKEncodedOrigin.TopRight: // mirrored horizontally
                canvas.Translate(width, 0);
                canvas.Scale(-1, 1);
                break;
            case SKEncodedOrigin.BottomRight: // rotated 180°
                canvas.Translate(width, height);
                canvas.RotateDegrees(180);
                break;
            case SKEncodedOrigin.BottomLeft: // mirrored vertically
                canvas.Translate(0, height);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.LeftTop: // transposed
                canvas.RotateDegrees(90);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.RightTop: // rotated 90° clockwise
                canvas.Translate(width, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightBottom: // transversed
                canvas.Translate(width, height);
                canvas.RotateDegrees(90);
                canvas.Scale(-1, 1);
                break;
            case SKEncodedOrigin.LeftBottom: // rotated 90° counter-clockwise
                canvas.Translate(0, height);
                canvas.RotateDegrees(270);
                break;
        }
        Draw(canvas, source);
        canvas.Flush();
        return result;
    }

    private static void Draw(SKCanvas canvas, SKBitmap bitmap)
    {
        using var image = SKImage.FromBitmap(bitmap);
        canvas.DrawImage(image, 0, 0, SKSamplingOptions.Default);
    }

    private static bool HasTransparency(SKBitmap bitmap)
    {
        if (bitmap.AlphaType == SKAlphaType.Opaque)
        {
            return false;
        }
        foreach (var pixel in bitmap.Pixels)
        {
            if (pixel.Alpha < 255)
            {
                return true;
            }
        }
        return false;
    }

    private static byte[] Encode(SKBitmap bitmap, SKEncodedImageFormat format)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(format, JpegQuality) ?? throw new InvalidOperationException($"Could not encode the image as {format}");
        return encoded.ToArray();
    }

    private static byte[] EncodeOnWhite(SKBitmap bitmap)
    {
        using var flat = new SKBitmap(bitmap.Width, bitmap.Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using (var canvas = new SKCanvas(flat))
        {
            canvas.Clear(SKColors.White);
            Draw(canvas, bitmap);
        }
        return Encode(flat, SKEncodedImageFormat.Jpeg);
    }
}
