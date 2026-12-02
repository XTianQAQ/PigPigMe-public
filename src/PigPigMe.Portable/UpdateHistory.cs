using System.Text.Json;

namespace PigPigMe.Portable;

public sealed record UpdateHistory(string LastSeenTag, UpdateNotes? PendingNotes = null)
{
    public static UpdateHistory? Load(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var history = JsonSerializer.Deserialize<UpdateHistory>(File.ReadAllText(path));
            return ReleaseUpdates.IsReleaseTag(history?.LastSeenTag) ? history : null;
        }
        catch (JsonException) { return null; }
    }

    public bool NeedsNotesFor(string currentTag) => ReleaseUpdates.CompareTags(currentTag, LastSeenTag) > 0;

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(this));
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}
