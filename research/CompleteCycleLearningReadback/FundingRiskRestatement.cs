using System.Security.Cryptography;
using System.Text.Json;
static partial class Program
{
    sealed record FundingAdjustment(string Book,string Position,string Symbol,long ChargeAt,decimal Units,
        decimal? ConditionalReferenceSignedModelEur,string SourceProofSha256,bool HistoricalChargeResolved);
    sealed record FrozenClock(long At,decimal CashEur,decimal? EquityEur,decimal? FundingAdjustedEquityEur,
        decimal ObservedPeakEur,decimal MaximumSampledDrawdown,int OpenPositions,int PendingIntents,bool FundingComplete,
        string EventChainHash,bool ContinuousDrawdownCertified);
    sealed record CurvePart(string File,int Rows,string Sha256);
    static string FileSha(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();}
    static T Read<T>(string path)=>JsonSerializer.Deserialize<T>(File.ReadAllBytes(path),J)!;
    static void Write(string path,object value)=>File.WriteAllBytes(path,JsonSerializer.SerializeToUtf8Bytes(value,J));
    static int FundingRiskRestatement(string work,string output)
    {
        Directory.CreateDirectory(output);
        var adjustments=Read<FundingAdjustment[]>(Path.Combine(work,"funding/conditional-charge-restatement.json"));
        Need(adjustments.Length==8&&adjustments.All(x=>x.ConditionalReferenceSignedModelEur.HasValue&&!x.HistoricalChargeResolved),
            "RISK_RESTATEMENT_EXPLICIT_CONDITIONAL_SOURCE");
        var reports=new List<object>();long all=0,recovered=0,unresolved=0;
        foreach(string book in adjustments.Select(x=>x.Book).Distinct().OrderBy(x=>x,StringComparer.Ordinal))
        {
            var charges=adjustments.Where(x=>x.Book==book).OrderBy(x=>x.ChargeAt).ThenBy(x=>x.Position,StringComparer.Ordinal).ToArray();
            Need(charges.Select(x=>(x.Position,x.ChargeAt)).Distinct().Count()==charges.Length,"RISK_NO_DUPLICATE_ADJUSTMENT");
            var parts=Read<CurvePart[]>(Path.Combine(work,"original",book+"-finalized-clocks-index.json"));
            var index=new List<object>();var batch=new List<object>();int ordinal=0;
            void Flush()
            {
                if(batch.Count==0)return;
                string file=book+"-recovered-equity-"+(ordinal++).ToString("D5")+".json";string path=Path.Combine(output,file);
                Write(path,batch);index.Add(new{File=file,Rows=batch.Count,Sha256=FileSha(path)});batch.Clear();
            }
            long count=0,missingFunding=0,restored=0,rawMissing=0,flatRecovered=0,prior=-1;
            decimal sampledPeak=300m,drawdown=0m;decimal? terminal=null;decimal? finalCash=null;
            foreach(var part in parts)
            {
                string path=Path.Combine(work,"original",part.File);
                Need(FileSha(path)==part.Sha256,"RISK_ORIGINAL_CURVE_SHA");
                var rows=Read<FrozenClock[]>(path);Need(rows.Length==part.Rows,"RISK_ORIGINAL_CURVE_ROW_COUNT");
                for(int i=0;i<rows.Length;i++)
                {
                    var r=rows[i];Need(r.At>prior&&!r.ContinuousDrawdownCertified,"RISK_ORIGINAL_CLOCK_ORDER");prior=r.At;
                    decimal adjustment=charges.Where(x=>x.ChargeAt<=r.At).Sum(x=>x.ConditionalReferenceSignedModelEur!.Value);
                    // An explicit external restatement has this producer order:
                    // original Decimal equity + cumulative source-bound adjustment.
                    // It is not a replay of hypothetical historical decisions.
                    decimal? equity=r.EquityEur+adjustment;terminal=equity;count++;
                    if(!r.FundingComplete)missingFunding++;
                    if(equity is decimal value)
                    {
                        sampledPeak=Math.Max(sampledPeak,value);drawdown=Math.Max(drawdown,1m-value/sampledPeak);
                        if(!r.FundingComplete)
                        {
                            restored++;if(r.OpenPositions==0)flatRecovered++;
                            batch.Add(new{At=r.At,OriginalPart=part.File,OriginalRow=i,OriginalChain=r.EventChainHash,
                                OriginalRawEquityEur=r.EquityEur,CumulativeConditionalFundingEur=adjustment,
                                ConditionalRestatedEquityEur=value,Held=r.OpenPositions,Pending=r.PendingIntents,
                                OriginalFundingAuthorityKnown=false,HistoricalBrokerAuthorityRestored=false});
                            if(batch.Count==4096)Flush();
                        }
                    }
                    else rawMissing++;
                    finalCash=r.CashEur+adjustment;
                }
            }
            Flush();Write(Path.Combine(output,book+"-recovered-equity-index.json"),index);
            reports.Add(new{Book=book,OriginalClocks=count,OriginalFundingUnknownClocks=missingFunding,
                ConditionalFundingAdjustedEquityRecovered=restored,RecoveredFlatClocks=flatRecovered,
                RemainingRawValuationUnknownClocks=rawMissing,RestatedKnownSampledPeakEur=sampledPeak,
                RestatedKnownSampledMaximumDrawdown=drawdown,TerminalConditionalRawEquityEur=terminal,
                TerminalConditionalCashEur=finalCash,CompleteSampledHistory=rawMissing==0,
                DemonstrableContinuousPeakUpperEur=(decimal?)null,HistoricalRiskAuthorityRestored=false,
                GlobalDrawdownCertified=false,OriginalLedgerAndDecisionsModified=false,AdmissionAuthorityRestored=false});
            all+=count;recovered+=restored;unresolved+=rawMissing;
        }
        Need(all==539593,"RISK_ALL_ACCEPTED_FINALIZED_CLOCKS");
        Write(Path.Combine(output,"summary.json"),new{Study="OWNER_CONDITIONAL_FUNDING_RISK_RESTATEMENT_1",
            OriginalFinalizedClocks=all,ConditionalFundingAdjustedEquityRecovered=recovered,
            RemainingRawValuationUnknownClocks=unresolved,Reports=reports,
            CalculationOrder="ORIGINAL_DECIMAL_RAW_EQUITY_PLUS_CUMULATIVE_CONDITIONAL_FUNDING",
            RetrospectiveAuditOnly=true,OriginalDecisionsReinterpreted=false,SourceTicksRestored=0,
            OriginalPoliciesReplayed=0,OriginalModelsRefitted=0,HistoricalContractResolved=false,
            ContinuousRiskAuthorityRestored=false,Orders=0,CloudActivated=false});
        Console.WriteLine(File.ReadAllText(Path.Combine(output,"summary.json")));return 0;
    }
}
