using Mxm.Core;
internal static partial class Program
{
    sealed partial class Book
    {
        public static void VerifyPendingFundingGuard()
        {
            string root=Path.Combine(Path.GetTempPath(),"mxm-funding-fill-"+Guid.NewGuid().ToString("N"));
            var opened=new List<Book>();
            const long from=86400000L,at=5*86400000L+1,until=10*86400000L;
            string[] symbols={"S","T","EURUSD"};
            Captured[] TermsFixture()=>symbols.Select(symbol=>
            {
                var c=new NativeObservedContractTerms(symbol,"USD",100*Day,1,1,100,1,4,0,1,0,"USD",0,
                    0,-1m,2m,2,24,0,3,false,0);
                return new Captured(symbol,from,100*Day,new Terms(c,new[]{new Margin(1,1,1)},true,0,false,0,2,2,new string('d',64),"FIXTURE"));
            }).ToArray();
            EnvironmentData Setup(string folder,long? segment=null)
            {
                Directory.CreateDirectory(folder);
                Write(Path.Combine(folder,"manifest.json"),new Manifest(Study,from,until,101*Day,new string('a',64),new string('b',64),
                    "h1.json",new string('c',64),symbols,segment,segment is null?null:"resume"));
                Write(Path.Combine(folder,"terms.json"),TermsFixture());
                Write(Path.Combine(folder,"frozen.json"),Array.Empty<Frozen>());
                Write(Path.Combine(folder,"h1.json"),new Input(Array.Empty<NativeSourceSeries>()));
                Write(Path.Combine(folder,"coverage.json"),symbols.SelectMany(symbol=>new[]{"BID","ASK"}.Select(side=>
                    new Coverage(symbol,side,from,new[]{new[]{from,until-1}}))).ToArray());
                return new EnvironmentData(folder);
            }
            void Touch(EnvironmentData env,long clock)
            {
                foreach(string symbol in symbols)
                {
                    env.Points[symbol][0].At=env.Points[symbol][1].At=clock;
                    env.Points[symbol][0].Value=symbol=="EURUSD"?1.10m:100m;
                    env.Points[symbol][1].Value=symbol=="EURUSD"?1.11m:100.01m;
                }
            }
            Book Seed(string folder,out EnvironmentData env)
            {
                env=Setup(folder);Touch(env,4*Day+10);
                var b=new Book("ENTRY_AND_PROTECTION",env,folder,Path.Combine(folder,"public"));opened.Add(b);
                var source=new Offer("S",1,4*Day+10,at+Hour,1,100,1,5,99,105,4,1,1,24,5,from-1);
                var q=env.Quote("S",4*Day+10)??throw new Exception("FUNDING_FIXTURE_QUOTE");
                b.Event(4*Day+10,"REQUEST_OPEN","held","S",1,1,reason:"NATIVE_CONDITIONAL_SELECTION");
                b.Event(4*Day+11,"OPEN_FILL","held","S",1,1,q.Ask,NativeFundedLedger.Fee(q,1,1),q.MarginPerUnit);
                b.held["held"]=new(source,4*Day+11);
                Touch(env,at-2);
                var candidate=source with{Symbol="T",At=at-2,End=at+Hour};
                b.Event(at-2,"REQUEST_OPEN","pending","T",1,1,reason:"NATIVE_CONDITIONAL_SELECTION");
                b.pending["pending"]=new("pending",candidate,at-2,1,false,"NATIVE_CONDITIONAL_SELECTION");
                Touch(env,at);return b;
            }
            try
            {
                var positive=Seed(Path.Combine(root,"positive"),out _);
                positive.Tick(at);
                Check(positive.ledger.PositionSnapshot().Any(p=>p.Id=="pending"),"FUNDED_PENDING_POSITIVE_CONTROL_MUST_FILL");

                string original=Path.Combine(root,"original");
                var guarded=Seed(original,out var env);
                // No eligible quote existed at the earlier charge clock in this
                // fixture. The first later quote cannot settle that charge.
                guarded.Clock(at);
                Check(guarded.unknownFunding>0&&guarded.fundingGaps.Count>0&&guarded.pending.ContainsKey("pending"),
                    "PENDING_EXISTS_WHEN_FUNDING_AUTHORITY_IS_LOST");
                guarded.FinalizeNative(at);
                string resumed=Path.Combine(root,"restored"),resume=Path.Combine(resumed,"resume");Directory.CreateDirectory(resume);
                foreach(var f in Directory.GetFiles(Path.Combine(original,"protected")))File.Copy(f,Path.Combine(resume,Path.GetFileName(f)));
                Write(Path.Combine(resume,"market-continuation.json"),new MarketResume("MXM_ANNUAL_MONETARY_MARKET_PREFIX_V1",
                    true,from,at+1,at,env.Gap,env.Points.Select(p=>new MarketPoint(p.Key,p.Value[0].At,p.Value[0].Value,p.Value[1].At,p.Value[1].Value)).ToArray()));
                var restoredEnv=Setup(resumed,at+1);
                var restored=new Book("ENTRY_AND_PROTECTION",restoredEnv,resumed,Path.Combine(resumed,"public"));opened.Add(restored);
                Check(restored.pending.ContainsKey("pending")&&!restored.FundingAllowsOpen,"RESTORED_PENDING_FUNDING_AUTHORITY_UNKNOWN");
                guarded.Tick(at);
                Check(!guarded.ledger.PositionSnapshot().Any(p=>p.Id=="pending")&&!guarded.pending.ContainsKey("pending")&&
                    guarded.rejects.GetValueOrDefault("FILL_FINANCING_AUTHORITY_UNKNOWN")==1,
                    "SAME_CLOCK_UNKNOWN_FUNDING_MUST_EXPIRE_UNTRANSMITTED_OPEN");
                restored.Tick(at+1);
                Check(!restored.ledger.PositionSnapshot().Any(p=>p.Id=="pending")&&!restored.pending.ContainsKey("pending")&&
                    restored.fundingGaps.Count>0&&restored.rejects.GetValueOrDefault("FILL_FINANCING_AUTHORITY_UNKNOWN")==1,
                    "RESTORED_PENDING_MUST_NOT_FILL_AFTER_HELD_CLOSE");
                restored.unknownFunding=0;
                Check(!restored.FundingAllowsOpen,"UNRESOLVED_WINDOW_ALONE_BLOCKS_OPEN");
                restored.fundingGaps.Clear();restored.unknownFunding=1;
                Check(!restored.FundingAllowsOpen,"PRESERVED_UNKNOWN_ACCRUAL_POLICY_BLOCKS_OPEN");
                Console.WriteLine("PENDING_OPEN_FUNDING_LOSS_SAME_CLOCK_RESTORE_CLOSE_AND_POSITIVE_CONTROL_PASS");
            }
            finally
            {
                foreach(var b in opened){b.money.Dispose();b.management.Dispose();b.admissions.Dispose();b.facts.Dispose();}
                if(Directory.Exists(root))Directory.Delete(root,true);
            }
        }
    }
}
