using System.Globalization;
using System.Text.Json;
static class Program
{
    static int Main(string[] args)
    {
        if(args.Length!=1)throw new ArgumentException("VECTOR_PATH");
        var values=new List<decimal>{0,1,-1,decimal.MaxValue,decimal.MinValue,.1m,-.1m,.0000000000000000000000000001m,
            283.17501955273773073463275314m,7922816251426433759354395033.5m,2.5m,3.5m};
        uint state=12983309;
        uint Next(){state=unchecked(state*1664525+1013904223);return state;}
        for(int i=0;i<64;i++)values.Add(new decimal(unchecked((int)Next()),unchecked((int)Next()),unchecked((int)Next()),Next()%2==0,(byte)(Next()%29)));
        var vectors=new List<object>();
        foreach(var a in values)foreach(var b in values)foreach(string kind in new[]{"ADD","SUB","MUL","DIV"})
        {
            decimal? result=null;string? error=null;
            try{result=kind switch{"ADD"=>a+b,"SUB"=>a-b,"MUL"=>a*b,"DIV"=>a/b,_=>throw new ArgumentException()};}
            catch(OverflowException){error="OverflowError";}catch(DivideByZeroException){error="ZeroDivisionError";}
            vectors.Add(new{Kind=kind,A=a.ToString(CultureInfo.InvariantCulture),B=b.ToString(CultureInfo.InvariantCulture),
                Value=result?.ToString(CultureInfo.InvariantCulture),Error=error});
        }
        using var output=File.Create(args[0]);
        JsonSerializer.Serialize(output,new{Runtime=Environment.Version.ToString(),Contract="MXM_DOTNET_DECIMAL96_MONETARY_ARITHMETIC_V1",Vectors=vectors});
        Console.WriteLine("DECIMAL96_NATIVE_VECTORS "+vectors.Count);return 0;
    }
}
