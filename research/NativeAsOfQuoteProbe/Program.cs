using System.Text.Json;
using Mxm.Core;
var rows=new List<object>();
void Test(string name,NativeAsOfBidAskTick[] ticks,long at,long age,string expected,long? stamp=null)
{
    var r=NativeAsOfBidAsk.Resolve(ticks.Length,at,age,i=>ticks[i]);
    if(r.Status!=expected||r.Tick?.At!=stamp)throw new InvalidDataException("ASOF_PROOF_"+name);
    rows.Add(new{Name=name,r.Status,SelectedAt=r.Tick?.At,r.RowsRead,r.TimestampGroupWitnessed});
}
Test("future_tick_does_not_hide_eligible_past",new[]{new NativeAsOfBidAskTick(1,1m,2m),new(2,2m,3m),new(5,5m,6m)},3,30,"SUPPORTED_ASOF",2);
Test("complete_latest_group_conflict",new[]{new NativeAsOfBidAskTick(1,1m,2m),new(2,2m,3m),new(2,2.1m,3m)},3,30,"CONFLICTING_ASOF_TIMESTAMP_GROUP");
Test("stale_not_relaxed",new[]{new NativeAsOfBidAskTick(1,1m,2m),new(2,2m,3m)},33,30,"STALE_ASOF_OBSERVATION");
Test("missing_left_group_witness",new[]{new NativeAsOfBidAskTick(2,2m,3m),new(2,2m,3m)},3,30,"ASOF_GROUP_LEFT_BOUNDARY_UNWITNESSED");
Test("invalid_group",new[]{new NativeAsOfBidAskTick(1,1m,2m),new(2,3m,2m)},3,30,"INVALID_ASOF_TIMESTAMP_GROUP");
Test("nonmonotone_suffix",new[]{new NativeAsOfBidAskTick(1,1m,2m),new(4,4m,5m),new(3,3m,4m)},4,30,"SCANNED_SUFFIX_NON_MONOTONE");
Console.WriteLine(JsonSerializer.Serialize(new{Study="NATIVE_ASOF_SOURCE_GROUP_PROOF_1",Rows=rows,Synthetic=true,OnStartExecuted=false,Orders=0,CloudActivated=false}));
