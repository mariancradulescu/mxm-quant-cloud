using System.Text.Json;
using System.Text.Json.Serialization;

var options=new JsonSerializerOptions{NumberHandling=JsonNumberHandling.AllowReadingFromString};
// Monetary arithmetic readback only: no predictor, price, source, broker or
// portfolio replay. Preserve native decimal intermediate rounding exactly.
if(args.Length==1&&args[0]=="--check")
{
    decimal a=1.1234567890123456789012345678m,b=-2m;
    if(a-b!=3.1234567890123456789012345678m)throw new Exception("NATIVE_DECIMAL_SCALE_PARITY");
    Console.WriteLine("NATIVE_DECIMAL_29_DIGIT_SUBTRACTION_VERIFIED");return;
}
if(args.Length!=2)throw new ArgumentException("INPUT_AND_OUTPUT_REQUIRED");
var rows=JsonSerializer.Deserialize<Input[]>(File.ReadAllText(args[0]),options)??throw new ArgumentException("ROWS_REQUIRED");
var result=rows.Select(x=>
{
    decimal Loss(decimal net)=>Math.Max(0m,x.Reference-net-x.Residual);
    decimal final=Loss(x.Final),fill=Loss(x.Fill);
    return new Output(final,Math.Max(0m,final-x.Reserve),x.FundingKnown?fill:null,
        x.FundingKnown?Math.Max(0m,fill-x.Reserve):null);
}).ToArray();
File.WriteAllText(args[1],JsonSerializer.Serialize(result));
record Input(decimal Reference,decimal Final,decimal Residual,decimal Reserve,decimal Fill,bool FundingKnown);
record Output(decimal FinalLoss,decimal FinalOverrun,decimal? FillLoss,decimal? FillOverrun);
