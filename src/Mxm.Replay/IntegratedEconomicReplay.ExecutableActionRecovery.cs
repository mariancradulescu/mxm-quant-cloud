using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    static IEnumerable<JsonElement> XFrozenRows(string directory,string prefix)
    {
        using var index=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory,prefix+"-index.json")));
        foreach(var part in index.RootElement.EnumerateArray())
        {
            string name=part.GetProperty("File").GetString()!;
            if(Path.GetFileName(name)!=name)throw new InvalidDataException("ACTION_FROZEN_SHARD_PATH");
            string file=Path.Combine(directory,name);
            if(FactorialFileSha(file)!=part.GetProperty("Sha256").GetString())throw new InvalidDataException("ACTION_FROZEN_SHARD_SHA");
            using var rows=JsonDocument.Parse(File.ReadAllBytes(file));
            if(rows.RootElement.GetArrayLength()!=part.GetProperty("Rows").GetInt32())throw new InvalidDataException("ACTION_FROZEN_SHARD_ROSTER");
            foreach(var r in rows.RootElement.EnumerateArray())yield return r.Clone();
        }
    }
    static (string Model,string Symbol,int H,long At) XFrozenKey(JsonElement x)
        =>((x.TryGetProperty("Model",out var m)?m:x.GetProperty("model")).GetString()!,
            x.GetProperty("Symbol").GetString()!,x.GetProperty("H").GetInt32(),x.GetProperty("At").GetInt64());
    public static int RunExecutableActionFrozenReadback(string frozen,string output)
    {
        string directory=Path.Combine(frozen,"CURRENT_EXPOSED");
        var support=XFrozenRows(directory,"support").ToDictionary(XFrozenKey);
        var targets=XFrozenRows(directory,"targets").ToDictionary(XFrozenKey);
        var books=new List<object>();var missing=new List<object>();var parity=new List<object>();
        foreach(string path in Directory.EnumerateFiles(directory,"book-*.json").OrderBy(x=>x,StringComparer.Ordinal))
        {
            using var doc=JsonDocument.Parse(File.ReadAllBytes(path));var root=doc.RootElement;
            string model=root.GetProperty("Policy").GetString()!;int cost=root.GetProperty("Cost").GetInt32();
            var closed=root.GetProperty("Closed").EnumerateArray().ToArray();
            var curve=root.GetProperty("Curve").EnumerateArray().ToArray();var last=curve[^1];
            int debts=root.GetProperty("FundingDebts").GetArrayLength(),unresolved=root.GetProperty("Unresolved").GetArrayLength();
            bool complete=debts==0&&unresolved==0&&last.GetProperty("FundingKnown").GetBoolean();
            decimal gross=closed.Sum(x=>x.GetProperty("GrossEur").GetDecimal()),net=closed.Sum(x=>x.GetProperty("NetEur").GetDecimal());
            decimal cash=last.GetProperty("CashEur").GetDecimal();
            if(complete&&Math.Abs(cash-300m-net)>1e-14m)throw new InvalidDataException("ACTION_FROZEN_BOOK_CASH_IDENTITY");
            books.Add(new{Source="CURRENT_EXPOSED",Policy=model,Cost=cost,File=Path.GetFileName(path),Sha256=FactorialFileSha(path),
                Trades=closed.Length,Gross=gross,BookedClosedNet=net,BookedCash=cash,
                FullyReconciledClosedNet=complete?(decimal?)net:null,FullyReconciledCash=complete?(decimal?)cash:null,
                Unresolved=unresolved,FundingDebts=debts,
                UnknownEquityClocks=curve.Count(x=>x.GetProperty("ConditionalEquityEur").ValueKind==JsonValueKind.Null),
                MaximumSampledDrawdown=curve.Max(x=>x.GetProperty("MaximumSampledDrawdown").GetDecimal()),
                ContinuousDrawdownCertified=false,OriginalPolicyReplayed=false});
            if(cost!=2)continue;
            foreach(var f in closed)
            {
                string id=f.GetProperty("PositionId").GetString()!;var origin=NPositionOrigin(id);
                var key=(model,origin.Symbol,origin.H,origin.At);
                if(!support.TryGetValue(key,out var s))throw new InvalidDataException("ACTION_FROZEN_FORECAST_NOT_CONSERVED");
                if(s.GetProperty("LatestAvailableAt").GetInt64()>=origin.At)throw new InvalidDataException("ACTION_FROZEN_PREMATURE_FORECAST");
                if(!targets.TryGetValue(key,out var t))
                {
                    missing.Add(new{PositionId=id,model,origin.Symbol,origin.H,origin.At,
                        ClosedAt=f.GetProperty("ClosedAt").GetInt64(),
                        ClosedBeforeDiagnosticHorizon=f.GetProperty("ClosedAt").GetInt64()<origin.At+origin.H*InfoHour,
                        BookedNet=f.GetProperty("NetEur").GetDecimal(),ForecastNet=s.GetProperty("ForecastNet").GetDecimal(),
                        Role=s.GetProperty("Role").GetString(),CurrentAction=s.GetProperty("CurrentAction").GetString(),
                        Cause="V1_REPORT_AND_LEARNING_PATH_COUPLED_TO_UNNEEDED_FUTURE_OHLC",
                        PositionRetainedInFullPortfolio=true});
                    continue;
                }
                var y=t.GetProperty("Outcome");
                if(y.ValueKind==JsonValueKind.Null){parity.Add(new{PositionId=id,Tested=false,Status=t.GetProperty("Status").GetString()});continue;}
                bool supported=y.GetProperty("ProtectionPathComplete").GetBoolean()&&y.GetProperty("FundingComplete").GetBoolean();
                bool entry=y.GetProperty("OpenedAt").GetInt64()==f.GetProperty("OpenedAt").GetInt64();
                bool exit=y.GetProperty("ClosedAt").GetInt64()==f.GetProperty("ClosedAt").GetInt64();
                decimal? delta=supported?f.GetProperty("NetEur").GetDecimal()-y.GetProperty("Net").GetDecimal():null;
                parity.Add(new{PositionId=id,Tested=supported,SameEntry=entry,SameExit=exit,DeltaNet=delta,
                    Matched=supported&&entry&&exit&&Math.Abs(delta!.Value)<=1e-14m});
            }
        }
        var predictive=targets.Select(k=>(Row:k.Value,Support:support[k.Key]))
            .Where(x=>x.Row.GetProperty("Outcome").ValueKind!=JsonValueKind.Null)
            .Select(x=>(x.Row,x.Support,Outcome:x.Row.GetProperty("Outcome")))
            .Where(x=>x.Outcome.GetProperty("ProtectionPathComplete").GetBoolean()&&x.Outcome.GetProperty("FundingComplete").GetBoolean())
            .GroupBy(x=>(Model:x.Row.GetProperty("Model").GetString(),H:x.Row.GetProperty("H").GetInt32()))
            .Select(g=>new{g.Key.Model,g.Key.H,Rows=g.Count(),
                NativeTargetMse=g.Average(x=>JSq(x.Support.GetProperty("ForecastNet").GetDecimal()-x.Outcome.GetProperty("Net").GetDecimal())),
                IncompleteTargetsNotImputed=true}).ToArray();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{
            Study="OWNER_EXECUTABLE_ACTION_FROZEN_READBACK_1",FrozenCommit="b4693f5649d0e8767d90b2faa129eefee3ab0a6e",
            Books=books,MissingNativeTargets=missing,TargetPortfolioParity=parity,SupportedNativePredictionMetrics=predictive,
            ForecastsConserved=support.Count,TargetsConserved=targets.Count,
            MarginalInformationAndProbabilitySeriesNotConservedBeforeOriginalAbort=true,
            LostSeriesReconstructibleFromOriginalSource=true,OriginalPolicyReplayed=false,OriginalBytesChanged=false,
            Orders=0,SourceBrokerRequests=0,CloudActivated=false,IndependentConfirmation=false},Json));
        Console.WriteLine("ACTION_FROZEN_READBACK "+JsonSerializer.Serialize(new{Books=books,
            MissingNativeTargets=missing,ParityAppearances=parity.Count,Forecasts=support.Count,Targets=targets.Count},Json));
        return 0;
    }
}
