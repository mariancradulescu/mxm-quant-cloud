using System;
using System.Runtime.CompilerServices;
internal static class LoadWitness
{
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage","CA2255",Justification="Intentional executable module-load witness in an isolated metadata-only research probe; no strategy authority.")]
    [ModuleInitializer]
    internal static void Initialize()=>Console.WriteLine("MXM_METADATA_MODULE_INITIALIZER_OBSERVED");
}
