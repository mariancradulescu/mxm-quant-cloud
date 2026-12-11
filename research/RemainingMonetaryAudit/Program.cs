using System.Text.Json;
using Mxm.Core;
if(args is not [var output])throw new ArgumentException("remaining-monetary-audit output-directory");
Directory.CreateDirectory(output);
const long at=1000000;
LedgerQuote Q(long time,decimal bid,decimal ask)=>new("SYNTHETIC",time,bid,ask,1m,1.02m,.1m,1m,2m)
    {LiquidationSlippagePerSide=.1m,SellFeePerUnit=.2m};
var receipts=new List<NativeRemainingMonetaryAuditReceipt>();
foreach(int side in new[]{1,-1})
{
    var held=new LedgerPosition("synthetic-"+side,"SYNTHETIC",side,4m,100m,100,2m,2m,0m,Q(100,99m,100m),-3m,1m);
    var state=new NativeRemainingMoneyState(held,Q(at,98m,99m),at,at,"SYNTHETIC_CURRENT_FRAME",1m,1m)
        {BookedLateFundingAllocatedToHeld=-.5m};
    foreach(decimal residual in new[]{0m,2m,4m})
    {
        var paths=new[]{-1,1}.Select((sign,i)=>new NativeRemainingActionPath("synthetic-path-"+i,held.Id,
            "synthetic-comparison","SYNTHETIC_MATURE_PATH",10+i,20+i,i+1m,4m-residual,residual,
            residual==4m?null:Q(at+1,98m,99m),
            residual==0m?null:Q(at+100,100m+sign*4m,101m+sign*4m),-.5m,.25m,.75m,true,true)).ToArray();
        var receipt=NativeRemainingMonetaryAudit.Project(state,paths)??throw new InvalidDataException("SYNTHETIC_AUDIT_MISSING");
        if(receipt.ActualMarginReleasedOnRequestEur!=0m||receipt.RawPricesIncluded||receipt.OrdersEnabled||
            receipt.AlreadyBookedEntryFeeEur!=2m||receipt.AlreadyBookedFundingEur!=-3m||
            receipt.AlreadyBookedLateFundingAllocatedToHeldEur!=-.5m)throw new InvalidDataException("SYNTHETIC_AUDIT_SCOPE");
        var sunk=NativeRemainingMonetaryAudit.Project(state with {Position=held with {
            EntryFeeRemaining=19m,EntryConversionRemaining=7m,FinancingRemaining=-23m},
            BookedLateFundingAllocatedToHeld=-17m},paths)!;
        if(sunk.CurrentLiquidationIncrementEur!=receipt.CurrentLiquidationIncrementEur||sunk.Totals!=receipt.Totals)
            throw new InvalidDataException("SUNK_COST_REAPPLIED_TO_FUTURE_VALUE");
        foreach(var bad in new[]{paths.Select(x=>x with{FutureSignedFunding=null}).ToArray(),
            paths.Select(x=>x with{CompetingCapitalValue=null}).ToArray(),
            paths.Select(x=>x with{AvailableAt=at}).ToArray(),
            paths.Select(x=>x with{HistoricalPolicyContinuationOnly=true}).ToArray()})
            if(NativeRemainingMonetaryAudit.Project(state,bad) is not null)throw new InvalidDataException("SYNTHETIC_AUDIT_ACCEPTED_UNKNOWN");
        receipts.Add(receipt);
    }
}
var options=new JsonSerializerOptions{WriteIndented=true};
File.WriteAllBytes(Path.Combine(output,"synthetic-operands.json"),JsonSerializer.SerializeToUtf8Bytes(receipts,options));
File.WriteAllBytes(Path.Combine(output,"scope.json"),JsonSerializer.SerializeToUtf8Bytes(new{
    SyntheticOnly=true,Actions=receipts.Select(x=>x.Action).Distinct().OrderBy(x=>x).ToArray(),
    Directions=2,Receipts=receipts.Count,SunkCostInvarianceVerified=true,UnsupportedPathsRejected=true,
    AuthenticManagementLabelsProduced=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,
    CompleteCommonPortfolioReconciled=false,IndependentConfirmation=false},options));
Console.WriteLine("REMAINING_MONETARY_OPERANDS_NATIVE_PROOF_PASS");
