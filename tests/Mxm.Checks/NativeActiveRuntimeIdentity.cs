using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using Mxm.Core;
internal static class NativeActiveRuntimeIdentity
{
    [ModuleInitializer]
    internal static void Emit()
    {
        string? core=typeof(NativeFundedLedger).Assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName;
        string? checks=typeof(NativeActiveRuntimeIdentity).Assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName;
        if(Environment.Version.Major<10||core!=".NETCoreApp,Version=v10.0"||checks!=core)
            throw new InvalidOperationException("MXM_ACTIVE_RUNTIME_FRAMEWORK_REGRESSION");
        Console.Error.WriteLine("MXM_ACTIVE_NATIVE_RUNTIME "+JsonSerializer.Serialize(new {
            Runtime=RuntimeInformation.FrameworkDescription,Version=Environment.Version.ToString(),CoreFramework=core,ChecksFramework=checks}));
    }
}
