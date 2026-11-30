namespace Mxm.Core;

// Alternative signal sources, not certified expected monetary returns.
// Use only aligned and witnessed completed bars. No selection by realized P/L.
internal static class NativePredictiveSignalSources
{
    internal static int Expansion(NativeClosedMarketBar[] fast,NativeClosedMarketBar[] medium,NativeClosedMarketBar[] slow,bool activity)
    {
        if(fast.Length<5||medium.Length<7||slow.Length<3)return 0;
        // The last M15 bar is not used to define its own compression range.
        var prior=medium.Skip(medium.Length-4).Take(3).ToArray();
        var earlier=medium.Skip(medium.Length-7).Take(3).ToArray();
        if(prior.Any(b=>b.High<=b.Low)||earlier.Any(b=>b.High<=b.Low))return 0;
        decimal compact=prior.Max(b=>b.High)-prior.Min(b=>b.Low);
        decimal reference=earlier.Max(b=>b.High)-earlier.Min(b=>b.Low);
        if(compact>=reference)return 0;
        var last=medium[^1];var f=fast[^1];
        int side=last.Close>prior.Max(b=>b.High)?1:last.Close<prior.Min(b=>b.Low)?-1:0;
        if(side==0||side*(f.Close-f.Open)<=0m||side*(slow[^1].Close-slow[0].Open)<=0m||
            last.High-last.Low<=prior.Average(b=>b.High-b.Low))return 0;
        // V33 tests relative activity jointly with the breakout hypothesis;
        // the RANGE variant uses only price and higher-timeframe direction.
        if(activity&&(last.TickVolume<=prior.Average(b=>(decimal)b.TickVolume)||
            f.TickVolume<=fast.Take(fast.Length-1).Average(b=>(decimal)b.TickVolume)))return 0;
        return side;
    }

    internal static int LagDirection(decimal[] local,decimal[] peer)
    {
        if(local.Length!=peer.Length||local.Length<5)return 0;
        int state=Math.Sign(peer[^1]);if(state==0)return 0;
        // The most recent peer bar predicts the next, unobserved local bar.
        // Train solely on earlier peer bars with completed successor labels.
        var labels=new List<decimal>();
        for(int i=0;i<local.Length-1;i++)
            if(Math.Sign(peer[i])==state)labels.Add(local[i+1]);
        if(labels.Count<3)return 0;
        decimal mean=labels.Average();
        decimal sem=(decimal)Math.Sqrt(labels.Sum(x=>Math.Pow((double)(x-mean),2))/(labels.Count*(labels.Count-1d)));
        return Math.Abs(mean)>sem?Math.Sign(mean):0;
    }

    internal static int CrossAssetLag(Ucp1MarketFrame m,Ucp1Frame? frame,long at)
    {
        if(frame is null||m.OfficialAssetClass is null)return 0;
        NativeBarWindow? History(Ucp1MarketFrame p)=>
            p.ClosedBars?.DecisionAt==at?p.EconomicTransitionWindows?.Where(w=>w.Timeframe==NativeBarTimeframe.H1&&w.Ready&&
                w.Bars.Length>=5&&w.Bars.All(b=>b.CloseAt<at)).OrderByDescending(w=>w.Bars.Length).FirstOrDefault()
                ??NativeEconomicMechanisms.Window(p,NativeBarTimeframe.H1,at):null;
        var local=History(m);if(local is null||local.Bars.Length<5)return 0;
        var rows=local.Bars.TakeLast(24).ToArray();
        if(rows.Any(b=>b.Open<=0m)||rows.Skip(1).Where((b,i)=>rows[i].CloseAt!=b.OpenAt).Any())return 0;
        var peers=frame.Markets.Where(p=>p.Symbol!=m.Symbol&&p.OfficialAssetClass is not null&&p.OfficialAssetClass!=m.OfficialAssetClass)
            .Select(p=>(Class:p.OfficialAssetClass!,Window:History(p))).Where(p=>p.Window is not null&&p.Window.ExpectedCloseAt==local.ExpectedCloseAt)
            .Select(p=>(p.Class,Bars:p.Window!.Bars.ToDictionary(b=>(b.OpenAt,b.CloseAt))))
            .Where(p=>rows.All(b=>p.Bars.TryGetValue((b.OpenAt,b.CloseAt),out var q)&&q.Open>0m))
            .GroupBy(p=>p.Class,StringComparer.Ordinal).ToArray();
        if(peers.Length<2)return 0;
        decimal Move(NativeClosedMarketBar b)=>(b.Close-b.Open)/b.Open;
        // Equal class weight; identical constituent universe across all clocks.
        // A class with many instruments cannot dominate solely by its size.
        var mean=rows.Select(b=>peers.Average(g=>g.Average(p=>Move(p.Bars[(b.OpenAt,b.CloseAt)])))).ToArray();
        return LagDirection(rows.Select(Move).ToArray(),mean);
    }
}
