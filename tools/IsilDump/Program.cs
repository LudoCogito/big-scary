// Writes Cpp2IL's ISIL dump (disassembly plus lifted IR, one file per type) for a game build.
// Usage: IsilDump <GameAssembly.dll> <global-metadata.dat> <unity version> <output dir>
using System;
using AssetRipper.Primitives;
using Cpp2IL.Core;
using Cpp2IL.Core.OutputFormats;

Cpp2IL.Core.Logging.Logger.InfoLog += (m, s) => Console.Write($"[{s}] {m}");
Cpp2IL.Core.Logging.Logger.WarningLog += (m, s) => Console.Write($"[warn {s}] {m}");
Cpp2IL.Core.Logging.Logger.ErrorLog += (m, s) => Console.Write($"[error {s}] {m}");
Cpp2IlApi.Init();
Cpp2IlApi.InitializeLibCpp2Il(args[0], args[1], UnityVersion.Parse(args[2]), false);
new IsilDumpOutputFormat().DoOutput(Cpp2IlApi.CurrentAppContext, args[3]);
Console.WriteLine("done");
