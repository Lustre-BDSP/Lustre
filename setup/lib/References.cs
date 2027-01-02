// The assemblies a phone's player builds the game's code against (setup/lib/references.py): the desktop player's own, with their types and signatures
// but no code; DOTween's files stay as their maker made them, whose terms allow no changed copies to be passed on. The phone's player is compiled and has none of its own (docs/PORTING_ANDROID.md); the edit layer only reads names, signatures and
// attributes in them, so the game assembly comes out the same.
using System;
using System.IO;
using System.Linq;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Code.Cil;
using AsmResolver.PE.DotNet.Cil;

static class References
{
    // our own stand-ins for the Switch's types: their code goes into the game assembly (Lustre.Graft.PhoneReferences)
    static readonly string[] Whole = { "UnityEngine.SwitchModule.dll", "DOTween.dll", "DOTweenPro.dll", "DemiLib.dll" };

    static int Main(string[] args)
    {
        Directory.CreateDirectory(args[1]);
        long before = 0, after = 0;
        int count = 0;
        foreach (var file in Directory.GetFiles(args[0], "*.dll").OrderBy(f => f, StringComparer.Ordinal))
        {
            string to = Path.Combine(args[1], Path.GetFileName(file));
            if (Whole.Contains(Path.GetFileName(file)))
            {
                File.Copy(file, to, true);
                before += new FileInfo(file).Length;
                after += new FileInfo(to).Length;
                count++;
                continue;
            }
            ModuleDefinition module;
            try { module = ModuleDefinition.FromFile(file); }
            catch (BadImageFormatException) { continue; }                  // (a native library)
            foreach (var method in module.GetAllTypes().SelectMany(t => t.Methods))
                if (method.CilMethodBody != null)
                {
                    var body = new CilMethodBody();
                    body.Instructions.Add(CilOpCodes.Ldnull);
                    body.Instructions.Add(CilOpCodes.Throw);
                    method.CilMethodBody = body;
                }
            module.Resources.Clear();
            module.DebugData.Clear();
            module.Write(to);
            before += new FileInfo(file).Length;
            after += new FileInfo(to).Length;
            count++;
        }
        Console.WriteLine("references: " + count + " assemblies, " + before / 1048576 + " MB -> " + after / 1048576 + " MB");
        return count == 0 ? 1 : 0;
    }
}
