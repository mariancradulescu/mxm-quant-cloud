using System;
using System.Linq;
using Mxm.Core;
public static class NativeAdaptiveVolumeDomainChecks
{
    public static void Run(Action<bool,string> check)
    {
        var c=new NativeObservedContractTerms("X","EUR",100,1m,1m,10m,1m,4,0,1,0,null,0,
            0,0m,0m,2,24,0,3,false,0);
        var q=new LedgerQuote("X",200,100m,101m,1m,1m,0m,0m,5m);
        var v=new[]{new NativeObservedVolume(1m,5m,4m),new NativeObservedVolume(3m,12m,16m),
            new NativeObservedVolume(5m,10m,10m),new NativeObservedVolume(5m,11m,11m),
            new NativeObservedVolume(2.5m,5m,5m)};
        var a=NativeAdaptiveVolumeDomain.Enumerate(c,v,q,1,"SRC");
        check(a.Select(x=>x.Units).SequenceEqual(new[]{1m,3m})&&a[1].ConservativeMarginEur==15m,
            "adaptive volume uses exact contract-grid margin observations and conservative current envelope");
        check(NativeAdaptiveVolumeDomain.Find(c,v,q,-1,3m,"SRC") is null,
            "adaptive volume cannot infer short margin from long margin");
        check(NativeAdaptiveVolumeDomain.Find(c,v,q,1,2m,"SRC") is null,
            "adaptive volume does not interpolate an unobserved size");
        check(NativeAdaptiveVolumeDomain.Enumerate(c,v,q with {At=99},1,"SRC").Length==0,
            "adaptive volume cannot use future dated contract");
    }
}
