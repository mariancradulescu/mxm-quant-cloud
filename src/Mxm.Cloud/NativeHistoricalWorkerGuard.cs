using System;
namespace Mxm.Cloud;
public sealed record NativeHistoricalWorkerGuardReceipt(bool Allowed,string Reason,string Mode,
    string AlgoFramework,string CoreFramework,string Runtime,bool HistoricalValidationOnly)
{
    public bool OrdersEnabled=>false;
    public bool CredentialIsolationCertified=>false;
}
public static class NativeHistoricalWorkerGuard
{
    public static NativeHistoricalWorkerGuardReceipt Assess(string mode,string algoFramework,string coreFramework,
        Version runtime,bool historicalOnly)
    {
        const string expected=".NETCoreApp,Version=v10.0";
        string reason=algoFramework!=expected||coreFramework!=expected||runtime.Major<10?
            "NATIVE_NET10_RUNTIME_OR_MODULE_MISMATCH":
            historicalOnly&&mode is not ("SilentBacktesting" or "VisualBacktesting" or "Optimization")?
                "HISTORICAL_VALIDATION_BUILD_REFUSES_NONHISTORICAL_MODE":"NATIVE_STARTUP_MODULE_AND_MODE_SUPPORTED";
        return new(reason=="NATIVE_STARTUP_MODULE_AND_MODE_SUPPORTED",reason,mode,algoFramework,coreFramework,
            runtime.ToString(),historicalOnly);
    }
}
