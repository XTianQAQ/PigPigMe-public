namespace PigPigMe.Core;

// Restore the visible item, not its old row number, when a list changes underneath it.
public sealed record ListPosition(string[] Keys, int TopIndex, double RowFraction, string? SelectedKey, int SelectedIndex)
{
    public static ListPosition Capture(string[] keys, double pixels, int rowHeight, int selectedIndex)
    {
        var row = Math.Max(0, pixels) / Math.Max(1, rowHeight);
        return new(keys, (int)row, row - Math.Floor(row), selectedIndex >= 0 && selectedIndex < keys.Length ? keys[selectedIndex] : null, selectedIndex);
    }
    public double RestorePixels(string[] keys, int rowHeight, int pageHeight)
    {
        if (keys.Length == 0) return 0;
        var positions = keys.Select((key, index) => (key, index)).ToDictionary(p => p.key, p => p.index);
        var index = -1;
        for (var i = TopIndex; i < Keys.Length; i++)
            if (positions.TryGetValue(Keys[i], out var found)) { index = found; break; }
        if (index < 0)
            for (var i = Math.Min(TopIndex - 1, Keys.Length - 1); i >= 0; i--)
                if (positions.TryGetValue(Keys[i], out var found)) { index = found; break; }
        if (index < 0) return 0;
        return Math.Clamp((index + RowFraction) * rowHeight, 0, Math.Max(0, keys.Length * rowHeight - pageHeight));
    }
    public int RestoreSelection(string[] keys)
    {
        if (SelectedKey == null || keys.Length == 0) return -1;
        var index = Array.IndexOf(keys, SelectedKey);
        return index >= 0 ? index : Math.Min(SelectedIndex, keys.Length - 1);
    }
}
