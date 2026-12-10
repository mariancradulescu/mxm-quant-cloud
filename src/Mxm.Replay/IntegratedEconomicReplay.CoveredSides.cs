using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed partial class EerEvidence
    {
        bool CoveredSideRecoveryEnabled=>Environment.GetEnvironmentVariable("MXM_ECONOMIC_COVERED_SIDE_MARKS")=="1";
        // Enabled only by the immutable equity restatement entrypoint.
        // Conditional latest-observed quote basis, not executable liquidity.
        public bool AllowBothCoveredHeldMarks {get;init;}
        // Frozen valuation only. Market-time age, not execution freshness.
        public bool AllowConditionalMarketTimeHeldMarks {get;init;}
        // Original event restatement only: an explicit latest-observed FX
        // convention within the EXISTING two-hour wall-age bound. This never
        // supplies a tradable quote or an official open/closed classification.
        public bool AllowFrozenWallTimeFx {get;init;}
        SourceQuote? FrozenWallTimeFxPair(string name,long at,out bool conflict)
        {
            conflict=false;
            if(!AllowFrozenWallTimeFx||!AllowBothCoveredHeldMarks||!AllowConditionalMarketTimeHeldMarks)return null;
            NativeHistoricalFundingPrefix? Side(bool bid,out bool bad)
            {
                bool tc=false,rc=false;bad=false;
                var tick=ValuationTape?.InspectPrefix(name,bid,at,7_200_000L,out tc);
                var registered=HeldRegistry?.InspectAt(name,bid,at,out rc);
                if(registered?.PriceAtCharge(at,7_200_000L) is null)registered=null;
                if(tc||rc||tick is not null&&registered is not null&&(tick.At!=registered.At||tick.Price!=registered.Price))
                {bad=true;return null;}
                var prefix=tick??registered;
                if(prefix is null||prefix.SearchThrough!=at||prefix.PriceAtCharge(at,7_200_000L) is null)return null;
                var grid=At(name,at);
                if(grid is not null)
                {
                    long stamp=bid?grid.BidAt:grid.AskAt;decimal price=bid?grid.Bid:grid.Ask;
                    if(stamp<=at&&(stamp>prefix.At||stamp==prefix.At&&price!=prefix.Price)){bad=true;return null;}
                }
                return prefix;
            }
            var b=Side(true,out bool bc);var a=Side(false,out bool ac);conflict=bc||ac;
            if(conflict||b is null||a is null)return null;
            if(a.Price<b.Price){conflict=true;return null;}
            return new(at,b.At,a.At,b.Price,a.Price,null!);
        }
        NativeOriginalFxRate? FrozenWallTimeHeldFx(string asset,long at)
        {
            if(!AllowFrozenWallTimeFx)return null;
            (decimal,decimal)? Pair(EerHop hop)
            {
                var fresh=ComposedHeldPair(hop.Symbol,at,out bool conflict);
                if(conflict)return null;
                var q=fresh??FrozenWallTimeFxPair(hop.Symbol,at,out conflict);
                return !conflict&&q is not null?(q.Bid,q.Ask):null;
            }
            return VerifiedAlternativeRoute(asset,at,Input.Routes.Values.SelectMany(x=>x).ToArray(),Pair);
        }
        SourceQuote? ClosedCoveredPair(string name,long at,out bool conflict)
        {
            conflict=false;
            if(marketTimeCalendars.GetValueOrDefault(name) is not {Valid:true} calendar||
                !VerifiedClosedNow(name,at))return null;
            NativeHistoricalFundingPrefix? Side(bool bid,out bool bad)
            {
                bool tc=false,rc=false;bad=false;
                var tick=ValuationTape?.InspectPrefix(name,bid,at,345_600_000L,out tc);
                var registered=HeldRegistry?.InspectAt(name,bid,at,out rc);
                if(registered?.PriceAtCharge(at,345_600_000L) is null)registered=null;
                if(tc||rc||tick is not null&&registered is not null&&(tick.At!=registered.At||tick.Price!=registered.Price))
                {bad=true;return null;}
                var p=tick??registered;
                if(registered is not null&&ValuationTape?.ContradictsPrefix(name,bid,registered,at)==true)
                {bad=true;return null;}
                if(p is null||NativeMarketTimeFx.ResolveClosedCovered(p,at,calendar) is null)return null;
                var grid=At(name,at);
                if(grid is not null)
                {
                    long stamp=bid?grid.BidAt:grid.AskAt;decimal price=bid?grid.Bid:grid.Ask;
                    if(stamp>at||stamp>p.At||stamp==p.At&&price!=p.Price){bad=true;return null;}
                }
                return p;
            }
            var b=Side(true,out bool bc);var a=Side(false,out bool ac);conflict=bc||ac;
            if(conflict||b is null||a is null)return null;
            if(a.Price<b.Price){conflict=true;return null;}
            return new(at,b.At,a.At,b.Price,a.Price,null!);
        }
        SourceQuote? ConditionalMarketTimePair(string name,long at,out bool conflict)
        {
            conflict=false;
            if(!AllowConditionalMarketTimeHeldMarks||marketTimeCalendars.GetValueOrDefault(name) is not {Valid:true} calendar)return null;
            NativeHistoricalFundingPrefix? Side(bool bid,out bool bad)
            {
                bool tc=false,rc=false;bad=false;
                var tick=ValuationTape?.InspectPrefix(name,bid,at,345_600_000L,out tc);
                var registered=HeldRegistry?.InspectAt(name,bid,at,out rc);
                if(registered?.PriceAtCharge(at,345_600_000L) is null)registered=null;
                if(tc||rc||tick is not null&&registered is not null&&(tick.At!=registered.At||tick.Price!=registered.Price))
                {bad=true;return null;}
                var p=tick??registered;
                if(p is null||p.PriceAtCharge(at,345_600_000L) is null||
                    calendar.OpenAge(p.At,at) is not long age||age>7_200_000L)return null;
                var grid=At(name,at);
                if(grid is not null)
                {
                    long stamp=bid?grid.BidAt:grid.AskAt;decimal price=bid?grid.Bid:grid.Ask;
                    if(stamp<=at&&(stamp>p.At||stamp==p.At&&price!=p.Price)){bad=true;return null;}
                }
                return p;
            }
            var b=Side(true,out bool bc);var a=Side(false,out bool ac);conflict=bc||ac;
            if(conflict||b is null||a is null)return null;
            if(a.Price<b.Price){conflict=true;return null;}
            return new(at,b.At,a.At,b.Price,a.Price,null!);
        }
        NativeOriginalFxRate? ConditionalMarketTimeHeldFx(string asset,long at)
        {
            if(!AllowConditionalMarketTimeHeldMarks)return null;
            (decimal,decimal)? Pair(EerHop hop)
            {
                var fresh=ComposedHeldPair(hop.Symbol,at,out bool conflict);
                if(conflict)return null;
                var q=fresh??CoveredStablePair(hop.Symbol,at,out conflict,allowBoth:true);
                if(conflict)return null;
                q??=ConditionalMarketTimePair(hop.Symbol,at,out conflict);
                return !conflict&&q is not null?(q.Bid,q.Ask):null;
            }
            return VerifiedAlternativeRoute(asset,at,Input.Routes.Values.SelectMany(x=>x).ToArray(),Pair);
        }
        // Valuation-only hypothesis. One side must have a recent actual update.
        // A slower side needs an authenticated latest-prefix proof extending
        // exactly through this clock. Its original event time is preserved.
        // This does not produce an executable frame, a new quote or a fill.
        SourceQuote? CoveredStablePair(string name,long at,out bool conflict,bool allowBoth=false)
        {
            conflict=false;
            if(!marketCalendars.TryGetValue(name,out var market)||marketTimeCalendars.GetValueOrDefault(name)?.Valid!=true||
                market.ScheduledClocks is null||market.AmbiguousCalendarClocks is null)return null;
            long grid=at-(at-EurOffset)%EurStep;
            if(Array.BinarySearch(market.ScheduledClocks,grid)<0||Array.BinarySearch(market.AmbiguousCalendarClocks,grid)>=0)return null;
            NativeHistoricalFundingPrefix? Side(bool bid,out bool bad)
            {
                bool tc=false,rc=false;bad=false;
                var tick=ValuationTape?.InspectPrefix(name,bid,at,7_200_000L,out tc);
                var registered=HeldRegistry?.InspectAt(name,bid,at,out rc);
                if(registered?.PriceAtCharge(at,7_200_000L) is null)registered=null;
                if(tc||rc||tick is not null&&registered is not null&&(tick.At!=registered.At||tick.Price!=registered.Price))
                {bad=true;return null;}
                var prefix=tick??registered;
                var observed=At(name,at);long? stamp=observed is null?null:bid?observed.BidAt:observed.AskAt;
                decimal? price=observed is null?null:bid?observed.Bid:observed.Ask;
                if(prefix is not null&&stamp.HasValue&&stamp<=at&&at-stamp<=30_000L&&
                    (stamp>prefix.At||stamp==prefix.At&&price!=prefix.Price))
                {bad=true;return null;}
                if(prefix is not null&&prefix.SearchThrough==at&&prefix.PriceAtCharge(at,7_200_000L) is not null)return prefix;
                return null;
            }
            var b=Side(true,out bool bc);var a=Side(false,out bool ac);conflict=bc||ac;
            if(conflict||b is null||a is null||a.Price<b.Price||
                !allowBoth&&at-b.At>30_000L&&at-a.At>30_000L)return null;
            // Do not carry a pre-break side into a newly reopened session.
            // Every covered decision-grid interval from the older observation
            // to this valuation must be officially open and unambiguous.
            long oldest=Math.Min(b.At,a.At);
            if(oldest<Input.Start)return null;
            for(long g=oldest-(oldest-EurOffset)%EurStep;g<=grid;g+=EurStep)
                if(Array.BinarySearch(market.ScheduledClocks,g)<0||
                    Array.BinarySearch(market.AmbiguousCalendarClocks,g)>=0)return null;
            return new(at,b.At,a.At,b.Price,a.Price,null!);
        }
        NativeOriginalFxRate? BothCoveredHeldFx(string asset,long at)
        {
            if(!AllowBothCoveredHeldMarks)return null;
            (decimal,decimal)? Pair(EerHop hop)
            {
                var fresh=ComposedHeldPair(hop.Symbol,at,out bool conflict);
                if(conflict)return null;
                var quote=fresh??CoveredStablePair(hop.Symbol,at,out conflict,allowBoth:true);
                return !conflict&&quote is not null?(quote.Bid,quote.Ask):null;
            }
            return VerifiedAlternativeRoute(asset,at,Input.Routes.Values.SelectMany(x=>x).ToArray(),Pair);
        }
        NativeOriginalFxRate? CoveredSideHeldFx(string asset,long at)
        {
            if(!CoveredSideRecoveryEnabled)return null;
            (decimal,decimal)? Pair(EerHop hop)
            {
                var fresh=ComposedHeldPair(hop.Symbol,at,out bool conflict);
                if(conflict)return null;
                var quote=fresh??CoveredStablePair(hop.Symbol,at,out conflict);
                return !conflict&&quote is not null?(quote.Bid,quote.Ask):null;
            }
            return VerifiedAlternativeRoute(asset,at,Input.Routes.Values.SelectMany(x=>x).ToArray(),Pair);
        }
    }
}
