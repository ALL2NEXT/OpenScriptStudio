using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using GameFlowStudio.Storage.Serialization;

namespace GameFlowStudio.Storage.Appearance;

public sealed record CanvasBackgroundAsset(
    string AssetId,
    string FilePath,
    string Extension,
    int Width,
    int Height);

public interface ICanvasBackgroundAssetStore
{
    string DirectoryPath { get; }
    Task<CanvasBackgroundAsset> ImportAsync(string sourcePath, CancellationToken cancellationToken = default);
    bool Exists(string? assetId);
    string? GetAssetPath(string? assetId);
    void DeleteAsset(string? assetId);
    IReadOnlyList<string> DeleteUnused(IEnumerable<string?> referencedAssetIds);
}

public sealed class CanvasBackgroundAssetStore : ICanvasBackgroundAssetStore
{
    public const long MaximumFileBytes = 20L * 1024 * 1024;
    public const int MaximumDimension = 8192;
    public const long MaximumPixels = 32_000_000;

    private static readonly Regex OwnedAssetPattern = new(
        "^canvas-[0-9a-f]{32}\\.(png|jpg|webp)$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex TemporaryAssetPattern = new(
        "^\\.canvas-[0-9a-f]{32}\\.(png|jpg|webp)\\.[0-9a-f]{32}\\.tmp$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private readonly string _directoryPath;
    private readonly string _directoryPrefix;

    public CanvasBackgroundAssetStore()
        : this(StoragePaths.CanvasBackgroundAssetsDirectory)
    {
    }

    public CanvasBackgroundAssetStore(string directoryPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
        _directoryPath = Path.GetFullPath(directoryPath);
        _directoryPrefix = _directoryPath.EndsWith(Path.DirectorySeparatorChar)
            ? _directoryPath
            : _directoryPath + Path.DirectorySeparatorChar;
    }

    public string DirectoryPath => _directoryPath;

    public async Task<CanvasBackgroundAsset> ImportAsync(string sourcePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        var fullSourcePath = Path.GetFullPath(sourcePath);
        var info = new FileInfo(fullSourcePath);
        if (!info.Exists) throw new FileNotFoundException("找不到所选背景图片。", fullSourcePath);
        if (info.Length <= 0 || info.Length > MaximumFileBytes)
            throw new InvalidDataException($"背景图片大小必须在 1 字节到 {MaximumFileBytes / 1024 / 1024} MB 之间。");

        byte[] bytes;
        await using (var input = new FileStream(
            fullSourcePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            if (input.Length > MaximumFileBytes)
                throw new InvalidDataException($"背景图片不能超过 {MaximumFileBytes / 1024 / 1024} MB。");
            bytes = new byte[input.Length];
            await input.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
        }

        if (!CanvasBackgroundImageInspector.TryInspect(bytes, out var inspection, out var error))
            throw new InvalidDataException(error);

        Directory.CreateDirectory(_directoryPath);
        var assetId = $"canvas-{Guid.NewGuid():N}.{inspection.Extension}";
        var destination = Path.Combine(_directoryPath, assetId);
        var temporary = Path.Combine(_directoryPath, $".{assetId}.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var output = new FileStream(
                temporary,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                81920,
                FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await output.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                await output.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
            File.Move(temporary, destination, false);
            temporary = null;
            return new(assetId, destination, inspection.Extension, inspection.Width, inspection.Height);
        }
        finally
        {
            if (temporary is not null)
            {
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    public bool Exists(string? assetId)
    {
        var path = GetAssetPath(assetId);
        return path is not null && File.Exists(path);
    }

    public string? GetAssetPath(string? assetId)
    {
        if (string.IsNullOrWhiteSpace(assetId) || !OwnedAssetPattern.IsMatch(assetId)) return null;
        var fullPath = Path.GetFullPath(Path.Combine(_directoryPath, assetId));
        return fullPath.StartsWith(_directoryPrefix, OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal)
            ? fullPath
            : null;
    }

    public void DeleteAsset(string? assetId)
    {
        var path = GetAssetPath(assetId);
        if (path is null) return;
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public IReadOnlyList<string> DeleteUnused(IEnumerable<string?> referencedAssetIds)
    {
        var referenced = referencedAssetIds
            .Where(static assetId => !string.IsNullOrWhiteSpace(assetId))
            .Select(static assetId => assetId!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(_directoryPath)) return [];

        var removed = new List<string>();
        foreach (var file in Directory.EnumerateFiles(_directoryPath, "*", SearchOption.TopDirectoryOnly))
        {
            var name = Path.GetFileName(file);
            if (referenced.Contains(name)) continue;
            if (!OwnedAssetPattern.IsMatch(name) && !TemporaryAssetPattern.IsMatch(name)) continue;
            try
            {
                File.Delete(file);
                removed.Add(name);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return removed;
    }
}

public readonly record struct CanvasBackgroundImageInfo(string Extension, int Width, int Height);

public static class CanvasBackgroundImageInspector
{
    public static bool TryValidate(byte[] bytes, out string extension, out int width, out int height, out string error)
    {
        var valid = TryInspect(bytes, out var info, out error);
        extension = valid ? info.Extension : string.Empty;
        width = valid ? info.Width : 0;
        height = valid ? info.Height : 0;
        return valid;
    }

    internal static bool TryInspect(byte[] bytes, out CanvasBackgroundImageInfo info, out string error)
    {
        info = default;
        error = string.Empty;
        if (bytes.Length == 0 || bytes.Length > CanvasBackgroundAssetStore.MaximumFileBytes)
        {
            error = "背景图片文件为空或超过大小限制。";
            return false;
        }

        var recognized = TryInspectPng(bytes, out info)
            || TryInspectJpeg(bytes, out info)
            || TryInspectWebp(bytes, out info);
        if (!recognized)
        {
            error = "仅支持未损坏的静态 PNG、JPEG 或 WebP 图片，动画 WebP 不受支持。";
            return false;
        }

        if (info.Width <= 0 || info.Height <= 0
            || info.Width > CanvasBackgroundAssetStore.MaximumDimension
            || info.Height > CanvasBackgroundAssetStore.MaximumDimension
            || (long)info.Width * info.Height > CanvasBackgroundAssetStore.MaximumPixels)
        {
            error = $"背景图片尺寸需在 {CanvasBackgroundAssetStore.MaximumDimension} 像素以内，且总像素不超过 {CanvasBackgroundAssetStore.MaximumPixels:N0}。";
            info = default;
            return false;
        }
        return true;
    }

    private static bool TryInspectPng(byte[] bytes, out CanvasBackgroundImageInfo info)
    {
        info = default;
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        if (bytes.Length < 45 || !bytes.AsSpan(0, signature.Length).SequenceEqual(signature)) return false;

        var position = signature.Length;
        var sawHeader = false;
        var sawData = false;
        var sawEnd = false;
        while (position + 12 <= bytes.Length)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(position, 4));
            if (length > int.MaxValue || position + 12L + length > bytes.Length) return false;
            var dataLength = (int)length;
            var typeStart = position + 4;
            var dataStart = position + 8;
            var crcStart = dataStart + dataLength;
            var expectedCrc = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(crcStart, 4));
            var actualCrc = Crc32.Compute(bytes.AsSpan(typeStart, dataLength + 4));
            if (expectedCrc != actualCrc) return false;

            var type = Encoding.ASCII.GetString(bytes, typeStart, 4);
            if (!sawHeader)
            {
                if (type != "IHDR" || dataLength != 13) return false;
                var width = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(dataStart, 4));
                var height = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(dataStart + 4, 4));
                if (width == 0 || height == 0 || width > int.MaxValue || height > int.MaxValue) return false;
                var bitDepth = bytes[dataStart + 8];
                var colorType = bytes[dataStart + 9];
                if (bytes[dataStart + 10] != 0 || bytes[dataStart + 11] != 0 || bytes[dataStart + 12] > 1) return false;
                if (bitDepth == 0 || colorType is not (0 or 2 or 3 or 4 or 6)) return false;
                info = new("png", (int)width, (int)height);
                sawHeader = true;
            }
            else if (type == "acTL")
            {
                return false;
            }
            else if (type == "IDAT" && dataLength > 0)
            {
                sawData = true;
            }
            else if (type == "IEND")
            {
                if (dataLength != 0) return false;
                sawEnd = true;
                position = crcStart + 4;
                break;
            }
            position = crcStart + 4;
        }
        return sawHeader && sawData && sawEnd && position == bytes.Length;
    }

    private static bool TryInspectJpeg(byte[] bytes, out CanvasBackgroundImageInfo info)
    {
        info = default;
        if (bytes.Length < 16 || bytes[0] != 0xFF || bytes[1] != 0xD8) return false;
        if (bytes[^2] != 0xFF || bytes[^1] != 0xD9) return false;

        var width = 0;
        var height = 0;
        var sawScan = false;
        var position = 2;
        while (position < bytes.Length - 1)
        {
            if (bytes[position] != 0xFF) return false;
            while (position < bytes.Length && bytes[position] == 0xFF) position++;
            if (position >= bytes.Length) return false;
            var marker = bytes[position++];
            if (marker == 0xD9) break;
            if (marker == 0x00 || marker == 0x01 || marker is >= 0xD0 and <= 0xD7) continue;
            if (position + 2 > bytes.Length) return false;
            var segmentLength = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(position, 2));
            if (segmentLength < 2 || position + segmentLength > bytes.Length) return false;
            var payload = position + 2;
            if (IsStartOfFrame(marker))
            {
                if (segmentLength < 7) return false;
                height = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(payload + 1, 2));
                width = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(payload + 3, 2));
            }
            if (marker == 0xDA)
            {
                sawScan = true;
                break;
            }
            position += segmentLength;
        }

        if (!sawScan || width <= 0 || height <= 0) return false;
        info = new("jpg", width, height);
        return true;
    }

    private static bool TryInspectWebp(byte[] bytes, out CanvasBackgroundImageInfo info)
    {
        info = default;
        if (bytes.Length < 26
            || !bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8)
            || !bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8)) return false;
        var riffSize = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4, 4));
        if (riffSize < 18 || riffSize > int.MaxValue - 8 || riffSize + 8L > bytes.Length) return false;
        var containerEnd = (int)riffSize + 8;
        var position = 12;
        var width = 0;
        var height = 0;
        var sawImageChunk = false;
        while (position + 8 <= containerEnd)
        {
            var tag = Encoding.ASCII.GetString(bytes, position, 4);
            var size = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(position + 4, 4));
            if (size > int.MaxValue) return false;
            var payload = position + 8;
            var paddedSize = (long)size + (size & 1);
            if (payload + paddedSize > containerEnd) return false;

            if (tag is "ANIM" or "ANMF") return false;
            if (tag == "VP8X")
            {
                if (size < 10) return false;
                if ((bytes[payload] & 0x02) != 0) return false;
                width = 1 + bytes[payload + 4] + (bytes[payload + 5] << 8) + (bytes[payload + 6] << 16);
                height = 1 + bytes[payload + 7] + (bytes[payload + 8] << 8) + (bytes[payload + 9] << 16);
            }
            else if (tag == "VP8 ")
            {
                if (size < 10 || bytes[payload + 3] != 0x9D || bytes[payload + 4] != 0x01 || bytes[payload + 5] != 0x2A)
                    return false;
                width = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(payload + 6, 2)) & 0x3FFF;
                height = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(payload + 8, 2)) & 0x3FFF;
                sawImageChunk = true;
            }
            else if (tag == "VP8L")
            {
                if (size < 5 || bytes[payload] != 0x2F) return false;
                var bits = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(payload + 1, 4));
                width = (int)(bits & 0x3FFF) + 1;
                height = (int)((bits >> 14) & 0x3FFF) + 1;
                sawImageChunk = true;
            }
            position = payload + (int)paddedSize;
        }

        if (!sawImageChunk || width <= 0 || height <= 0) return false;
        info = new("webp", width, height);
        return true;
    }

    private static bool IsStartOfFrame(byte marker) =>
        marker is 0xC0 or 0xC1 or 0xC2 or 0xC3 or 0xC5 or 0xC6 or 0xC7 or 0xC9 or 0xCA or 0xCB or 0xCD or 0xCE or 0xCF;

    private static class Crc32
    {
        private static readonly uint[] Table = CreateTable();

        public static uint Compute(ReadOnlySpan<byte> bytes)
        {
            var crc = uint.MaxValue;
            foreach (var value in bytes)
                crc = Table[(crc ^ value) & 0xFF] ^ (crc >> 8);
            return ~crc;
        }

        private static uint[] CreateTable()
        {
            var table = new uint[256];
            for (uint index = 0; index < table.Length; index++)
            {
                var value = index;
                for (var bit = 0; bit < 8; bit++)
                    value = (value & 1) != 0 ? 0xEDB88320 ^ (value >> 1) : value >> 1;
                table[index] = value;
            }
            return table;
        }
    }
}
