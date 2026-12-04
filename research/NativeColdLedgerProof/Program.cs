using System.Text.Json;
using Mxm.Core;

static void Require(bool ok,string message) { if(!ok) throw new InvalidOperationException(message); }
static LedgerQuote Q(long at,decimal bid=10m)=>new("SYNTH",at,bid,bid+.01m,1,1,0,.1m,1);
static LedgerEvent E(string id,long at,string kind,decimal units=2,decimal price=0,LedgerQuote[]? quotes=null)=>
    new(id,at,kind,"native-position","SYNTH",1,units,price,.1m,1,0,0,0,1000,"SYNTHETIC_TEST_ONLY",new string('a',64),quotes??Array.Empty<LedgerQuote>());
static NativeFundedLedger Cold(IEnumerable<LedgerEvent> witnessedPrefix) {
    var book=new NativeFundedLedger();
    foreach(var e in witnessedPrefix)book.Apply(e);
    return book;
}
var events=new[]{E("intent",1000,"REQUEST_OPEN"), E("fill",2000,"OPEN_FILL",price:10.01m,quotes:new[]{Q(2000)}),
    E("adverse-mark",2500,"MARK",quotes:new[]{Q(2500,8m)}),
    E("close-intent",3000,"REQUEST_CLOSE"),
    E("partial",4000,"CLOSE_FILL",units:1,price:11m,quotes:new[]{Q(4000,11m)}),
    E("final",5000,"CLOSE_FILL",units:1,price:11m,quotes:new[]{Q(5000,11m)})};
var labels=new[]{"FLAT","PENDING_BEFORE_FILL","HELD_AFTER_FILL","ADVERSE_MARK","PENDING_CLOSE","PARTIAL_CLOSE","CLOSED"};
var uninterrupted=new NativeFundedLedger();
var references=new List<LedgerSummary>{uninterrupted.Summary()};
foreach(var e in events){uninterrupted.Apply(e);references.Add(uninterrupted.Summary());}
var rows=new List<object>();
for(int n=0;n<=events.Length;n++){
    // No Restore, checkpoint, prior book object or local disk is supplied.
    var rebuilt=Cold(events.Take(n));
    var at=rebuilt.Summary();
    Require(at==references[n],"PREFIX_"+n);
    if(n>0){rebuilt.Apply(events[n-1]);Require(at==rebuilt.Summary(),"DUPLICATE_"+n);}
    foreach(var e in events.Skip(n))rebuilt.Apply(e);
    Require(rebuilt.Summary()==uninterrupted.Summary(),"CONTINUATION_"+n);
    Require(rebuilt.ClosedFragments().SequenceEqual(uninterrupted.ClosedFragments()),"CLOSED_FRAGMENTS_"+n);
    rows.Add(new {Context=labels[n],PrefixEvents=n,PrefixExact=true,ContinuationExact=true,Summary=at});
}
Require(references[3].MaximumSampledDrawdown>0,"ADVERSE_MARK_NOT_WITNESSED");
Require(uninterrupted.Summary().CashEur==301.68m,"CASH_IDENTITY");
var cancelled=Cold(new[]{events[0],E("cancel",1500,"CONFIRMED_CANCEL")});
Require(cancelled.Summary().PendingIntents==0&&cancelled.Summary().CashEur==300,"CANCEL");
var stale=Cold(new[]{events[0],events[1],E("missing",4000,"MARK")});
Require(stale.Summary().LiquidationEquityEur is null&&stale.Summary().HistoryEvidenceIncomplete,"MISSING_MARK");
bool rejected=false;
try {stale.Apply(E("unsafe",4001,"REQUEST_OPEN") with {PositionId="other"});} catch(ArgumentException){rejected=true;}
Require(rejected,"MISSING_MARK_ADMISSION");
var conflicting=Cold(events);
bool conflict=false;
try {conflicting.Apply(events[^1] with {FeeEur=.2m});}catch(InvalidOperationException){conflict=true;}
Require(conflict&&conflicting.Summary()==uninterrupted.Summary(),"CONFLICT");
Console.WriteLine(JsonSerializer.Serialize(new{Study="COLD_LEDGER_PREFIX_PROOF_1",Synthetic=true,NoPriorStateInput=true,Rows=rows,Cancelled=cancelled.Summary(),MissingMark=stale.Summary(),ConflictingDuplicateRejected=conflict,FullBrokerHistoryAvailable=false,BrokerRecoveryCertified=false,CloudRuntimeCertified=false,Orders=0,CloudActivated=false},new JsonSerializerOptions{WriteIndented=true}));