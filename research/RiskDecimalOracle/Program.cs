using System.Text.Json;
using System.Globalization;

// Observer only; no reference to trading or source adapters.
// Exact expression from original revision c3479505d58a8c1cd849a5d480f84a28924c802b,
// blob e7c26b34617466efc06eb3b937630a03ea17e5cd.
static decimal? Value(JsonElement e,string key)
{
    var v=e.GetProperty(key);
    return v.ValueKind==JsonValueKind.Null?null:v.GetDecimal();
}
static decimal? Beyond(decimal? net,decimal? reserve)
    =>net is decimal n&&reserve is decimal risk?Math.Max(0m,-n-risk):null;
static int[]? Bits(decimal? d)=>d.HasValue?decimal.GetBits(d.Value):null;
static string? Exact(decimal? d)=>d?.ToString(CultureInfo.InvariantCulture);
if(args.Length==1&&args[0]=="--check")
{
    const decimal net=-7.1234567890123456789012345678m;
    const decimal expected=6.1234567890123456789012345678m;
    if(Beyond(net,1m)!=expected||Beyond(null,1m)!=null||
       Beyond(-3m,4m)!=0m||Beyond(-7m,4m)!=3m||
       1.1234567890123456789012345678m-(-2m)!=3.1234567890123456789012345678m)
        throw new InvalidOperationException("RISK_NATIVE_DECIMAL_FIXTURE");
    Console.WriteLine("RISK_NATIVE_DECIMAL_FIXTURE_SUCCESS");
    return;
}
if(args.Length!=2&&!(args.Length==3&&args[0]=="--exposure-segments"))throw new ArgumentException("RISK_ORACLE_ARGUMENTS");
try
{
    if(args.Length==3)
    {
        using var source=JsonDocument.Parse(File.ReadAllText(args[1]));var values=new List<object>();
        foreach(var x in source.RootElement.EnumerateArray())
        {
            decimal reference=Value(x,"Reference")!.Value,residual=Value(x,"Residual")!.Value,
                reserve=Value(x,"Reserve")!.Value;
            decimal Loss(decimal net)=>Math.Max(0m,reference-net-residual);
            decimal final=Loss(Value(x,"Final")!.Value),fill=Loss(Value(x,"Fill")!.Value);
            bool known=x.GetProperty("FundingKnown").GetBoolean();
            values.Add(new{FinalLoss=final,FinalOverrun=Math.Max(0m,final-reserve),
                FillLoss=known?(decimal?)fill:null,FillOverrun=known?(decimal?)Math.Max(0m,fill-reserve):null});
        }
        File.WriteAllBytes(args[2],JsonSerializer.SerializeToUtf8Bytes(values));return;
    }
    using var stream=File.OpenRead(args[0]);
    using var doc=JsonDocument.Parse(stream);
    var rows=new List<object>();
    foreach(var book in doc.RootElement.GetProperty("CommonBooks").EnumerateArray())
    {
        string id=book.GetProperty("Id").GetString()!;
        if(id is not ("COMPONENT_NET_COMPLETE_PATH" or "COMPONENT_NET_RECONCILED_PATH"))continue;
        int index=0;
        foreach(var e in book.GetProperty("Details").GetProperty("Episodes").EnumerateArray())
        {
            var n=Value(e,"NetEur");var r=Value(e,"ReservedRiskAtFillEur");
            var stored=Value(e,"LossBeyondReserveEur");var value=Beyond(n,r);
            rows.Add(new{Book=id,Index=index++,PositionId=e.GetProperty("PositionId").GetString(),
                Net=Exact(n),Reserve=Exact(r),Stored=Exact(stored),Native=Exact(value),
                NetBits=Bits(n),ReserveBits=Bits(r),StoredBits=Bits(stored),NativeBits=Bits(value),
                OriginalNetToken=e.GetProperty("NetEur").GetRawText(),
                OriginalReserveToken=e.GetProperty("ReservedRiskAtFillEur").GetRawText(),
                OriginalStoredToken=e.GetProperty("LossBeyondReserveEur").GetRawText(),
                NativeMatches=stored==value});
        }
    }
    File.WriteAllBytes(args[1],JsonSerializer.SerializeToUtf8Bytes(rows));
}
catch(Exception ex)
{
    // Do not write protected operands, identities or exception messages to logs.
    Console.Error.WriteLine("RISK_NATIVE_ORACLE_FAILED "+ex.GetType().Name);
    Environment.ExitCode=1;
}
