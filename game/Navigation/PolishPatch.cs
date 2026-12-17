using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Ff8.Accessibility.Navigation;

// Balamb.pl's Remastered Steam patch 1.0 occupies the English resource slot.
// Match its tiny title table, not the size of an entire repacked game archive.
// No game or translation files are installed or changed by this probe.
internal static class PolishPatch
{
    private const string TitlePath = @"data\lang-en\texts.txt";
    private const string TitleDigest = "6022BF81FC8F3D4F1EA39CA0FD1AD7F950F8D59870EF14D6B36228447D330828";

    internal static bool Active(string directory, string gameLanguage)
    {
        if (gameLanguage != "en" || string.IsNullOrEmpty(directory)) return false;
        try
        {
            using var archive = new FileStream(Path.Combine(directory, "main.zzz"), FileMode.Open,
                FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 32768);
            using var index = new BinaryReader(archive, Encoding.ASCII);
            int count = index.ReadInt32();
            if (count is <= 0 or > 100000) return false;
            Span<byte> name = stackalloc byte[512];
            long startOfData = archive.Length;
            long marker = -1;
            for (int i = 0; i < count; i++)
            {
                int length = index.ReadInt32();
                if (length is <= 0 or > 512 || archive.Position + length + 12 > startOfData ||
                    archive.Position > 16 * 1024 * 1024) return false;
                archive.ReadExactly(name[..length]);
                long offset = index.ReadInt64();
                uint size = index.ReadUInt32();
                if (offset < 0 || offset > archive.Length - size) return false;
                if (size != 0) startOfData = Math.Min(startOfData, offset);
                if (length != TitlePath.Length ||
                    !Encoding.ASCII.GetString(name[..length]).Replace('/', '\\')
                        .Equals(TitlePath, StringComparison.OrdinalIgnoreCase)) continue;
                if (size != 30 || marker != -1) return false;
                marker = offset;
            }
            if (archive.Position > startOfData || marker < archive.Position) return false;
            archive.Position = marker;
            Span<byte> table = stackalloc byte[30];
            archive.ReadExactly(table);
            return Convert.ToHexString(SHA256.HashData(table)) == TitleDigest;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }
}
