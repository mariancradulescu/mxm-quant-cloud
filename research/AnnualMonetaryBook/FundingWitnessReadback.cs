using Mxm.Core;
using System.Security.Cryptography;
using System.Text;
internal static partial class Program
{
    record PublishedChargeObservation(long At,bool BidKnown,bool FxKnown);
    record PublishedFundingWindow(string Book,string Position,string Symbol,decimal Units,long FromExclusive,long ThroughInclusive,
        PublishedChargeObservation[] ChargeObservations,bool RepeatedWitnessesNotAdditiveCharges,bool MissingAuthorityNotZero);
    static int FundingWitnessReadback(string input,string output)
    {
        byte[] raw=File.ReadAllBytes(input);byte[] header=Encoding.UTF8.GetBytes("blob "+raw.Length+"\0");
        byte[] blob=new byte[header.Length+raw.Length];header.CopyTo(blob,0);raw.CopyTo(blob,header.Length);
        string git=Convert.ToHexString(SHA1.HashData(blob)).ToLowerInvariant();
        Check(git=="b1b497727080b56a7bbe49f417ae8006b0942eb1","AUTHENTIC_FUNDING_OPERAND_BLOB");
        var windows=Read<PublishedFundingWindow[]>(input);
        Check(windows.Length==7666&&windows.All(x=>x.MissingAuthorityNotZero&&x.RepeatedWitnessesNotAdditiveCharges&&x.Units>0&&
            x.ChargeObservations.All(c=>c.At>x.FromExclusive&&c.At<=x.ThroughInclusive)),"AUTHENTIC_FUNDING_WINDOWS_AND_CLOCKS");
        var witnesses=windows.SelectMany(w=>w.ChargeObservations.Select(c=>new{Window=w,Charge=c,
            Key=w.Book+":"+NativeFundedLedger.FundingChargeKey(w.Position,c.At)})).ToArray();
        var charges=witnesses.GroupBy(x=>x.Key,StringComparer.Ordinal).OrderBy(g=>g.Key,StringComparer.Ordinal).ToArray();
        var ny=TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        var report=charges.Select(g=>
        {
            var first=g.First();var w=first.Window;var c=first.Charge;
            Check(g.All(x=>x.Window.Units==w.Units&&x.Window.Symbol==w.Symbol&&x.Charge.BidKnown==c.BidKnown&&
                x.Charge.FxKnown==c.FxKnown),"AUTHENTIC_FUNDING_CHARGE_CONSISTENCY");
            var utc=DateTimeOffset.FromUnixTimeMilliseconds(c.At);
            var nyClock=new DateTime(utc.Year,utc.Month,utc.Day,17,0,0,DateTimeKind.Unspecified);
            return new{w.Book,w.Position,w.Symbol,w.Units,ChargeAt=c.At,ContractualKey=g.Key,Witnesses=g.Count(),
                FirstWitnessThrough=g.Min(x=>x.Window.ThroughInclusive),LastWitnessThrough=g.Max(x=>x.Window.ThroughInclusive),
                c.BidKnown,c.FxKnown,WeekdayUtc=utc.DayOfWeek.ToString(),
                ConditionalNewYork1700Utc=TimeZoneInfo.ConvertTimeToUtc(nyClock,ny).ToString("O"),
                ObservedScenarioChargeUtc=utc.ToString("O"),NewYorkConventionIsHistoricalAuthority=false,
                SignedFundingEur=(decimal?)null,RealHistoricalChargeResolved=false};
        }).ToArray();
        Check(charges.Length==8&&windows.Select(x=>(x.Book,x.Position)).Distinct().Count()==6&&
            witnesses.Select(x=>(x.Window.Symbol,x.Charge.At)).Distinct().Count()==5,
            "AUTHENTIC_UNIQUE_FUNDING_DEPENDENCIES");
        Write(output,new{Schema="MXM_AUTHENTIC_UNIQUE_FUNDING_DEPENDENCY_READBACK_V1",SourceCommit="504c4fdfb46dd2c5536d3e328b22fe869b0078a4",
            SourcePath="evidence/complete-cycle-joint-readback/financing-source-operands.json",SourceGitBlob=git,
            SourceSha256=Convert.ToHexString(SHA256.HashData(raw)).ToLowerInvariant(),PublishedWindows=windows.Length,
            BookDistinctPositions=6,UniqueBookPositionCharges=8,UniqueInstrumentCharges=5,Charges=report,
            RepeatedWindowsAreNotAdditionalDebits=true,ActualHistoricalChargesRecovered=0,SourceBrokerRequests=0,
            EconomicReplays=0,StrategyDecisionsChanged=false,HistoricalTariffCertified=false,
            IndependentConfirmation=false,Orders=0,CloudActivated=false});
        Console.WriteLine("AUTHENTIC_7666_WINDOWS_6_POSITIONS_8_CHARGES_5_INSTRUMENT_CLOCKS_READBACK_PASS");return 0;
    }
}
