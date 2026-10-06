using System.Text;
using System.Text.Json;
using RegretPill.Shared;

namespace RegretPill.Core;

// Per-frame atomic rename makes a partial write invisible to the receiver.
// The inbox is scoped to a single session. No installed game files are touched.
public sealed class FileBridge
{
    public const int MaxPendingFrames = 128;
    public string Inbox { get; }
    public FileBridge(GamePaths paths, string sessionId)
    { Inbox = paths.Inbox(sessionId); Directory.CreateDirectory(Inbox); }

    public bool Write(StateFrame frame)
    {
        StateProtocol.Validate(frame);
        if (Directory.EnumerateFiles(Inbox, "*.json").Take(MaxPendingFrames).Count() >= MaxPendingFrames) return false;
        var json = JsonSerializer.Serialize(frame, StateProtocol.Json);
        if (Encoding.UTF8.GetByteCount(json) > StateProtocol.MaxFrameBytes) throw new FormatException("Frame is too large.");
        string destination = Path.Combine(Inbox, frame.Sequence.ToString("D16") + ".json");
        string temporary = destination + ".tmp";
        File.WriteAllText(temporary, json, new UTF8Encoding(false));
        File.Move(temporary, destination, true);
        return true;
    }

    public IReadOnlyList<(StateFrame? Frame, string? Error)> Drain()
    {
        var result = new List<(StateFrame?, string?)>();
        foreach (var file in Directory.EnumerateFiles(Inbox, "*.json").OrderBy(f => f, StringComparer.Ordinal).Take(64))
        {
            try
            {
                if (new FileInfo(file).Length > StateProtocol.MaxFrameBytes) throw new FormatException("Frame is too large.");
                result.Add((StateProtocol.Parse(File.ReadAllText(file)), null));
            }
            catch (Exception ex) when (ex is FormatException or JsonException or ArgumentException)
            { result.Add((null, "invalid_frame: " + ex.Message)); }
            // Process only files atomically committed by the producer, never *.tmp files.
            File.Delete(file);
        }
        return result;
    }
}
