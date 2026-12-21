// Dumps type, field, property and method signatures from a BepInEx interop assembly
// to plain text so they can be grepped. Usage: InteropDump <assembly.dll> <out.txt>
using System;
using System.IO;
using System.Linq;
using Mono.Cecil;

var asm = AssemblyDefinition.ReadAssembly(args[0]);
using var w = new StreamWriter(args[1]);
foreach (var t in asm.MainModule.GetTypes().OrderBy(t => t.FullName))
{
    if (t.Name == "<Module>") continue;
    var kind = t.IsEnum ? "enum" : t.IsInterface ? "interface" : t.IsValueType ? "struct" : "class";
    w.WriteLine($"{kind} {t.FullName} : {t.BaseType?.FullName}{string.Concat(t.Interfaces.Select(i => ", " + i.InterfaceType.FullName))}");
    if (t.IsEnum)
    {
        foreach (var f in t.Fields.Where(f => f.HasConstant)) w.WriteLine($"  {f.Name} = {f.Constant}");
        continue;
    }
    // Interop exposes game fields as properties; NativeFieldInfoPtr_* fields are plumbing.
    foreach (var p in t.Properties)
        w.WriteLine($"  prop {(p.GetMethod?.IsStatic ?? p.SetMethod?.IsStatic ?? false ? "static " : "")}{p.PropertyType.FullName} {p.Name}");
    foreach (var m in t.Methods.Where(m => !m.IsGetter && !m.IsSetter))
    {
        var cc = m.CustomAttributes.FirstOrDefault(a => a.AttributeType.Name == "CallerCountAttribute");
        w.WriteLine($"  method {(m.IsStatic ? "static " : "")}{m.ReturnType.FullName} {m.Name}({string.Join(", ", m.Parameters.Select(p => p.ParameterType.FullName + " " + p.Name))})");
    }
}
