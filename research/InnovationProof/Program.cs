using System.Text.Json;
using Mxm.Core;
static void Need(bool b,string code){if(!b)throw new Exception(code);}
long start=1_780_000_000_000L;
NativeClosedMarketBar[] Bars(int k)=>Enumerable.Range(0,100).Select(i=>{
    decimal a=100m+k+i*.01m+(decimal)Math.Sin(i*.5+k)*.15m;
    decimal z=a+(decimal)Math.Sin(i*.7+k)*.1m;
    return new NativeClosedMarketBar(start+i*3_600_000L,start+(i+1)*3_600_000L,a,Math.Max(a,z)+.1m,Math.Min(a,z)-.1m,z,100+i);
}).ToArray();
var tape=Enumerable.Range(0,7).Select(k=>new NativeSourceSeries("S"+k,null,Bars(k))).ToArray();
long now=start+101*3_600_000L;
NativeSourceSeries[] Acquire()
{
    // An acquisition boundary, rather than a preassembled event prefix.
    // The local fixture pages model native LoadMoreHistory; Cloud acquisition is a separate adapter.
    var rows=new List<NativeSourceSeries>();
    foreach(var s in tape)
    {
        var pages=new List<NativeClosedMarketBar>();
        for(int end=s.Bars.Length;end>0&&pages.Count<72;end-=12)
            pages.InsertRange(0,s.Bars.Skip(Math.Max(0,end-12)).Take(Math.Min(12,end)));
        rows.Add(s with {Bars=pages.TakeLast(72).ToArray()});
    }
    return rows.ToArray();
}
if(args is ["--snapshot"])
{
    Console.WriteLine(JsonSerializer.Serialize(NativeReconstructibleInnovation.Forecast(Acquire(),"S0",now,NativeReconstructibleInnovation.Peer)));
    return;
}
string FreshProcess()
{
    using var process=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("dotnet")
    {ArgumentList={typeof(Program).Assembly.Location,"--snapshot"},RedirectStandardOutput=true,UseShellExecute=false})!;
    string result=process.StandardOutput.ReadToEnd();process.WaitForExit();Need(process.ExitCode==0,"FRESH_PROCESS_ACQUISITION");
    return result;
}
Need(FreshProcess()==FreshProcess(),"ISOLATED_PROCESS_MODEL_RECONSTRUCTION");
var first=Acquire();
var forecast=NativeReconstructibleInnovation.Forecast(first,"S0",now,NativeReconstructibleInnovation.Peer);
Need(forecast is {Samples:>=30,ValidationSamples:>=10},"MATURED_ALL_OPPORTUNITY_SUPPORT");
var before=JsonSerializer.Serialize(forecast);
var weak=new WeakReference(first);first=null!;forecast=null;
GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
var rebuilt=NativeReconstructibleInnovation.Forecast(Acquire(),"S0",now,NativeReconstructibleInnovation.Peer);
Need(before==JsonSerializer.Serialize(rebuilt),"REACQUIRED_DETERMINISTIC_MODEL");
bool future=false;try{NativeReconstructibleInnovation.Forecast(tape,"S0",start+90*3_600_000L,NativeReconstructibleInnovation.Peer);}catch(ArgumentException){future=true;}
Need(future,"FUTURE_BAR_REJECTED");
var duplicate=tape.Append(tape[0]).ToArray();bool dup=false;
try{NativeReconstructibleInnovation.Forecast(duplicate,"S0",now,NativeReconstructibleInnovation.Peer);}catch(ArgumentException){dup=true;}
Need(dup,"DUPLICATE_SYMBOL_REJECTED");
var truncated=tape.Select(s=>s with{Bars=s.Bars.TakeLast(12).ToArray()}).ToArray();
Need(NativeReconstructibleInnovation.Forecast(truncated,"S0",now,NativeReconstructibleInnovation.Peer) is null,"INSUFFICIENT_HISTORY_UNKNOWN");
// Session breaks are native missing intervals, not missing price values to interpolate.
var sessioned=Enumerable.Range(0,360).Select(i=>{
    long t=start+(i/6*24L+i%6)*3_600_000L;decimal p=100m+(decimal)Math.Sin(i*.4m is var angle?(double)angle:0d);
    return new NativeClosedMarketBar(t,t+3_600_000L,p,p+.2m,p-.2m,p+.05m,100);
}).ToArray();
long resumed=sessioned[^1].CloseAt+3_600_000L;
var acquired=NativeClosedInformationalHistory.Read(resumed,sessioned.Length,i=>sessioned[i].OpenAt,i=>sessioned[i],
    NativeReconstructibleInnovation.MaximumNativeHistoryBars);
Need(acquired.Length>200&&acquired.Zip(acquired.Skip(1),(a,b)=>a.CloseAt!=b.OpenAt).Any(x=>x),"SESSION_GAPS_PRESERVED");
Need(acquired.All(b=>b.CloseAt<resumed)&&!acquired.Contains(sessioned[^1]),"NO_FORMING_OR_FUTURE_BAR");
var stock=NativeReconstructibleInnovation.Forecast(new[]{new NativeSourceSeries("STOCK",null,acquired)},"STOCK",resumed,NativeReconstructibleInnovation.Shock);
Need(stock is {Samples:>=30},"SESSIONED_MODEL_RECONSTRUCTIBLE_WITHOUT_INTERPOLATION");
var watch=System.Diagnostics.Stopwatch.StartNew();
for(int i=0;i<20;i++)foreach(var s in tape)
    NativeReconstructibleInnovation.Forecast(tape,s.Symbol,now,NativeReconstructibleInnovation.Peer);
watch.Stop();
Console.WriteLine(JsonSerializer.Serialize(new{Checks=8,Model=rebuilt,PagedHistoryAcquisition=true,
    PriorChildProcessTerminated=true,SeparateProcessReacquisitionParity=true,ModelRebuildParity=true,FullPolicyRamLossMonetaryRecovery=false,
    ActualCloudHistoryExecuted=false,Repeated140ForecastMilliseconds=watch.Elapsed.TotalMilliseconds,Orders=0,CloudActivated=false}));
