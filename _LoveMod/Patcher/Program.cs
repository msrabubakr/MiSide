using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

// MiSidePeaceMode.dll: input characterLimit konstantalarini xavfsiz almashtirish.
// il.Replace EMAS (u branchlarni buzadi) — instruction JOYIDA mutatsiya qilinadi:
//   ins.OpCode = Ldc_I4; ins.Operand = yangiQiymat;
// Shunda branch'lar hali ham o'sha ob'ektga ishora qiladi va IL buzilmaydi.
// Ishlatish: PeaceModePatcher.exe <kirish.dll> <chiqish.dll> <yangiLimit>

class Program
{
    static int Main(string[] args)
    {
        if (args.Length < 3)
        {
            Console.WriteLine("Ishlatish: PeaceModePatcher.exe <in.dll> <out.dll> <limit>");
            return 1;
        }

        string inPath = args[0], outPath = args[1];
        int newLimit = int.Parse(args[2]);

        var resolver = new DefaultAssemblyResolver();
        foreach (var dir in new[] {
            System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(inPath)),
            @"D:\MiSide\BepInEx\core",
            @"D:\MiSide\BepInEx\interop" })
        {
            if (dir != null && System.IO.Directory.Exists(dir)) resolver.AddSearchDirectory(dir);
        }

        var asm = AssemblyDefinition.ReadAssembly(inPath, new ReaderParameters { AssemblyResolver = resolver });
        int patched = 0;

        foreach (var type in asm.MainModule.Types.SelectMany(AllTypes))
        {
            foreach (var method in type.Methods)
            {
                if (!method.HasBody) continue;
                var instrs = method.Body.Instructions;

                for (int i = 0; i < instrs.Count; i++)
                {
                    var ins = instrs[i];
                    if (ins.Operand is MethodReference mr && mr.Name == "set_characterLimit")
                    {
                        // oldingi ldc instructionlarni topamiz (branch shoxobchalari)
                        for (int j = i - 1; j >= 0 && j >= i - 8; j--)
                        {
                            var prev = instrs[j];
                            if (IsLdcI4(prev))
                            {
                                int oldVal = LdcValue(prev);
                                // JOYIDA mutatsiya: branchlar shu ob'ektga bog'langan
                                prev.OpCode = OpCodes.Ldc_I4;
                                prev.Operand = newLimit;
                                Console.WriteLine($"O'zgartirildi: {type.Name}.{method.Name} @ IL_{prev.Offset:X4}: {oldVal} -> {newLimit}");
                                patched++;
                            }
                        }
                    }
                }
            }
        }

        asm.Write(outPath);
        Console.WriteLine($"Patch qilindi: {patched} ta. Natija: {outPath}");
        return patched > 0 ? 0 : 2;
    }

    static bool IsLdcI4(Instruction i) =>
        i.OpCode == OpCodes.Ldc_I4 || i.OpCode == OpCodes.Ldc_I4_S ||
        (i.OpCode.Code >= Code.Ldc_I4_0 && i.OpCode.Code <= Code.Ldc_I4_8) ||
        i.OpCode == OpCodes.Ldc_I4_M1;

    static int LdcValue(Instruction i)
    {
        if (i.OpCode == OpCodes.Ldc_I4) return (int)i.Operand;
        if (i.OpCode == OpCodes.Ldc_I4_S) return (sbyte)i.Operand;
        if (i.OpCode == OpCodes.Ldc_I4_M1) return -1;
        // Ldc_I4_0..8
        return i.OpCode.Code - Code.Ldc_I4_0;
    }

    static System.Collections.Generic.IEnumerable<TypeDefinition> AllTypes(TypeDefinition t)
    {
        yield return t;
        foreach (var n in t.NestedTypes.SelectMany(AllTypes)) yield return n;
    }
}
