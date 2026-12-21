using System;
using System.IO;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length != 3)
        {
            Console.Error.WriteLine("Usage: Ff8.Launcher.Patch <stock launcher> <accessibility runtime> <output launcher>");
            return 2;
        }

        try
        {
            PatchLauncher(args[0], args[1], args[2]);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    private static void PatchLauncher(string originalPath, string runtimePath, string outputPath)
    {
        if (string.Equals(Path.GetFullPath(originalPath), Path.GetFullPath(outputPath),
            StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Choose an output path separate from the stock launcher.");
        }

        byte[] patched = LauncherPatcher.Patch(File.ReadAllBytes(originalPath), runtimePath);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
        File.WriteAllBytes(outputPath, patched);
        Console.WriteLine("Patched the stock launcher for Steam build 8131267.");
    }
}
