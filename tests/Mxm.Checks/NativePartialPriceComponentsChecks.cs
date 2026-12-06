using Mxm.Core;
internal static class NativePartialPriceComponentsChecks
{
    internal static void Run(Action<bool,string> check)
    {
        long h=NativePartialPricePanel.Hour;
        var bars=Enumerable.Range(1,110).Where(i=>i!=106).Select(i=>new NativeClosedMarketBar(i*h,(i+1)*h,100m+i,102m+i,99m+i,101m+i,100+i)).ToArray();
        var panel=new NativePartialPricePanel(new[]{new NativeSourceSeries("X","A",bars)});
        var state=panel.State("X",106*h,106*h+1)!;
        check(NativePartialPriceModel.Supports(state,3)&&!NativePartialPriceModel.Supports(state,7),
            "local state remains supported with no relational panel");
        var label=panel.Label(state,2,108*h);
        check(label.Endpoint.HasValue&&label.Favorable is null&&label.Adverse is null&&label.ObservedBarExtremaOrder is null,
            "exact endpoint retained when intervening path bar is missing");
        var rows=Enumerable.Range(1,40).Select(i=>
        {
            long origin=i*3*h;decimal value=i%2==0?1m:-1m;
            var s=new NativePartialPriceState("T",origin,100m,1m,new decimal?[]{value,0m,0m,0m,0m,null,null,null,null});
            return new NativePartialPriceRow(s,new(origin,origin+h,value,i%3==0?null:value>0m?4m:1m,
                i%3==0?null:value>0m?1m:4m,null));
        }).ToArray();
        var target=new NativePartialPriceState("T",130*h,100m,1m,new decimal?[]{1m,0m,0m,0m,0m,null,null,null,null});
        var ep=NativePartialPriceModel.Estimate(rows,target,130*h+1,NativePriceComponent.Endpoint,3,3);
        var up=NativePartialPriceModel.Estimate(rows,target,130*h+1,NativePriceComponent.Favorable,3,3);
        var down=NativePartialPriceModel.Estimate(rows,target,130*h+1,NativePriceComponent.Adverse,3,3);
        check(ep is {Samples:40,EndpointWithoutPathSamples:13}&&up is {Samples:27}&&down is {Samples:27}&&up.Mean>down.Mean,
            "target-specific training populations and conditional excursion values differ without imputation");
        var baseUp=NativePartialPriceModel.Estimate(rows,target,130*h+1,NativePriceComponent.Favorable,-1,3);
        check(baseUp is not null&&up!.Mean!=baseUp.Mean,"conditional excursion forecast differs from matched unconditional baseline");
        var future=rows.Append(new NativePartialPriceRow(target with {Origin=129*h},new(129*h,130*h+1,999m,999m,999m,null))).ToArray();
        check(NativePartialPriceModel.Estimate(future,target,130*h+1,NativePriceComponent.Endpoint,3,3)==ep,
            "equal-clock future label cannot influence a forecast");
    }
}
