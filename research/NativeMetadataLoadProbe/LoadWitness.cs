using System;
using System.Runtime.CompilerServices;
internal static class LoadWitness
{
    [ModuleInitializer]
    internal static void Initialize()=>Console.WriteLine("MXM_METADATA_MODULE_INITIALIZER_OBSERVED");
}
