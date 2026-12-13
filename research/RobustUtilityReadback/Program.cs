using Mxm.Core;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
if(args.Length!=2)throw new ArgumentException("UTILITY_READBACK_ARGS");
decimal Money(JsonElement value)=>value.ValueKind==JsonValueKind.String?
    decimal.Parse(value.GetString()!,CultureInfo.InvariantCulture):value.GetDecimal();
long Clock(JsonElement value)=>value.ValueKind==JsonValueKind.String?
    long.Parse(value.GetString()!,CultureInfo.InvariantCulture):value.GetInt64();
var inputs=JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(args[0]))!;
var results=new List<object>();int missing=0;
foreach(string path in inputs)
{
    byte[] bytes=File.ReadAllBytes(path);string sourceHash=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    using var doc=JsonDocument.Parse(bytes);int index=0;
    foreach(var row in doc.RootElement.EnumerateArray())
    {
        int ordinal=index++;
        if(!row.TryGetProperty("ScenarioNetEur",out var nets)||!row.TryGetProperty("ScenarioWeights",out var weights)||
            !row.TryGetProperty("ScenarioDays",out var days)||!row.TryGetProperty("EquityEur",out var equity)||
            nets.ValueKind!=JsonValueKind.Array||equity.ValueKind==JsonValueKind.Null){missing++;continue;}
        decimal[] n=nets.EnumerateArray().Select(Money).ToArray(),w=weights.EnumerateArray().Select(Money).ToArray();
        long[] d=days.EnumerateArray().Select(Clock).ToArray();decimal e=Money(equity);
        if(n.Length==0){missing++;continue;}
        var utility=NativeRobustEconomicUtility.Evaluate(n,w,d,e,calendarDistances:true);
        var mass=Enumerable.Range(0,n.Length).GroupBy(i=>d[i]).Select(g=>g.Sum(i=>w[i])).ToArray();
        results.Add(new{SourceFile=Path.GetFileName(path),Row=ordinal,SourceRowsSha256=sourceHash,
            Cases=n.Length,DayMassRange=mass.Max()-mass.Min(),DayMassRelativeRange=(mass.Max()-mass.Min())/w.Sum(),
            utility.MeanEur,utility.LowerMeanEur,utility.DownsideEur,utility.PositiveProbability,utility.Days,utility.Origins,
            ExpectedLog=double.IsFinite(utility.ExpectedLog)?(double?)utility.ExpectedLog:null,
            LowerExpectedLog=double.IsFinite(utility.LowerExpectedLog)?(double?)utility.LowerExpectedLog:null,
            AdmissionGate=utility.LowerMeanEur>0m&&utility.LowerExpectedLog>0d,
            FinancialOrStatisticalQualification=false});
    }
}
File.WriteAllText(args[1],JsonSerializer.Serialize(new{Schema="MXM_AUTHENTIC_UTILITY_OPERAND_READBACK_V1",SourceFiles=inputs.Length,
    Rows=results.Count,RowsWithoutDistribution=missing,Results=results,EconomicReplays=0,SourceBrokerRequests=0,
    IndependentConfirmation=false,Orders=0,CloudActivated=false}));
Console.WriteLine("AUTHENTIC_UTILITY_READBACK_FILES="+inputs.Length+" ROWS="+results.Count);
