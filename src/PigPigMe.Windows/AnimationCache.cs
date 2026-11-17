using System.Drawing.Imaging;

namespace PigPigMe.Windows;

// Hold at most two decoders and at most 8 MiB of estimated decoded frames.
// A single larger current animation is allowed, but is never retained when left.
internal sealed class AnimationCache : IDisposable
{
    private const long Budget = 8 * 1024 * 1024;
    private readonly LinkedList<(string Path, AnimationAsset Asset)> entries = [];
    public long EstimatedBytes => entries.Sum(e => e.Asset.EstimatedBytes);
    public int Count => entries.Count;

    public AnimationAsset Get(string path)
    {
        var node = entries.First;
        while (node != null)
        {
            if (node.Value.Path == path)
            {
                entries.Remove(node); entries.AddFirst(node);
                return node.Value.Asset;
            }
            node = node.Next;
        }
        // Free the previous decoder before allocating a potentially large one.
        while (entries.Count > 0 && (entries.Count >= 2 || EstimatedBytes > Budget / 2)) EvictLast();
        var loaded = new AnimationAsset(path);
        while (entries.Count > 0 && EstimatedBytes + loaded.EstimatedBytes > Budget) EvictLast();
        entries.AddFirst((path, loaded));
        return loaded;
    }

    public void Trim() { while (entries.Count > 0) EvictLast(); }
    private void EvictLast() { entries.Last!.Value.Asset.Dispose(); entries.RemoveLast(); }
    public void Dispose() => Trim();
}

internal sealed class AnimationAsset : IDisposable
{
    private readonly MemoryStream stream;
    private readonly int[] delays;
    private int selectedFrame = -1;
    public Image Image { get; }
    public int FrameCount { get; }
    public long EstimatedBytes { get; }

    public AnimationAsset(string path)
    {
        var info = new FileInfo(path);
        if (info.Length > 16 * 1024 * 1024) throw new InvalidDataException("单张素材过大。");
        stream = new MemoryStream(File.ReadAllBytes(path), false);
        try
        {
            Image = Image.FromStream(stream, false, true);
            if (Image.Width > 4096 || Image.Height > 4096) throw new InvalidDataException("素材分辨率过大。");
            FrameCount = Image.FrameDimensionsList.Contains(FrameDimension.Time.Guid) ? Image.GetFrameCount(FrameDimension.Time) : 1;
            if (FrameCount > 1000) throw new InvalidDataException("动画帧数过多。");
            EstimatedBytes = (long)Image.Width * Image.Height * 4 * FrameCount;
            delays = Enumerable.Repeat(100, FrameCount).ToArray();
            if (FrameCount > 1)
            {
                try
                {
                    var bytes = Image.GetPropertyItem(0x5100)?.Value;
                    if (bytes != null)
                        for (int i = 0; i < Math.Min(FrameCount, bytes.Length / 4); i++)
                            delays[i] = (int)Math.Clamp((long)BitConverter.ToUInt32(bytes, i * 4) * 10, 20, 10000);
                }
                catch (ArgumentException) { }
            }
        }
        catch { Image?.Dispose(); stream.Dispose(); throw; }
    }

    public bool Select(int frame)
    {
        if (selectedFrame == frame) return false;
        if (FrameCount > 1) Image.SelectActiveFrame(FrameDimension.Time, frame);
        selectedFrame = frame;
        return true;
    }

    public int Delay(int frame, bool lowPower) => Math.Max(delays[frame], lowPower ? 80 : 40);
    public int CycleDuration(bool lowPower) => delays.Sum(delay => Math.Max(delay, lowPower ? 80 : 40));
    public void Dispose() { Image.Dispose(); stream.Dispose(); }
}
