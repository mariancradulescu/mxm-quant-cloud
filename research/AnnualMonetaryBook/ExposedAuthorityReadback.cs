using System.IO.Compression;
using Mxm.Core;

internal static partial class Program
{
    record ExposedAuthorityTarget(string Symbol,long At,string[] Books);
    static int DiagnoseExposedAuthority(string work,string output,bool nativeRealization=false)
    {
        Directory.CreateDirectory(output);
        var env=new EnvironmentData(work,true);
        Check((nativeRealization?env.RobustPolicy&&env.M.AllowAlternativeFx:env.JointPolicy)&&env.M.Resume is null&&env.M.From==1727740800000L&&
            env.M.Until==1733011200000L,"EXPOSED_AUTHORITY_ORIGINAL_SOURCE_SCOPE");
        var targets=Read<ExposedAuthorityTarget[]>(Path.Combine(work,"exposed-targets.json"));
        Check(targets.Length==(nativeRealization?980:5350)&&targets.Select(x=>(x.Symbol,x.At)).Distinct().Count()==targets.Length&&
            targets.All(x=>env.Points.ContainsKey(x.Symbol)&&x.At>=env.M.From&&x.At<env.M.Until&&
                x.Books.Length>0&&x.Books.Distinct().Count()==x.Books.Length),"EXPOSED_TARGET_IDENTITIES");
        var rows=new List<object>();
        var reasons=new Dictionary<string,int>(StringComparer.Ordinal);
        var bySymbol=new Dictionary<string,(int Clocks,int Known,int DirectUnknown,int FxUnknown)>(StringComparer.Ordinal);
        int known=0,unknown=0,directUnknown=0,fxUnknown=0,bookWitnesses=0;
        long scanned=0;
        using var raw=File.OpenRead(Path.Combine(work,env.M.Ticks));
        using var stream=new GZipStream(raw,CompressionMode.Decompress,true);
        using var reader=new BinaryReader(stream);
        Tick? next=Next(reader);
        foreach(var group in targets.GroupBy(x=>x.At).OrderBy(g=>g.Key))
        {
            long at=group.Key;
            while(next is not null&&next.At<=at)
            {
                env.Update(next);next=Next(reader);scanned++;
            }
            foreach(var target in group.OrderBy(x=>x.Symbol,StringComparer.Ordinal))
            {
                var a=env.DiagnoseQuote(target.Symbol,at);
                bool hasQuote=a.Quote is not null,missingDirect=a.Direct.Causes.Length>0;
                bool missingFx=a.Causes.Contains("QUOTE_ASSET_FX_UNAVAILABLE");
                if(hasQuote)known++;else unknown++;
                if(missingDirect)directUnknown++;
                if(missingFx)fxUnknown++;
                bookWitnesses+=target.Books.Length;
                Check(hasQuote?a.Causes.Length==0:a.Causes.Length>0,"EXPOSED_SOURCE_REASON_REQUIRED");
                foreach(var cause in a.Causes)reasons[cause]=reasons.GetValueOrDefault(cause)+1;
                bySymbol.TryGetValue(target.Symbol,out var old);
                bySymbol[target.Symbol]=(old.Clocks+1,old.Known+(hasQuote?1:0),
                    old.DirectUnknown+(missingDirect?1:0),old.FxUnknown+(missingFx?1:0));
                rows.Add(new{target.Symbol,target.At,target.Books,ConditionalQuoteKnown=hasQuote,
                    Authority=a.Public(),
                    FxDependencies=env.CurrencyGraph.Select(c=>new{c.Symbol,c.BaseAsset,c.QuoteAsset,
                        Authority=env.DirectAuthorityAt(c.Symbol,at)}).ToArray(),
                    HistoricalContractCertified=false,RawEquityRestored=false});
            }
        }
        Check(known+unknown==targets.Length&&rows.Count==targets.Length,"EXPOSED_TARGET_COMPLETE");
        Write(Path.Combine(output,"source-authority.json"),rows);
        Write(Path.Combine(output,"summary.json"),new{Study=nativeRealization?"OWNER_NATIVE_REALIZATION_AUTHORITY_1":"OWNER_EXPOSED_AUTHORITY_SOURCE_1",
            Targets=targets.Length,BookSymbolClockWitnesses=bookWitnesses,SourceTicksScanned=scanned,
            ConditionalQuoteKnown=known,ConditionalQuoteUnknown=unknown,DirectUnknown=directUnknown,
            QuoteAssetFxUnknown=fxUnknown,CausesOverlap=true,CauseCounts=reasons,
            BySymbol=bySymbol.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>new{Symbol=x.Key,
                x.Value.Clocks,x.Value.Known,x.Value.DirectUnknown,x.Value.FxUnknown}).ToArray(),
            HistoricalContractCertified=false,HistoricalEquityRestored=false,ContinuousRiskAuthorityRestored=false,
            AdmissionAuthorityRestored=false,OriginalStrategyReplays=0,SourceBrokerRequests=0,Orders=0,
            CloudActivated=false,RealCredentialsUsed=false,NoPriceOrRateValuesPublished=true});
        return 0;
    }
}
