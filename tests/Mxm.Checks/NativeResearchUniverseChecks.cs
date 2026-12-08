using System;
using System.Linq;
using Mxm.Core;

public static class NativeResearchUniverseChecks
{
    public static void Run(Action<bool,string> check)
    {
        var plan=NativeResearchUniverse.Resolve("EURUSD;NAS100;MISSING;EURUSD",
            "US500",new[]{"AUDUSD","GBPUSD"},
            name=>name is "EURUSD" or "NAS100");
        check(plan.ResearchSymbols.SequenceEqual(new[]{"EURUSD","NAS100"})&&
              plan.Unavailable.SequenceEqual(new[]{"MISSING"})&&
              plan.Symbols.SequenceEqual(new[]{"AUDUSD","GBPUSD","US500","EURUSD","NAS100"}),
              "read-only multiasset universe includes never-held markets and preserves all broker exposure");
        var empty=NativeResearchUniverse.Resolve("","US500",new[]{"GBPUSD"},
            _=>true);
        check(empty.ResearchSymbols.Length==0&&
              empty.Symbols.SequenceEqual(new[]{"GBPUSD","US500"}),
              "empty research universe preserves existing account observation lanes");
        var tooLarge=NativeResearchUniverse.Resolve(string.Join(",",Enumerable.Range(1,257)
            .Select(x=>"SYM"+x)),"US500",new[]{"HELD"},_=>true);
        check(tooLarge.ResearchSymbols.Length==0&&
              tooLarge.Symbols.SequenceEqual(new[]{"HELD","US500"})&&
              tooLarge.Status=="NATIVE_UNIVERSE_INVALID_OR_TOO_LARGE",
              "oversized universe cannot silently truncate while hiding held exposure");
        var configured=string.Join(",",Enumerable.Range(1,96).Select(i=>"ROT"+i));
        var windows=Enumerable.Range(0,3).Select(i=>
            NativeResearchUniverse.Resolve(configured,"US500",new[]{"HELD"},
                _=>true,sweep:i)).ToArray();
        check(windows.All(w=>w.ResearchSymbols.Length==32 &&
                  w.Symbols.Contains("HELD")&&w.Symbols.Contains("US500")&&
                  w.Status=="NATIVE_UNIVERSE_ROTATING_OBSERVATION_ONLY") &&
              windows.SelectMany(w=>w.ResearchSymbols).Distinct().Count()==96,
              "96 preconfigured genuine symbols rotate over three 32-market sweeps without dropping broker exposure");
        var malformed=NativeResearchUniverse.Resolve("EURUSD,GBP/USD","US500",
            Array.Empty<string>(),_=>true);
        check(malformed.ResearchSymbols.Length==0&&malformed.Symbols.Length==1,
            "invalid research name fails closed without suppressing chart monitoring");
        var inventory=Enumerable.Range(1,5343).Select(i=>"OFFICIAL"+i).ToArray();
        var survey=Enumerable.Range(0,(inventory.Length+31)/32).Select(i=>
            NativeResearchUniverse.ResolveInventory(inventory,"CHART",new[]{"HELD","PENDING"},
                _=>true,i,32)).ToArray();
        check(survey.All(w=>w.ResearchSymbols.Length<=32&&w.Symbols.Contains("HELD")&&w.Symbols.Contains("PENDING"))&&
            survey.SelectMany(w=>w.ResearchSymbols).Distinct().Count()==5343,
            "official 5343-name inventory has full rotating observation coverage without 256 cap; held pending retained");
        var roster=new[]{"A","B","C","D"};
        var history=new[]{
            new NativeResearchSurveyEvidence("A",900,900,900,true,2000,900,240,900,2),
            new NativeResearchSurveyEvidence("B",900,900,900,true,2000,900,20,900,1),
            new NativeResearchSurveyEvidence("C",900,900,900,false,1500),
            new NativeResearchSurveyEvidence("D",1200,1200,1200,true,2000,1200,1,1200,100)};
        var low=NativeResearchSurvey.Plan(roster,new[]{"HELD","PENDING"},history,1000,100,2,100);
        check(low.Forced.SequenceEqual(new[]{"HELD","PENDING"})&&low.DeferredClosed==1&&low.Selected.Contains("D"),
            "survey forces held pending, defers only known closed and ignores future observation");
        var reopened=NativeResearchSurvey.Plan(roster,Array.Empty<string>(),history,1600,100,4,300);
        check(reopened.Selected.Contains("C")&&reopened.DeferredClosed==0,
            "expired official closed-session evidence cannot exclude market");
        var candidates=history.Take(2).ToArray();
        check(NativeResearchSurvey.Plan(new[]{"A","B"},Array.Empty<string>(),candidates,1000,1000,1,100).Selected.Single()=="B"&&
            NativeResearchSurvey.Plan(new[]{"A","B"},Array.Empty<string>(),candidates,1000,1000,1,300).Selected.Single()=="A",
            "previous common free margin changes observation priority, never funding eligibility");
        var terms=new NativeResearchMarketTerms("EURUSD",true,
            1.1000,1.1001,1000,23,25);
        var screen=NativeResearchMarketCapacity.Screen(terms);
        check(screen.QuoteUsable&&screen.SpreadBps>0&&
              screen.EitherDirectionWithinInitial300&&
              screen.BothDirectionsWithinStressed210&&
              screen.Status=="BROKER_PRESENT_SNAPSHOT_ONLY_NOT_FINANCED_NET",
              "current bid ask and both sided minimum margin screen remain non-financed");
        var expensive=NativeResearchMarketCapacity.Screen(terms with {
            BuyMinimumMarginEur=190,SellMinimumMarginEur=220});
        check(expensive.EitherDirectionWithinInitial300&&
              !expensive.BothDirectionsWithinStressed210,
              "300 EUR static minimum-margin possibility does not claim 210 EUR downside capacity");
        var impossible=NativeResearchMarketCapacity.Screen(terms with {
            BuyMinimumMarginEur=310,SellMinimumMarginEur=320});
        check(!impossible.EitherDirectionWithinInitial300,
              "minimum volume beyond 300 EUR is excluded from initial static capacity");
        var invalid=NativeResearchMarketCapacity.Screen(terms with {
            Ask=double.NaN});
        check(!invalid.QuoteUsable&&!invalid.EitherDirectionWithinInitial300,
              "invalid broker quote never becomes candidate capital evidence");
    }
}
