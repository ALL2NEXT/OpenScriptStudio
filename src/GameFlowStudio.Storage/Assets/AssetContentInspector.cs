using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GameFlowStudio.Storage.Assets;

internal sealed record AssetContentInfo(string Format, string ContentHash, long SizeBytes, int Width, int Height);

internal static class AssetContentInspector
{
    public const int MaximumAssetBytes = 128 * 1024 * 1024;
    public const int MaximumImageDimension = 32768;
    public const long MaximumImagePixels = 100_000_000;

    public static AssetContentInfo Inspect(ReadOnlyMemory<byte> content)
    {
        if (content.IsEmpty) throw new InvalidDataException("资源内容不能为空。");
        if (content.Length > MaximumAssetBytes) throw new InvalidDataException($"单个资源不能超过 {MaximumAssetBytes / (1024 * 1024)} MiB。");
        var bytes = content.Span;
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var (format, width, height) = Detect(bytes);
        ValidateDimensions(width, height);
        return new AssetContentInfo(format, hash, bytes.Length, width, height);
    }

    private static (string Format, int Width, int Height) Detect(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 57
            && bytes[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            var (width, height) = ReadPngDimensions(bytes);
            return ("png", width, height);
        }
        if (bytes.Length >= 4 && bytes[0] == 0xFF && bytes[1] == 0xD8)
        {
            var (width, height) = ReadJpegDimensions(bytes);
            return ("jpeg", width, height);
        }
        if (bytes.Length >= 30
            && bytes[..4].SequenceEqual("RIFF"u8)
            && bytes.Slice(8, 4).SequenceEqual("WEBP"u8))
        {
            var declaredLength = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(4, 4)) + 8L;
            if (declaredLength > bytes.Length) throw new InvalidDataException("WebP 数据被截断。");
            return ("webp", ReadWebpDimensions(bytes), ReadWebpHeight(bytes));
        }
        if (bytes.Length >= 26 && bytes[0] == (byte)'B' && bytes[1] == (byte)'M')
        {
            var declaredLength = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(2, 4));
            var pixelOffset = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(10, 4));
            if (declaredLength > bytes.Length || pixelOffset >= bytes.Length)
                throw new InvalidDataException("BMP 数据被截断或损坏。");
            var width = Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(18, 4)));
            var height = Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(22, 4)));
            return ("bmp", width, height);
        }
        throw new InvalidDataException("不支持的图片格式；仅支持 PNG、JPEG、WebP 和 BMP。");
    }

    private static (int Width, int Height) ReadPngDimensions(ReadOnlySpan<byte> bytes)
    {
        var offset = 8;
        var first = true;
        var sawData = false;
        var sawEnd = false;
        int width = 0, height = 0;
        while (offset + 12 <= bytes.Length)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(offset, 4));
            if (length > int.MaxValue || offset + 12L + length > bytes.Length)
                throw new InvalidDataException("PNG 数据块被截断。");
            var type = bytes.Slice(offset + 4, 4);
            var dataOffset = offset + 8;
            if (first)
            {
                if (!type.SequenceEqual("IHDR"u8) || length != 13)
                    throw new InvalidDataException("PNG 缺少有效的 IHDR 数据块。");
                width = BinaryPrimitives.ReadInt32BigEndian(bytes.Slice(dataOffset, 4));
                height = BinaryPrimitives.ReadInt32BigEndian(bytes.Slice(dataOffset + 4, 4));
                var bitDepth = bytes[dataOffset + 8];
                var colorType = bytes[dataOffset + 9];
                if (bitDepth is not (1 or 2 or 4 or 8 or 16) || colorType is not (0 or 2 or 3 or 4 or 6))
                    throw new InvalidDataException("PNG IHDR 参数无效。");
                first = false;
            }
            if (type.SequenceEqual("IDAT"u8)) sawData = true;
            offset += checked((int)length) + 12;
            if (type.SequenceEqual("IEND"u8))
            {
                if (length != 0) throw new InvalidDataException("PNG IEND 数据块无效。");
                sawEnd = true;
                break;
            }
        }
        if (first || !sawData || !sawEnd) throw new InvalidDataException("PNG 数据不完整。");
        return (width, height);
    }

    private static (int Width, int Height) ReadJpegDimensions(ReadOnlySpan<byte> bytes)
    {
        var offset = 2;
        while (offset + 4 <= bytes.Length)
        {
            if (bytes[offset] != 0xFF) throw new InvalidDataException("JPEG 标记结构损坏。");
            while (offset < bytes.Length && bytes[offset] == 0xFF) offset++;
            if (offset >= bytes.Length) break;
            var marker = bytes[offset++];
            if (marker is 0xD8 or 0xD9) continue;
            if (marker == 0xDA) break;
            if (offset + 2 > bytes.Length) break;
            var length = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset, 2));
            if (length < 2 || offset + length > bytes.Length) throw new InvalidDataException("JPEG 数据被截断。");
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                if (length < 7) throw new InvalidDataException("JPEG 帧头损坏。");
                var height = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset + 3, 2));
                var width = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset + 5, 2));
                if (bytes.Length < 4 || bytes[^2] != 0xFF || bytes[^1] != 0xD9)
                    throw new InvalidDataException("JPEG 数据缺少结束标记。");
                return (width, height);
            }
            offset += length;
        }
        throw new InvalidDataException("JPEG 缺少图像尺寸信息。");
    }

    private static int ReadWebpDimensions(ReadOnlySpan<byte> bytes) => ReadWebpSize(bytes).Width;
    private static int ReadWebpHeight(ReadOnlySpan<byte> bytes) => ReadWebpSize(bytes).Height;

    private static (int Width, int Height) ReadWebpSize(ReadOnlySpan<byte> bytes)
    {
        var chunk = System.Text.Encoding.ASCII.GetString(bytes.Slice(12, 4));
        switch (chunk)
        {
            case "VP8X":
                if (bytes.Length < 30) throw new InvalidDataException("WebP 数据被截断。");
                var width = 1 + (bytes[24] | bytes[25] << 8 | bytes[26] << 16);
                var height = 1 + (bytes[27] | bytes[28] << 8 | bytes[29] << 16);
                return (width, height);
            case "VP8 ":
                if (bytes.Length < 30 || bytes[23] != 0x9D || bytes[24] != 0x01 || bytes[25] != 0x2A)
                    throw new InvalidDataException("WebP 帧头损坏。");
                return (BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(26, 2)) & 0x3FFF,
                    BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(28, 2)) & 0x3FFF);
            case "VP8L":
                if (bytes.Length < 25 || bytes[20] != 0x2F) throw new InvalidDataException("WebP 无损帧头损坏。");
                var bits = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(21, 4));
                return ((int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
            default:
                throw new InvalidDataException("不支持的 WebP 编码块。");
        }
    }

    private static void ValidateDimensions(int width, int height)
    {
        if (width <= 0 || height <= 0 || width > MaximumImageDimension || height > MaximumImageDimension)
            throw new InvalidDataException($"图片尺寸必须在 1 到 {MaximumImageDimension} 像素之间。");
        if ((long)width * height > MaximumImagePixels)
            throw new InvalidDataException("图片像素总量超出安全上限。");
    }
}
