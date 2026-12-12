using System;
namespace Mxm.Core;
public sealed record NativeAsOfBidAskTick(long At,decimal Bid,decimal Ask);
public sealed record NativeAsOfBidAskSelection(string Status,NativeAsOfBidAskTick? Tick,int RowsRead,bool TimestampGroupWitnessed);
// Read the complete last eligible timestamp group, with an earlier timestamp
// witnessing its left boundary. Future ticks never replace an as-of observation.
public static class NativeAsOfBidAsk
{
    public static NativeAsOfBidAskSelection Resolve(int count,long at,long maximumAgeMs,Func<int,NativeAsOfBidAskTick> read)
    {
        if(count<0||at<=0||maximumAgeMs<0)throw new ArgumentException("ASOF_QUOTE_DOMAIN");
        long? previous=null,selected=null;NativeAsOfBidAskTick? quote=null;int rows=0;
        bool conflict=false,invalid=false;
        for(int i=count-1;i>=0;i--)
        {
            var t=read(i);rows++;
            if(previous is long prior&&t.At>prior)return new("SCANNED_SUFFIX_NON_MONOTONE",null,rows,false);
            previous=t.At;
            if(t.At>at)continue;
            if(t.At<=0)return new("INVALID_ASOF_TIMESTAMP_GROUP",null,rows,false);
            if(selected is null)
            {
                selected=t.At;quote=t;
                if(at-t.At>maximumAgeMs)return new("STALE_ASOF_OBSERVATION",null,rows,false);
            }
            if(t.At<selected.Value)
            {
                if(invalid)return new("INVALID_ASOF_TIMESTAMP_GROUP",null,rows,true);
                return conflict?new("CONFLICTING_ASOF_TIMESTAMP_GROUP",null,rows,true):new("SUPPORTED_ASOF",quote,rows,true);
            }
            invalid|=t.At<=0||t.Bid<=0m||t.Ask<t.Bid;
            conflict|=quote!.Bid!=t.Bid||quote.Ask!=t.Ask;
        }
        return new(selected is null?"NO_OBSERVATION_AT_OR_BEFORE_CLOCK":"ASOF_GROUP_LEFT_BOUNDARY_UNWITNESSED",null,rows,false);
    }
}
