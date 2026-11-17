using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using SkiaSharp;
using System.Runtime.InteropServices;

namespace PigPigMe.Desktop;
internal sealed class AnimatedAsset : Image, IDisposable
{
    private readonly List<WriteableBitmap> frames = [];
    private int[] delays = [];
    private int frame;
    private readonly DispatcherTimer timer = new();
    public AnimatedAsset()
    {
        Stretch = Stretch.Uniform;
        timer.Tick += (_, _) =>
        {
            if (frames.Count < 2) return;
            frame = (frame + 1) % frames.Count;
            Source = frames[frame]; timer.Interval = TimeSpan.FromMilliseconds(delays[frame]);
        };
    }
    public void Load(string path)
    {
        DisposeFrames();
        if (new FileInfo(path).Length > 32 * 1024 * 1024) throw new InvalidDataException("素材超过 32 MB。");
        using var stream = File.OpenRead(path);
        using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException("无法读取图片。");
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        long bytesPerFrame = (long)info.Width * info.Height * 4;
        if (bytesPerFrame <= 0 || bytesPerFrame > 32 * 1024 * 1024) throw new InvalidDataException("素材分辨率过大。");
        int count = Math.Max(1, codec.FrameCount);
        if (bytesPerFrame * count > 64 * 1024 * 1024) count = 1;
        var metadata = codec.FrameInfo;
        delays = new int[count];
        using var decoded = new SKBitmap(info);
        for (int index = 0; index < count; index++)
        {
            var status = codec.GetPixels(info, decoded.GetPixels(), new SKCodecOptions(index));
            if (status is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) throw new InvalidDataException("图片解码失败。");
            var bitmap = new WriteableBitmap(new PixelSize(info.Width, info.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            using (var framebuffer = bitmap.Lock())
            {
                var pixels = decoded.Bytes;
                for (int row = 0; row < info.Height; row++)
                    Marshal.Copy(pixels, row * decoded.RowBytes, framebuffer.Address + row * framebuffer.RowBytes, info.Width * 4);
            }
            frames.Add(bitmap);
            delays[index] = metadata.Length > index ? Math.Clamp(metadata[index].Duration, 40, 10000) : 100;
        }
        frame = 0; Source = frames[0];
        if (frames.Count > 1) { timer.Interval = TimeSpan.FromMilliseconds(delays[0]); timer.Start(); }
    }
    private void DisposeFrames() { timer.Stop(); Source = null; foreach (var item in frames) item.Dispose(); frames.Clear(); }
    public void Dispose() => DisposeFrames();
}
