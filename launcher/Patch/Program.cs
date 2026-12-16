using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

internal static class Program
{
    internal const string StockSha256 = "0527a368c9cc893671fa841dc521bb399078b2f951f4d8ba94c1702b879377fd";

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

        byte[] original = File.ReadAllBytes(originalPath);
        string originalHash = Convert.ToHexString(SHA256.HashData(original));
        if (!string.Equals(originalHash, StockSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("This patch expects the original Steam build 8131267 launcher.");
        }

        using var stock = ModuleDefinition.ReadModule(new MemoryStream(original));
        using var runtime = ModuleDefinition.ReadModule(runtimePath);
        TypeDefinition launcher = stock.GetType("FF8_Launcher.FF8Launcher");
        TypeDefinition settings = stock.GetType("FF8_Launcher.Setting");
        TypeDefinition bootstrap = runtime.GetType("Ff8.Launcher.Accessibility.Bootstrap");

        var entryPoint = stock.EntryPoint;
        entryPoint.Body.GetILProcessor().InsertBefore(entryPoint.Body.Instructions[0],
            Instruction.Create(OpCodes.Call, Hook("EnableFrameworkAccessibility")));
        AttachOnReturn(Method(launcher, ".ctor", 0), Hook("AttachLauncher"));
        AttachOnReturn(Method(settings, ".ctor", 0), Hook("AttachSettings"));
        AttachOnReturn(Method(launcher, "FocusOnlyOne", 1), Hook("LauncherSelectionChanged"), OpCodes.Ldarg_1);
        AttachOnReturn(Method(launcher, "CustomButton_OnMouseHover", 2), Hook("LauncherButtonHovered"), OpCodes.Ldarg_1);
        InstallWindowMessageHandler(Method(launcher, "WndProc", 1), Hook("HandleLauncherWindowMessage"));
        InstallAccessibleObjectFactory(launcher, Hook("CreateLauncherAccessibleObject"));
        MethodDefinition settingsDesigner = Method(settings, "InitializeComponent", 0);
        ReplaceSettingsControlConstructors(settingsDesigner,
            runtime.GetType("Ff8.Launcher.Accessibility.AccessibleSettingsButton"), "System.Windows.Forms.Button", 3);
        ReplaceSettingsControlConstructors(settingsDesigner,
            runtime.GetType("Ff8.Launcher.Accessibility.AccessibleSettingsTrackBar"), "System.Windows.Forms.TrackBar", 1);


        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
        stock.Write(outputPath);

        using var result = ModuleDefinition.ReadModule(outputPath);
        if (result.Architecture != stock.Architecture ||
            result.Attributes != stock.Attributes ||
            !stock.Resources.Select(resource => resource.Name).SequenceEqual(result.Resources.Select(resource => resource.Name)))
        {
            throw new InvalidOperationException("The patched launcher did not retain the stock architecture or resources.");
        }

        Console.WriteLine("Patched the stock launcher for Steam build 8131267.");

        MethodReference Hook(string name) =>
            stock.ImportReference(bootstrap.Methods.Single(candidate => candidate.Name == name));
    }

    private static MethodDefinition Method(TypeDefinition type, string name, int parameterCount) =>
        type.Methods.Single(candidate => candidate.Name == name && candidate.Parameters.Count == parameterCount);

    private static void AttachOnReturn(MethodDefinition method, MethodReference hook, OpCode? extraArgument = null)
    {
        method.Body.SimplifyMacros();
        ILProcessor il = method.Body.GetILProcessor();
        var returns = method.Body.Instructions.Where(item => item.OpCode == OpCodes.Ret).ToArray();
        if (returns.Length == 0)
        {
            throw new InvalidOperationException("No return instruction found in " + method.FullName);
        }

        foreach (Instruction originalReturn in returns)
        {
            // Preserve branch targets that jump directly to the original return.
            originalReturn.OpCode = OpCodes.Ldarg_0;
            Instruction after = originalReturn;
            if (extraArgument.HasValue)
            {
                after = Instruction.Create(extraArgument.Value);
                il.InsertAfter(originalReturn, after);
            }

            Instruction call = Instruction.Create(OpCodes.Call, hook);
            il.InsertAfter(after, call);
            il.InsertAfter(call, Instruction.Create(OpCodes.Ret));
        }

        method.Body.OptimizeMacros();
    }

    private static void InstallWindowMessageHandler(MethodDefinition method, MethodReference hook)
    {
        method.Body.SimplifyMacros();
        ILProcessor il = method.Body.GetILProcessor();
        Instruction stockStart = method.Body.Instructions[0];
        il.InsertBefore(stockStart, Instruction.Create(OpCodes.Ldarg_0));
        il.InsertBefore(stockStart, Instruction.Create(OpCodes.Ldarg_1));
        il.InsertBefore(stockStart, Instruction.Create(OpCodes.Call, hook));
        il.InsertBefore(stockStart, Instruction.Create(OpCodes.Brfalse, stockStart));
        il.InsertBefore(stockStart, Instruction.Create(OpCodes.Ret));
        method.Body.OptimizeMacros();
    }

    private static void ReplaceSettingsControlConstructors(
        MethodDefinition initializer, TypeDefinition accessibleType, string stockType, int expectedCount)
    {
        MethodDefinition constructor = Method(accessibleType, ".ctor", 0);
        Instruction[] sites = initializer.Body.Instructions.Where(instruction =>
            instruction.OpCode == OpCodes.Newobj &&
            instruction.Operand is MethodReference original &&
            original.DeclaringType.FullName == stockType &&
            original.Parameters.Count == 0).ToArray();
        if (sites.Length != expectedCount)
        {
            throw new InvalidOperationException("Unexpected number of Options controls for " + stockType);
        }

        MethodReference replacement = initializer.Module.ImportReference(constructor);
        foreach (Instruction site in sites)
        {
            site.Operand = replacement;
        }
    }


    private static void InstallAccessibleObjectFactory(TypeDefinition launcher, MethodReference hook)
    {
        var method = new MethodDefinition("CreateAccessibilityInstance",
            MethodAttributes.Family | MethodAttributes.Virtual | MethodAttributes.HideBySig,
            hook.ReturnType);
        launcher.Methods.Add(method);
        ILProcessor il = method.Body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, hook);
        il.Emit(OpCodes.Ret);
    }
}
