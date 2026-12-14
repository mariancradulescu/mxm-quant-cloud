using System.IO.Compression;
using Mxm.Core;
internal static partial class Program
{
    static void VerifyPreparedAnnualMoney()
    {
        // A later full-year consumer can concatenate existing gzip members
        // without repeating source decode. Verify the actual native reader.
        using var buffer=new MemoryStream();
        void Member(long at)
        {
            using var gz=new GZipStream(buffer,CompressionLevel.Fastest,true);
            using var w=new BinaryWriter(gz,System.Text.Encoding.UTF8,true);
            w.Write(at);w.Write(0);w.Write((byte)0);w.Write(100000L);
        }
        Member(100);Member(200);buffer.Position=0;
        using var input=new GZipStream(buffer,CompressionMode.Decompress,true);
        using var reader=new BinaryReader(input);
        Check(Next(reader) is {At:100,Value:100000}&&Next(reader) is {At:200,Value:100000}&&Next(reader) is null,
            "ANNUAL_PREPARED_NATIVE_GZIP_MEMBER_CONTINUITY");
        Console.WriteLine("ANNUAL_PREPARED_NATIVE_GZIP_MEMBER_CONTINUITY_PASS");
    }
    static int ReadPreparedAnnualMoney(string work,string output,long expectedRows)
    {
        var env=new EnvironmentData(work);
        Check(env.M.Resume is null&&env.RobustPolicy&&env.M.Symbols.Length==13&&env.M.AllowAlternativeFx&&
            env.M.From<env.M.Until&&env.M.Until-env.M.From<=31*Day&&expectedRows>0,"ANNUAL_PREPARED_NATIVE_INPUT_SCOPE");
        long count=0,last=-1,groups=0,probe=env.M.From+15000L;
        long sampleUntil=Math.Min(env.M.Until,env.M.From+7*Day);
        int lastSymbol=-1,lastSide=-1;
        var direct=new long[13];var money=new long[13];var probes=0;
        void Observe(long at)
        {
            for(int i=0;i<env.M.Symbols.Length;i++)
            {
                string symbol=env.M.Symbols[i];
                if(env.Direct(symbol,at) is not null)direct[i]++;
                if(env.Quote(symbol,at) is not null)money[i]++;
            }
            probes++;
        }
        using var raw=File.OpenRead(Path.Combine(work,env.M.Ticks));
        using var gz=new GZipStream(raw,CompressionMode.Decompress);
        using var reader=new BinaryReader(gz);Tick? next=Next(reader);
        while(next is not null)
        {
            long at=next.At;
            while(probe<at&&probe<sampleUntil){Observe(probe);probe+=Hour;}
            Check(at>=env.M.From&&at<env.M.Until&&at>last,"ANNUAL_PREPARED_TIMESTAMP_SCOPE");
            last=at;groups++;lastSymbol=-1;lastSide=-1;
            do
            {
                var t=next;
                Check(t.Symbol>=0&&t.Symbol<13&&t.Side<=1&&t.Value>=0&&
                    (t.Symbol>lastSymbol||t.Symbol==lastSymbol&&t.Side>lastSide),"ANNUAL_PREPARED_TICK_ORDER_OR_CONFLICT");
                lastSymbol=t.Symbol;lastSide=t.Side;count++;
                if(at<sampleUntil)env.Update(t);
                next=Next(reader);
            }while(next is not null&&next.At==at);
            if(probe==at&&probe<sampleUntil){Observe(probe);probe+=Hour;}
        }
        while(probe<sampleUntil){Observe(probe);probe+=Hour;}
        Check(count==expectedRows&&direct.Sum()>0&&money.Sum()>0,"ANNUAL_PREPARED_NATIVE_READBACK_COUNT_AND_CONSUMPTION");
        Write(output,new{env.M.From,env.M.Until,NativeTickRows=count,TimestampGroups=groups,LastTickAt=last,
            QuoteProbeFrom=env.M.From,QuoteProbeUntil=sampleUntil,ProbeClocks=probes,
            BySymbol=env.M.Symbols.Select((s,i)=>new{Symbol=s,DirectKnown=direct[i],ConditionalMonetaryQuoteKnown=money[i],
                DirectUnknown=probes-direct[i],ConditionalMoneyUnknown=probes-money[i]}).ToArray(),
            NativeEnvironmentDataConsumed=true,AllPreparedTickRowsRead=true,QuoteSamplingOnly=true,
            HistoricalContractAuthorityCertified=false,ContinuousDrawdownCertified=false,PortfolioEvaluated=false,
            OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0});
        Console.WriteLine("ANNUAL_PREPARED_NATIVE_READBACK_ROWS "+count+" CONDITIONAL_QUOTES "+money.Sum());
        return 0;
    }
}
