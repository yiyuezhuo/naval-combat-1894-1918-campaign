using System.IO;
using System.IO.Compression;
using System.Xml;
using System.Xml.Serialization;
using NavalCombatCore;

namespace NavalCombat.Application;

/// <summary>A single immutable end-of-battle state. No active recorder or initial scenario is needed.</summary>
public sealed class NavalReplay
{
    const int Magic = 0x3352434E; // NCR3
    const int MaxBytes = 128 * 1024 * 1024;
    static readonly XmlSerializer Serializer = new(typeof(NavalGameState));
    readonly byte[] state;
    public string Title { get; }
    public DateTime Start { get; }
    public TimeSpan Offset { get; }
    public int Duration { get; }

    NavalReplay(string title, DateTime start, TimeSpan offset, int duration, byte[] data)
    {
        if (duration < 0 || duration > 7 * 86400 || offset.TotalHours is < -14 or > 14 ||
            data.Length == 0 || data.Length > MaxBytes) throw new InvalidDataException("Invalid naval replay.");
        Title = title ?? "";
        Start = start;
        Offset = offset;
        Duration = duration;
        state = data;
    }

    public static NavalReplay FromState(NavalGameState final, string title = "", TimeSpan offset = default)
    {
        var scenario = final.scenarioState;
        var start = scenario.beginDateTime;
        if (start == default || start > scenario.dateTime)
            throw new InvalidDataException("No battle start time.");
        using var output = new MemoryStream();
        using (var zip = new GZipStream(output, CompressionLevel.Fastest, true))
            Serializer.Serialize(zip, final);
        return new(title, start, offset, checked((int)(scenario.dateTime - start).TotalSeconds), output.ToArray());
    }

    internal NavalGameState CreateDisplay()
    {
        using var zip = new GZipStream(new MemoryStream(state, false), CompressionMode.Decompress);
        using var xml = XmlReader.Create(zip, new XmlReaderSettings {
            DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 512L * 1024 * 1024
        });
        var model = (NavalGameState)Serializer.Deserialize(xml);
        if (model?.scenarioState == null || model.scenarioState.beginDateTime != Start ||
            model.scenarioState.dateTime != Start.AddSeconds(Duration) || model.shipLogs.Count == 0)
            throw new InvalidDataException("Replay header does not match its battle.");
        return model;
    }

    public void Save(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true);
        w.Write(Magic);
        w.Write(Title);
        w.Write(Start.ToBinary());
        w.Write(Offset.Ticks);
        w.Write(Duration);
        w.Write(state.Length);
        w.Write(state);
    }

    public static bool HasCurrentFormat(Stream stream)
    {
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, true);
        return stream.Length >= 4 && r.ReadInt32() == Magic;
    }

    public static NavalReplay Load(Stream stream)
    {
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, true);
        if (r.ReadInt32() != Magic) throw new InvalidDataException("Unsupported naval replay format.");
        string title = r.ReadString();
        DateTime start = DateTime.FromBinary(r.ReadInt64());
        TimeSpan offset = TimeSpan.FromTicks(r.ReadInt64());
        int duration = r.ReadInt32(), size = r.ReadInt32();
        if (size <= 0 || size > MaxBytes) throw new InvalidDataException("Invalid replay size.");
        var bytes = r.ReadBytes(size);
        if (bytes.Length != size) throw new EndOfStreamException();
        return new(title, start, offset, duration, bytes);
    }
}
