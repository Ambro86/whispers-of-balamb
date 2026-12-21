using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

/// <summary>
/// The launcher patch shared by the Windows setup tool (Program, .NET 8) and the Proton
/// starter (.NET Framework 4.8 on Wine Mono). Keep it to APIs both frameworks have.
/// </summary>
internal static class LauncherPatcher
{
    internal const string StockSha256 = "0527a368c9cc893671fa841dc521bb399078b2f951f4d8ba94c1702b879377fd";
    internal const string PatchedSha256 = "a72bd44ea198dfe45460dbd3d58298cc2d874a7950e34e0b01211b7976613051";

    internal static string Sha256(byte[] data)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
    }

    /// <summary>
    /// Applies the accessibility hooks to the stock launcher's bytes and returns the patched
    /// assembly. Nothing is written to disk: the Windows setup saves the result through
    /// Program, and the Proton starter loads it straight from memory.
    /// </summary>
    internal static byte[] Patch(byte[] original, string runtimePath)
    {
        if (!string.Equals(Sha256(original), StockSha256, StringComparison.OrdinalIgnoreCase))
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


        var output = new MemoryStream();
        stock.Write(output);
        byte[] patched = output.ToArray();

        using var result = ModuleDefinition.ReadModule(new MemoryStream(patched));
        if (result.Architecture != stock.Architecture ||
            result.Attributes != stock.Attributes ||
            !stock.Resources.Select(resource => resource.Name).SequenceEqual(result.Resources.Select(resource => resource.Name)))
        {
            throw new InvalidOperationException("The patched launcher did not retain the stock architecture or resources.");
        }

        return patched;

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
