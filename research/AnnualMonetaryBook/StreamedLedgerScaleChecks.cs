using Mxm.Core;
internal static partial class Program
{
    static void VerifyStreamedLedgerScale()
    {
        // Genuine application of deterministic synthetic MARK facts; no
        // historical result or trade claim. Cross the actual failure size.
        var ledger=new NativeFundedLedger(30000);
        const int count=2200000;
        string evidence=new string('a',64);
        LedgerEvent Fact(int i)=>new("SCALE-MARK-"+i.ToString("D10"),i,"MARK","","",0,0,0,0,0,0,0,0,1,"SCALE",evidence,Array.Empty<LedgerQuote>());
        for(int i=1;i<=count;i++)ledger.Apply(Fact(i));
        var before=ledger.Summary();
        string path=Path.Combine(Path.GetTempPath(),"mxm-streamed-ledger-"+Guid.NewGuid().ToString("N"));
        using var checkpoint=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,FileOptions.DeleteOnClose);
        ledger.WriteCheckpoint(checkpoint);
        Check(checkpoint.Length>185578416L,"ANNUAL_STREAMED_LEDGER_REAL_SCALE");
        long bytes=checkpoint.Length;
        checkpoint.Position=0;var copy=NativeFundedLedger.RestoreCheckpoint(checkpoint);
        Check(copy.Summary()==before&&copy.CheckpointClock==count,"ANNUAL_STREAMED_LEDGER_SUMMARY_CLOCK_CHAIN");
        copy.Apply(Fact(1));copy.Apply(Fact(count));
        Check(copy.Summary()==before,"ANNUAL_STREAMED_LEDGER_OLD_EVENT_IDEMPOTENCE");
        bool conflict=false;try{copy.Apply(Fact(1) with{Reason="CONFLICT"});}catch(InvalidOperationException){conflict=true;}
        Check(conflict,"ANNUAL_STREAMED_LEDGER_CONFLICT_REJECTED");
        ledger.Apply(Fact(count+1));copy.Apply(Fact(count+1));
        Check(ledger.Summary()==copy.Summary(),"ANNUAL_STREAMED_LEDGER_NEXT_EVENT_CHAIN");
        checkpoint.Position=bytes-20;int original=checkpoint.ReadByte();checkpoint.Position=bytes-20;checkpoint.WriteByte((byte)(original^1));checkpoint.Flush();
        checkpoint.Position=0;bool rejected=false;try{NativeFundedLedger.RestoreCheckpoint(checkpoint);}catch(ArgumentException){rejected=true;}
        Check(rejected,"ANNUAL_STREAMED_LEDGER_CORRUPTION_REJECTED");
        var small=new NativeFundedLedger();small.Apply(Fact(1));
        using var legacy=new MemoryStream(System.Text.Encoding.UTF8.GetBytes(small.Checkpoint()));
        Check(NativeFundedLedger.RestoreCheckpoint(legacy).Summary()==small.Summary(),"ANNUAL_STREAMED_LEDGER_LEGACY_READ");
        Console.WriteLine("ANNUAL_STREAMED_LEDGER_SCALE_PARITY_PASS bytes="+bytes+" facts="+count);
    }
}
