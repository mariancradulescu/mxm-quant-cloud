using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;

namespace Mxm.E513Replay;

// Harness E513: replay contrafactual per ciclu pe cele 41 de ID-uri (cohorta 14-15 oct 2024, ANNUAL_PATH_CALIBRATED).
// Brate: MANAGED (reprodus din evidenta), SCENARIO (primar, prereg §2), PRODUCTION_LIKE (secundar descriptiv, amendament A1 §10).
// Nu modifica nicio decizie; post-procesare read-only. Motoare monetare: primitive Mxm.Core.

public sealed class Q
{
    public long At { get; set; }
    public decimal Bid { get; set; }
    public decimal Ask { get; set; }
    public decimal EurCredit { get; set; }
    public decimal EurDebit { get; set; }
    public decimal FeePerUnit { get; set; }
    public decimal FeeFloor { get; set; }
    public decimal SlippagePerSide { get; set; }
    // m5 / A6: comisionul pe latura sell (NativeFundedLedger.SellFeePerUnit). null (absent) => fallback ExitFeePerUnit (= FeePerUnit), identic cu Core.
    public decimal? SellFeePerUnit { get; set; }
    public bool FxValid { get; set; } = true;
}

public sealed class Bar
{
    public long OpenAt { get; set; }
    public long CloseAt { get; set; }
    public decimal BidOpen { get; set; }
    public decimal BidHigh { get; set; }
    public decimal BidLow { get; set; }
    public decimal BidClose { get; set; }
    public decimal AskOpen { get; set; }
    public decimal AskHigh { get; set; }
    public decimal AskLow { get; set; }
    public decimal AskClose { get; set; }
}

public sealed class ManagedFragment
{
    public decimal Units { get; set; }
    public long ClosedAt { get; set; }
    public decimal GrossEur { get; set; }
    public decimal SpreadEur { get; set; }
    public decimal SlippageEur { get; set; }
    public decimal ConversionEur { get; set; }
    public decimal CommissionsEur { get; set; }
    public decimal FinancingEur { get; set; }
    public decimal NetEur { get; set; }
    public bool CompletesRoundTrip { get; set; }
    public string Reason { get; set; } = "";
}

public sealed class Cycle
{
    public string Id { get; set; } = "";
    public string Symbol { get; set; } = "";
    public int Side { get; set; }
    public decimal Units { get; set; }
    public long RequestedAt { get; set; }
    public long OpenedAt { get; set; }
    public long ClosedAt { get; set; }
    public long AuthorityEnd { get; set; }
    public decimal Stop { get; set; }
    public decimal MonetaryRiskStop { get; set; }
    public decimal Target { get; set; }
    public bool TargetAllowed { get; set; } = true;
    public decimal ForecastRevalEur { get; set; }
    public string TerminalReason { get; set; } = "";
    public List<ManagedFragment> ManagedFragments { get; set; } = new();
    public Q EntryQuote { get; set; } = new();
    public decimal? EntryPrice { get; set; }
    public List<Q> Quotes { get; set; } = new();
    public List<Bar> M15 { get; set; } = new();
    public List<Bar> H1 { get; set; } = new();
    public List<long> UnknownSourceEvents { get; set; } = new();
    public List<long> EconomicCloseEvents { get; set; } = new();
    public long? GlobalProtectionAt { get; set; }
    public decimal MinVolumeUnits { get; set; } = 1000m;
    public decimal VolumeStepUnits { get; set; } = 1000m;
}

public sealed class GlobalProtectionEvent
{
    public long At { get; set; }
    public string Reason { get; set; } = "";
    public decimal? ThresholdPct { get; set; }
    public decimal? DrawdownPct { get; set; }
}

public sealed class Input
{
    public string Schema { get; set; } = "";
    // Optional: SwapTimeUtcMinute din terms.json (custodie). Daca lipseste, se foloseste 1320 = 22:00 UTC (A3).
    public int? SwapTimeUtcMinute { get; set; }
    public string? SwapTimeSource { get; set; }
    // m4 / A5: evenimentele de protectie globala de portofoliu. null (absent) => GLOBAL_PROTECTION_MARK_UNAVAILABLE.
    // Lista goala = extractorul declara ca nu a existat niciun eveniment in fereastra cohortei.
    public List<GlobalProtectionEvent>? GlobalProtectionEvents { get; set; }
    public List<Cycle> Cycles { get; set; } = new();
}

public sealed class Money
{
    public decimal Gross, Spread, Slippage, Conversion, Commissions, Swap, Net;
    public decimal Costs => Spread + Slippage + Conversion + Commissions;
}

public sealed class ArmResult
{
    public string ExitCause { get; set; } = "";
    public long? ExitAt { get; set; }
    public List<string> Events { get; set; } = new();
    public Money Money { get; set; } = new();
    public bool Censored { get; set; }
    public bool Ambiguous { get; set; }
    public decimal? LevelBid { get; set; }
}

public static class Program
{
    public const decimal Tol = 0.000001m;
    public const int Seed = 513;
    public const int BootN = 10000;
    public const long Hour = 3600000L;
    public const string Cutoff = "2025-10-01T00:00:00Z";
    public static readonly long CutoffMs = DateTimeOffset.Parse(Cutoff, CultureInfo.InvariantCulture).ToUnixTimeMilliseconds();
    public static readonly long CohortCutMs = DateTimeOffset.Parse("2024-10-16T00:00:00Z", CultureInfo.InvariantCulture).ToUnixTimeMilliseconds();

    // input-binding.json @030ae7d0 (blob sha256 4f82585d...), AssembledFiles: 8 fisiere.
    public const string BindingSha256 = "4f82585d554ee137f1cbd81853470e13fd367bf0da26442254e2c7af6d4a1d89";
    public static readonly Dictionary<string, string> ExpectedInputs = new(StringComparer.Ordinal)
    {
        ["terms.json"] = "737eaea2f5c4b2d4a8a3e0ca0368d9ae796001f1c1d0ef6c9b8684592d490661",
        ["currency-graph.json"] = "2e91dff05dd97ee5be03ac03b31cf17489f81343546a4962b712df925e103652",
        ["frozen.json"] = "b69d72d5e54745a58e7e6fd44c0a9007174f53972038b6384d8ab331b85e1178",
        ["h1/source.json"] = "9fdf6f26e25810630f3d078ec4c92453cb6b4f31d1543056158ba4e4c8f4f6b9",
        ["m15.json"] = "10729a56343547b663a6cc5a1564a66e593002f4794bb53fa1431146bf765cdc",
        ["annual-ticks.bin.gz"] = "58be284042a78db9e50692d40fce862b8616b45532b7cb76550b5e6c9d40d306",
        ["coverage.json"] = "9a0afd891405c28035f3bb0fc6c13a952daa76d6dd75cc3c822e269f9054e567",
        ["cycle-bank.json"] = "8e4e6efd10214f0f421de6bdd03dc3889e59e3e9a639dc3579b57459a693acef",
    };

    public static readonly JsonSerializerOptions JsonIn = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip };
    public static readonly JsonSerializerOptions JsonOut = new() { WriteIndented = true, NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };

    public static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0) { Usage(); return 64; }
            switch (args[0])
            {
                case "--selftest": return SelfTest.Run();
                case "--verify-inputs": return VerifyInputsCli(args);
                case "--run": return RunCli(args);
                default: Usage(); return 64;
            }
        }
        catch (StopException e) { Console.Error.WriteLine("STOP " + e.Message); return 3; }
        catch (Exception e) { Console.Error.WriteLine("INVALID " + e.GetType().Name + " " + e.Message); return 4; }
    }

    static void Usage()
    {
        Console.Error.WriteLine("usage: --selftest");
        Console.Error.WriteLine("       --verify-inputs --inputs <dir> --binding <input-binding.json>");
        Console.Error.WriteLine("       --run --inputs <dir> --binding <input-binding.json> --replay-input <e513-replay-input.json> --out <dir> --prereg <quant-e513-replay-prereg.md> --manifest <MANIFEST.sha256>");
    }

    public static string Sha256File(string p)
    {
        using var s = File.OpenRead(p);
        return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant();
    }

    public static Dictionary<string, string> VerifyInputs(string inputs, string binding)
    {
        var got = new Dictionary<string, string>(StringComparer.Ordinal);
        string bsha = Sha256File(binding);
        got["input-binding.json"] = bsha;
        if (bsha != BindingSha256) throw new StopException($"INPUT_BINDING_SHA_MISMATCH {bsha}");
        using var doc = JsonDocument.Parse(File.ReadAllText(binding));
        var assembled = doc.RootElement.GetProperty("AssembledFiles");
        foreach (var (name, exp) in ExpectedInputs)
        {
            if (!assembled.TryGetProperty(name, out var v) || v.GetString() != exp)
                throw new StopException($"BINDING_CONTENT_MISMATCH {name}");
            string p = Path.Combine(inputs, name);
            if (!File.Exists(p)) throw new StopException($"INPUT_MISSING {name}");
            string h = Sha256File(p);
            got[name] = h;
            if (h != exp) throw new StopException($"INPUT_SHA_MISMATCH {name} {h}");
        }
        return got;
    }

    static int VerifyInputsCli(string[] a)
    {
        var o = ParseOpts(a);
        var got = VerifyInputs(o["--inputs"], o["--binding"]);
        foreach (var kv in got) Console.WriteLine($"OK {kv.Key} {kv.Value}");
        Console.WriteLine("INPUTS_VERIFIED 8/8");
        return 0;
    }

    static Dictionary<string, string> ParseOpts(string[] a)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 1; i + 1 < a.Length; i += 2) d[a[i]] = a[i + 1];
        return d;
    }

    static int RunCli(string[] a)
    {
        var o = ParseOpts(a);
        foreach (var k in new[] { "--inputs", "--binding", "--replay-input", "--out", "--prereg", "--manifest" })
            if (!o.ContainsKey(k)) { Usage(); return 64; }
        var inputHashes = VerifyInputs(o["--inputs"], o["--binding"]);
        var input = JsonSerializer.Deserialize<Input>(File.ReadAllText(o["--replay-input"]), JsonIn) ?? throw new InvalidDataException("REPLAY_INPUT_EMPTY");
        var result = Analysis.Run(input);
        Directory.CreateDirectory(o["--out"]);
        result["provenance"] = new
        {
            preregSha256 = Sha256File(o["--prereg"]),
            harnessManifestSha256 = Sha256File(o["--manifest"]),
            replayInputSha256 = Sha256File(o["--replay-input"]),
            inputHashes,
            seed = Seed,
            bootstrapReplicates = BootN,
            toleranceEur = Tol,
            cutoffExclusive = Cutoff,
        };
        string outPath = Path.Combine(o["--out"], "e513-replay-result.json");
        File.WriteAllText(outPath, JsonSerializer.Serialize(result, JsonOut));
        string status = (string)result["status"]!;
        Console.WriteLine($"E513_REPLAY status={status} out={outPath} sha256={Sha256File(outPath)}");
        return status == "OK" ? 0 : 4;
    }
}

public sealed class StopException : Exception { public StopException(string m) : base(m) { } }
