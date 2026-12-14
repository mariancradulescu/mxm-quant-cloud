using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.IO;
namespace Mxm.Core;

public sealed record NativeRecoveryPosition(string Id,string Symbol,int Side,decimal Units,long EntryAt,
    decimal EntryPrice,decimal NetEur,decimal MarginEur,decimal? StopLoss,decimal? TakeProfit,string Label,string Comment)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? BrokerReportedSwapEur {get;init;}
}
public sealed record NativeRecoveryPending(string Id,string Symbol,int Side,decimal Units,decimal Target,
    long SubmittedAt,decimal? EstimatedMarginEur,decimal? StopLoss,decimal? TakeProfit,string Label,string Comment);
public sealed record NativeRecoveryOrder(string Id,string Symbol,string PositionId,int Side,decimal Requested,
    decimal? Filled,long SubmittedAt,string Status,string Label,string Comment);
public sealed record NativeRecoveryDeal(string Id,string OrderId,string PositionId,string Symbol,int Side,
    decimal Units,decimal? Price,long At,string? Impact,string Status,string Label,string Comment);
public sealed record NativeRecoverySettlement(string DealId,string PositionId,long At,decimal GrossEur,
    decimal CommissionsEur,decimal SwapEur,decimal NetEur,decimal BalanceAfterEur);
public sealed record NativeRecoveryCashflow(string Id,long At,string Kind,decimal AmountEur,decimal BalanceAfterEur)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? EquityAfterEur {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? ReportedMinimumEquityEur {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? ReportedMaximumEquityEur {get;init;}
}
public sealed record NativeRecoverySnapshot(string AccountBinding,string Currency,long At,decimal BalanceEur,
    decimal EquityEur,decimal MarginEur,decimal FreeMarginEur,decimal CreditEur,NativeRecoveryPosition[] Positions,
    NativeRecoveryPending[] Pending,NativeRecoveryOrder[] Orders,NativeRecoveryDeal[] Deals,
    NativeRecoverySettlement[] Settlements,NativeRecoveryCashflow[] Cashflows)
{
    public long HistoricalSnapshotAt {get;init;}
    public NativeServerProtection[] ServerProtections {get;init;}=Array.Empty<NativeServerProtection>();
}
public interface INativeRecoverySource
{
    NativeRecoverySnapshot Read();
    void Refresh();
}
public sealed record NativeAcquiredRecovery(string Status,NativeRecoverySnapshot? Snapshot,bool CurrentInventoryStable,
    bool CurrentEquityIdentity,bool CurrentFreeMarginIdentity,bool ObservedCashArithmeticMatched,
    int DuplicateFactsExcluded,int OrdersWithoutCompleteDealLinks,decimal? PendingMarginEstimateEur,
    string[] ProtectionReviewPositionIds,string? CanonicalIdentitySha256,
    bool CompleteLifetimeHistoryProven=false,bool HistoricalEquityPeakReconstructed=false,
    bool UnconfirmedLocalIntentsReconstructed=false,bool OriginalAdaptiveStateReconstructed=false,
    bool MayRetryUnconfirmedOrder=false,bool OrdersEnabled=false)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? BrokerReportedHeldSwapEur {get;init;}
}

// Acquisition is part of the production call, not a preassembled event prefix.
// Every invocation can run in a fresh process. Current facts are never imported
// into the modeled EUR300 ledger; cash/floating/history remain distinct.
public static class NativeAutonomousRecovery
{
    static string Hash(string text)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    static T[] Unique<T>(T[] rows,Func<T,string> id,ref int duplicates)
    {
        var groups=rows.GroupBy(id,StringComparer.Ordinal).ToArray();
        if(groups.Any(g=>string.IsNullOrWhiteSpace(g.Key)||g.Distinct().Count()!=1))
            throw new InvalidDataException("RECOVERY_CONTRADICTORY_IDENTITY");
        duplicates+=rows.Length-groups.Length;
        return groups.OrderBy(g=>g.Key,StringComparer.Ordinal).Select(g=>g.First()).ToArray();
    }
    static NativeRecoverySnapshot Canonical(NativeRecoverySnapshot s,out int duplicates)
    {
        duplicates=0;
        return s with{Positions=Unique(s.Positions,x=>x.Id,ref duplicates),Pending=Unique(s.Pending,x=>x.Id,ref duplicates),
            Orders=Unique(s.Orders,x=>x.Id,ref duplicates),Deals=Unique(s.Deals,x=>x.Id,ref duplicates),
            Settlements=Unique(s.Settlements,x=>x.DealId,ref duplicates),Cashflows=Unique(s.Cashflows,x=>x.Id,ref duplicates),
            ServerProtections=CanonicalProtections(s.ServerProtections,ref duplicates)};
    }
    static NativeServerProtection[] CanonicalProtections(NativeServerProtection[] rows,ref int duplicates)
    {
        var groups=rows.GroupBy(x=>x.Kind+"/"+x.Id,StringComparer.Ordinal).ToArray();
        if(groups.Any(g=>g.Select(x=>JsonSerializer.Serialize(x with {At=0})).Distinct().Count()!=1))
            throw new InvalidDataException("RECOVERY_CONTRADICTORY_PROTECTION");
        duplicates+=rows.Length-groups.Length;
        return groups.OrderBy(g=>g.Key,StringComparer.Ordinal).Select(g=>g.First()).ToArray();
    }
    // Full canonical acquired snapshot: money, held/pending, history and exact
    // observed server protections, including observation clocks. Inventory()
    // remains the separate two-read stability check, not a monetary identity.
    public static string SnapshotIdentitySha256(NativeRecoverySnapshot snapshot)
    {
        var canonical=Canonical(snapshot,out _);
        return Hash(JsonSerializer.Serialize(new{Version="NATIVE_RECOVERY_SNAPSHOT_1",Snapshot=canonical}));
    }
    static string Inventory(NativeRecoverySnapshot s)=>JsonSerializer.Serialize(new{s.AccountBinding,s.Currency,
        Positions=s.Positions.Select(p=>new{p.Id,p.Symbol,p.Side,p.Units,p.EntryAt,p.EntryPrice,p.StopLoss,p.TakeProfit,p.Label,p.Comment}),
        s.Pending,s.Orders,s.Deals,s.Settlements,s.Cashflows,
        Protections=s.ServerProtections.Select(x=>x with {At=0})});
    public static NativeAcquiredRecovery Acquire(INativeRecoverySource source)
    {
        try
        {
            var first=Canonical(source.Read(),out _);source.Refresh();
            var now=Canonical(source.Read(),out int duplicates);
            if(string.IsNullOrWhiteSpace(now.AccountBinding)||now.AccountBinding!=first.AccountBinding||
                now.Currency!="EUR"||first.Currency!=now.Currency||now.At<first.At||first.At<=0||
                now.MarginEur<0m||now.Positions.Any(p=>p.Units<=0m||p.Side is not (-1 or 1)||p.EntryPrice<=0m||p.EntryAt<=0||p.EntryAt>now.At)||
                now.Pending.Any(p=>p.Units<=0m||p.Side is not (-1 or 1)||p.Target<=0m||p.SubmittedAt<=0||p.SubmittedAt>now.At))
                throw new InvalidDataException("RECOVERY_ACCOUNT_OR_FACT_INVALID");
            string identity=Inventory(now);
            bool stable=Inventory(first)==identity;
            bool equity=Math.Abs(now.BalanceEur+now.CreditEur+now.Positions.Sum(p=>p.NetEur)-now.EquityEur)<=.01m;
            bool free=Math.Abs(now.EquityEur-now.MarginEur-now.FreeMarginEur)<=.01m;
            // Equality of observed cash sums is useful but cannot prove that
            // offsetting missing transactions or the floating peak are absent.
            bool cash=now.Cashflows.Length>0&&Math.Abs(now.Cashflows.Sum(c=>c.AmountEur)+
                now.Settlements.Sum(t=>t.NetEur)-now.BalanceEur)<=.01m;
            int missingLinks=now.Orders.Count(o=>o.Filled is null||o.Filled<0m||o.Filled>o.Requested||
                now.Deals.Any(d=>d.OrderId==o.Id&&NativeRecoveryDealExecution.Contradictory(d))||
                now.Deals.Where(d=>d.OrderId==o.Id&&NativeRecoveryDealExecution.Executed(d)).Sum(d=>d.Units)!=o.Filled);
            decimal? pending=now.Pending.All(p=>p.EstimatedMarginEur is >=0m)?now.Pending.Sum(p=>p.EstimatedMarginEur!.Value):null;
            var review=now.Positions.Where(p=>p.StopLoss is null||now.EquityEur<=0m||now.FreeMarginEur<=0m).Select(p=>p.Id).ToArray();
            string status=!stable?"RETRY_NATIVE_INVENTORY_CHANGED":
                !equity||!free?"RETRY_NATIVE_MONETARY_IDENTITY":"CURRENT_NATIVE_FACTS_REBUILT_HISTORY_AND_PEAK_UNPROVEN";
            return new(status,now,stable,equity,free,cash,duplicates,missingLinks,pending,review,SnapshotIdentitySha256(now))
                {BrokerReportedHeldSwapEur=stable&&equity&&free?
                    NativePortfolioFunding.BrokerReportedHeldSwap(now.Positions.Select(p=>p.BrokerReportedSwapEur)):null};
        }
        catch(Exception ex) when(ex is not OutOfMemoryException)
        {
            return new(ex is InvalidDataException?ex.Message:"RETRY_OFFICIAL_SOURCE_UNAVAILABLE",null,
                false,false,false,false,0,0,null,Array.Empty<string>(),null);
        }
    }
}

public sealed record NativeRestartPriceForecast(string Symbol,long At,int MatureReturns,decimal MeanReturn,
    decimal MeanAbsoluteReturn,decimal PositiveProbability,string IdentitySha256,bool MonetaryForecast=false);
public static class NativeRestartPriceLearning
{
    // Defined rolling observable-price estimator, not a truncated restoration
    // of an older monetary/admission model. All fitted observations are native
    // closed-price returns, independent of which trades a prior process chose.
    public const int WindowBars=97;
    public static NativeRestartPriceForecast? Rebuild(string symbol,long at,IEnumerable<NativeClosedMarketBar> input)
    {
        var groups=input.Where(x=>x.CloseAt<=at).GroupBy(x=>x.OpenAt).ToArray();
        if(groups.Any(g=>g.Distinct().Count()!=1))return null;
        var rows=groups.Select(g=>g.First()).OrderBy(x=>x.OpenAt).TakeLast(WindowBars).ToArray();
        if(rows.Length<WindowBars||rows.Any(x=>x.Open<=0m||x.Close<=0m||x.Low<=0m||x.High<Math.Max(x.Open,x.Close)||
            x.Low>Math.Min(x.Open,x.Close)||x.CloseAt-x.OpenAt!=300000L||x.TickVolume<0))return null;
        var returns=rows.Zip(rows.Skip(1),(a,b)=>(a,b)).Where(x=>x.a.CloseAt==x.b.OpenAt)
            .Select(x=>x.b.Close/x.a.Close-1m).ToArray();
        if(returns.Length<32)return null;
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new{Version="ROLLING_CLOSED_PRICE_1",Symbol=symbol,Rows=rows})))).ToLowerInvariant();
        return new(symbol,at,returns.Length,returns.Average(),returns.Average(Math.Abs),
            (1m+returns.Count(x=>x>0m))/(2m+returns.Length),hash);
    }
}

public sealed record NativeObservedOrderRequest(string Identity,string Status,string[] OrderIds,string[] PositionIds,
    decimal WitnessedOpeningFilledUnits,bool MoreThanOneLabelCorrelatedOrder,bool MayRepeatRequest=false);

public static class NativeRecoveryOrderIdentity
{
    // One legitimate order-creation identity, never a hidden checkpoint.
    // The full causal request inputs must be available to regenerate it.
    public static string Create(string accountBinding,string policyDefinitionSha256,string symbol,
        string timeframe,long decisionAt,int side,string causalSourceSha256,decimal units,string orderKind,
        decimal? targetPrice,decimal? stopLoss,decimal? takeProfit)
    {
        bool Digest(string s)=>s.Length==64&&s.All(Uri.IsHexDigit);
        if(string.IsNullOrWhiteSpace(accountBinding)||string.IsNullOrWhiteSpace(symbol)||string.IsNullOrWhiteSpace(timeframe)||
            !Digest(policyDefinitionSha256)||!Digest(causalSourceSha256)||decisionAt<=0||side is not (-1 or 1)||
            units<=0m||string.IsNullOrWhiteSpace(orderKind)||targetPrice is <=0m||stopLoss is <=0m||takeProfit is <=0m)
            throw new ArgumentException("RECOVERY_ORDER_REQUEST_IDENTITY_INPUT");
        return "MXM/"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new{
            Version="NATIVE_ORDER_CREATION_1",Account=accountBinding,Policy=policyDefinitionSha256.ToLowerInvariant(),
            Symbol=symbol,Timeframe=timeframe,DecisionAt=decisionAt,Side=side,Source=causalSourceSha256.ToLowerInvariant(),
            Units=units,OrderKind=orderKind,TargetPrice=targetPrice,StopLoss=stopLoss,TakeProfit=takeProfit})))).ToLowerInvariant();
    }
    public static NativeObservedOrderRequest Resolve(NativeAcquiredRecovery acquired,string identity)
    {
        if(identity.Length!=68||!identity.StartsWith("MXM/",StringComparison.Ordinal)||!identity[4..].All(Uri.IsHexDigit))
            return new(identity,"INVALID_REQUEST_IDENTITY",Array.Empty<string>(),Array.Empty<string>(),0m,false);
        var s=acquired.Snapshot;
        if(s is null||!acquired.CurrentInventoryStable)
            return new(identity,"RETRY_NATIVE_SOURCE",Array.Empty<string>(),Array.Empty<string>(),0m,false);
        var orders=s.Orders.Where(o=>o.Label==identity).Select(o=>o.Id)
            .Concat(s.Pending.Where(o=>o.Label==identity).Select(o=>o.Id))
            .Concat(s.Deals.Where(d=>d.Label==identity).Select(d=>d.OrderId))
            .Distinct(StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        var deals=s.Deals.Where(d=>d.Label==identity||orders.Contains(d.OrderId,StringComparer.Ordinal)).ToArray();
        var positions=s.Positions.Where(p=>p.Label==identity).Select(p=>p.Id).Concat(deals.Select(d=>d.PositionId))
            .Distinct(StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        // Absence never attests that a request could not have reached the server.
        string status=orders.Length>1?"MULTIPLE_LABEL_CORRELATED_ORDERS_RECONCILE_ACTION":
            orders.Length==1||positions.Length>0?"BROKER_EFFECT_WITNESSED_DO_NOT_REPEAT":
            "NO_BROKER_EFFECT_WITNESSED_OUTCOME_UNKNOWN_DO_NOT_REPEAT";
        return new(identity,status,orders,positions,deals.Where(d=>NativeRecoveryDealExecution.Executed(d)&&d.Impact=="Opening").Sum(d=>d.Units),orders.Length>1);
    }
}
