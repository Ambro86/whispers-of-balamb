using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace Ff8.Accessibility.Navigation;

internal sealed record DescriptionClip(string Id, string Target, int Start, int End, long Offset, int Samples, string Hash);

internal sealed class DescriptionBank
{
    private readonly string path;
    private readonly long data;
    private readonly Dictionary<string, DescriptionClip[]> index;
    internal DescriptionClip[] Find(string target) => index.GetValueOrDefault(target);
    internal const string Name = "descriptions-en.f8ad";

    private DescriptionBank(string filename)
    {
        path = filename;
        using var r = new BinaryReader(File.OpenRead(path));
        if (r.ReadUInt32() != 0x44413846 || r.ReadUInt32() != 1) throw new InvalidDataException("Invalid F8AD header");
        int length = r.ReadInt32();
        if (length < 2 || length > 4 * 1024 * 1024) throw new InvalidDataException("Invalid index length");
        var clips = JsonSerializer.Deserialize<DescriptionClip[]>(r.ReadBytes(length));
        data = r.BaseStream.Position;
        if (clips == null || clips.Length == 0 || clips.Length > 16000) throw new InvalidDataException("Invalid clip count");
        var ids = new HashSet<string>();
        foreach (var c in clips)
        {
            if (c == null || string.IsNullOrEmpty(c.Target) || string.IsNullOrEmpty(c.Id) || c.Id.Length > 96 ||
                !ids.Add(c.Id) || c.Start < 0 || c.End <= c.Start || c.End > 3600000 ||
                c.Samples is < 2400 or > 720000 || c.Samples > (c.End - c.Start) * 24 ||
                c.Offset < 0 || c.Offset > r.BaseStream.Length - data - 2L * c.Samples || c.Hash?.Length != 64)
                throw new InvalidDataException("Invalid description entry");
        }
        index = clips.GroupBy(c => c.Target, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.OrderBy(c => c.Start).ToArray(), StringComparer.OrdinalIgnoreCase);
        foreach (var group in index.Values)
            for (int i = 1; i < group.Length; i++)
                if (group[i].Start < group[i-1].End) throw new InvalidDataException("Overlapping cues");
    }

    internal static DescriptionBank TryLoad(string directory, Action<string> log)
    {
        try
        {
            var bank = new DescriptionBank(Path.Combine(directory, Name));
            log("Loaded " + bank.index.Count + " description tracks.");
            return bank;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            log("Audio descriptions unavailable. " + e.Message);
            return null;
        }
    }

    // File reads and verification never run on the Prism or device callback thread.
    internal Task<short[]> Read(DescriptionClip c) => Task.Run(() =>
    {
        try
        {
            using var stream = File.OpenRead(path);
            stream.Position = data + c.Offset;
            var bytes = new byte[c.Samples * 2];
            stream.ReadExactly(bytes);
            if (Convert.ToHexString(SHA256.HashData(bytes)) != c.Hash) return null;
            var pcm = new short[c.Samples];
            Buffer.BlockCopy(bytes, 0, pcm, 0, bytes.Length);
            return pcm;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    });
}
