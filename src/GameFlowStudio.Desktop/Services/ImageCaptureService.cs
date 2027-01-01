using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameFlowStudio.Contracts.Results;

namespace GameFlowStudio.Desktop.Services;

public interface IImageCaptureService
{
    Task<byte[]> EncodePngAsync(CapturedFrame frame, CancellationToken cancellationToken = default);
}

public sealed class ImageCaptureService : IImageCaptureService
{
    public Task<byte[]> EncodePngAsync(CapturedFrame frame, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.Width <= 0 || frame.Width > int.MaxValue / 4 || frame.Height <= 0)
            throw new ArgumentException("截图帧无效。", nameof(frame));
        var stride = checked(frame.Width * 4);
        if (frame.Bgra32 is null || frame.Bgra32.LongLength < (long)stride * frame.Height)
            throw new ArgumentException("截图帧像素数据不完整。", nameof(frame));
        cancellationToken.ThrowIfCancellationRequested();
        var bitmap = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null, frame.Bgra32, stride);
        bitmap.Freeze();
        using var stream = new MemoryStream();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        encoder.Save(stream);
        return Task.FromResult(stream.ToArray());
    }
}
