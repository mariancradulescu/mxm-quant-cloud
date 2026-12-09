using System.Text.Json;
using Mxm.Core;
internal static class OwnerOfficialDealMoneyReadback
{
    public static int Run(string input,string output)
    {
        var rows=JsonSerializer.Deserialize<NativeOfficialDealMoneyRow[]>(File.ReadAllBytes(input))??throw new InvalidDataException("DEAL_ROWS");
        var reasons=new Dictionary<string,int>(StringComparer.Ordinal);int filled=0,closing=0,complete=0,completeClose=0,swap=0;
        foreach(var x in rows)
        {
            if(x.Status is not ("FILLED" or "PARTIALLY_FILLED"))continue;
            filled++;if(x.HasCloseDetail)closing++;
            // Source normalization readback, not a claim that independent
            // local intents / orders have been linked or the cash reconciled.
            var identity=new BrokerDealIdentity(x.DealId,x.OrderId,x.PositionId,x.Symbol,x.Side,x.Units,x.HasCloseDetail,x.At);
            var result=NativeOfficialDealMoneyAdapter.Bind(x,identity,x.AccountBinding,x.KnownAt);
            if(result.RealizedSwapEur.HasValue)swap++;
            foreach(var reason in result.Reasons)reasons[reason]=reasons.GetValueOrDefault(reason)+1;
            if(result.Witness is { } w)
            {
                complete++;if(x.HasCloseDetail)completeClose++;
                if(w.EvidenceHash!=x.PacketEvidenceHash||w.ExecutionPrice!=x.ExecutionPrice)
                    throw new InvalidDataException("DEAL_WITNESS_SOURCE_PARITY");
                // Exercise exact typed witness/contract comparison without
                // importing money or constructing a new historical portfolio.
                var wrong=NativeOfficialDealMoneyAdapter.Bind(x,identity with{Units=identity.Units+1m},x.AccountBinding,x.KnownAt);
                if(wrong.Witness is not null)throw new InvalidDataException("DEAL_WITNESS_WRONG_CONTRACT");
            }
        }
        var x0=new NativeOfficialDealMoneyRow("TEST","D","O","P","X",1,1m,1000,2000,"FILLED",1m,-10,2,
            true,100,2,50,-1,-20,-2,false,new string('a',64));
        var d0=new BrokerDealIdentity("D","O","P","X",1,1m,true,1000);
        var a=NativeOfficialDealMoneyAdapter.Bind(x0,d0,"TEST",2000);
        if(a.Witness is not {Gross.Amount:0.5m,Commission.Amount:0.1m,ConversionFee.Amount:0.02m}||
            a.RealizedSwapEur!=-.01m||a.CloseDetailCommissionEur!=-.2m||
            NativeOfficialDealMoneyAdapter.Bind(x0 with{ConversionFeeRaw=null},d0,"TEST",2000).Witness is not null||
            NativeOfficialDealMoneyAdapter.Bind(x0 with{CommissionRaw=10},d0,"TEST",2000).Witness is not null||
            NativeOfficialDealMoneyAdapter.Bind(x0,d0,"TEST",1999).Witness is not null)
            throw new InvalidDataException("OFFICIAL_DEAL_WITNESS_LITERAL");
        File.WriteAllText(output,JsonSerializer.Serialize(new{Rows=rows.Length,Filled=filled,Closing=closing,
            CompleteTypedExecutionWitnesses=complete,CompleteClosingWitnesses=completeClose,ExplicitRealizedSwapWitnesses=swap,
            UnsupportedReasons=reasons,SyntheticRegressionPassed=true,IndependentLocalIntentBindingCertified=false,
            FundingJournalCertified=false,BrokerCashReconciled=false,Orders=0,CloudActivated=false}));
        return 0;
    }
}
