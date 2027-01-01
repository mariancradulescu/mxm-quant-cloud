// R0 feasibility aggregates tool (Dev 2024-10-01..2025-10-01 only; aggregates only; no network; no orders).
// Modes:
//   --selftest                                              deterministic synthetic checks (CI)
//   parity-csv --ticks F --symbols A,B --h1 O --m5 O         C# side of the bar parity GATE (Core NativeTickBarAggregator)
//   aggregate --plan P --out O                               mxm.r0.feasibility-aggregates.v1
using System.Buffers.Binary;
using Mxm.Core;

namespace Mxm.Research.R0;

internal sealed class R0Failure : Exception
{
    public string Code { get; }
    public R0Failure(string code) : base(code) { Code = code; }
}

internal static class Program
{
    internal const int ExitOk = 0, ExitFail = 3, ExitUsage = 64;

    public static int Main(string[] args)
    {
        try
        {
            if (args.Length == 1 && args[0] == "--selftest") return SelfTest.Run();
            if (args.Length >= 1 && args[0] == "parity-csv")
            {
                var a = ParseArgs(args, 1);
                ParityCsv.Run(Req(a, "--ticks"), Req(a, "--symbols").Split(','), Req(a, "--h1"), Req(a, "--m5"));
                return ExitOk;
            }
            if (args.Length >= 1 && args[0] == "divergence-csv")
            {
                var a = ParseArgs(args, 1);
                R0Runner.EmitDivergenceOnly(Req(a, "--ticks"), Req(a, "--symbols").Split(','), long.Parse(Req(a, "--from"), CultureInfo.InvariantCulture),
                    long.Parse(Req(a, "--to"), CultureInfo.InvariantCulture), Req(a, "--terms"), Req(a, "--out-dir"));
                return ExitOk;
            }
            if (args.Length >= 1 && args[0] == "aggregate")
            {
                var a = ParseArgs(args, 1);
                R0Runner.RunFromPlanFile(Req(a, "--plan"), Req(a, "--out"));
                return ExitOk;
            }
            Console.Error.WriteLine("usage: R0Aggregates --selftest | parity-csv --ticks F --symbols A,B --h1 O --m5 O | aggregate --plan P --out O | divergence-csv --ticks F --symbols A,B --from MS --to MS --terms T --out-dir D");
            return ExitUsage;
        }
        catch (R0Failure f)
        {
            Console.Error.WriteLine("R0_FAIL:" + f.Code);
            return ExitFail;
        }
    }

    private static Dictionary<string, string> ParseArgs(string[] a, int start)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = start; i < a.Length; i += 2)
        {
            if (i + 1 >= a.Length || !a[i].StartsWith("--", StringComparison.Ordinal)) throw new R0Failure("R0_ARGS_INVALID");
            d[a[i]] = a[i + 1];
        }
        return d;
    }

    private static string Req(Dictionary<string, string> d, string k) =>
        d.TryGetValue(k, out var v) && v.Length > 0 ? v : throw new R0Failure("R0_ARG_MISSING:" + k.TrimStart('-'));
}

/// <summary>Reader of the custody tick format: little-endian &lt;qiBq (21 bytes: at ms, ordinal, side 0=BID/1=ASK, price*1e5).</summary>
internal static class TickReader
{
    public const int RecordBytes = 21;
    public delegate void TickSink(long at, int ordinal, int side, long price);

    public static long Read(string path, int nSymbols, TickSink sink)
    {
        using var fs = File.OpenRead(path);
        using var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionMode.Decompress);
        return Read(gz, nSymbols, sink);
    }

    public static long Read(Stream src, int nSymbols, TickSink sink)
    {
        var buf = new byte[RecordBytes * 65536];
        int fill = 0;
        long total = 0;
        while (true)
        {
            var r = src.Read(buf, fill, buf.Length - fill);
            if (r == 0) break;
            fill += r;
            var n = fill / RecordBytes;
            for (var i = 0; i < n; i++)
            {
                var span = buf.AsSpan(i * RecordBytes, RecordBytes);
                var at = BinaryPrimitives.ReadInt64LittleEndian(span);
                var ord = BinaryPrimitives.ReadInt32LittleEndian(span[8..]);
                int side = span[12];
                var px = BinaryPrimitives.ReadInt64LittleEndian(span[13..]);
                if (ord < 0 || ord >= nSymbols || side > 1) throw new R0Failure("R0_TICKS_INVALID_RECORD");
                total++;
                sink(at, ord, side, px);
            }
            var rem = fill - n * RecordBytes;
            if (rem > 0) Buffer.BlockCopy(buf, n * RecordBytes, buf, 0, rem);
            fill = rem;
        }
        if (fill != 0) throw new R0Failure("R0_TICKS_TRAILING_PARTIAL_RECORD");
        return total;
    }
}

/// <summary>C# side of the parity GATE: same input and same canonical CSV bytes as the Python aggregate_ticks dump.</summary>
internal static class ParityCsv
{
    public static void Run(string ticks, string[] symbols, string h1Out, string m5Out)
    {
        if (symbols.Length == 0 || symbols.Distinct(StringComparer.Ordinal).Count() != symbols.Length || symbols.Any(string.IsNullOrWhiteSpace))
            throw new R0Failure("R0_PARITY_SYMBOLS_INVALID");
        var h1 = symbols.Select(_ => new NativeTickBarAggregator(NativeTickBarAggregator.H1Ms)).ToArray();
        var m5 = symbols.Select(_ => new NativeTickBarAggregator(NativeTickBarAggregator.M5Ms)).ToArray();
        TickReader.Read(ticks, symbols.Length, (at, o, s, p) =>
        {
            if (p <= 0) return; // skipped and counted by Python as conflict_or_zero_price_records
            h1[o].Add(at, s, p);
            m5[o].Add(at, s, p);
        });
        Write(h1Out, symbols, h1);
        Write(m5Out, symbols, m5);
    }

    private static void Write(string path, string[] symbols, NativeTickBarAggregator[] aggs)
    {
        var d = new Dictionary<string, List<NativeTickBar>>(StringComparer.Ordinal);
        for (var i = 0; i < symbols.Length; i++) d[symbols[i]] = aggs[i].Bars();
        using var w = new StreamWriter(path, false, new UTF8Encoding(false));
        NativeTickBarAggregator.WriteCanonicalCsv(d, w);
    }
}
