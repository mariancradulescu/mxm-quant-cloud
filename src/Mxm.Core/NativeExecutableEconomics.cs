namespace Mxm.Core;

public sealed record NativeExecutableBracket(decimal Entry, decimal RiskEur, decimal RewardEur);

// Brackets are expressed on the executable exit side. An actual modeled
// exit still requires a later observed quote, which can exceed the level.
public static class NativeExecutableEconomics
{
    // Price primitives need price operands, not fee, FX or margin authority.
    // The algebraic result may be nonpositive in a projected scenario; callers
    // must not treat it as an executable monetary price.
    static bool ValidPriceOperands(int side, decimal price, decimal slippage)
        => side is (1 or -1) && price>0m && slippage>=0m;

    public static decimal EntryPrice(LedgerQuote quote, int side, decimal slippage)
    {
        if(quote.Bid<=0m||quote.Ask<quote.Bid||
            !ValidPriceOperands(side,side>0?quote.Ask:quote.Bid,slippage))
            throw new ArgumentException("ENTRY_PRICE_OPERANDS");
        return side>0?quote.Ask+slippage:quote.Bid-slippage;
    }

    public static decimal ExitPrice(decimal executableSide, int side, decimal slippage)
    {
        if(!ValidPriceOperands(side,executableSide,slippage))
            throw new ArgumentException("EXIT_PRICE_OPERANDS");
        return executableSide-side*slippage;
    }

    // Invalid inputs retain the strict primitive's exception. Only a
    // valid algebraic calculation with a nonpositive output is unknown.
    // No invented zero price, money, or margin authority.
    public static decimal? ExecutableExitPriceOrUnknown(decimal executableSide,int side,decimal slippage)
    {
        decimal price=ExitPrice(executableSide,side,slippage);
        return price>0m?price:null;
    }

    static bool ValidTradeMoney(LedgerQuote entry,LedgerQuote exit,int side,decimal units)
        => side is (1 or -1)&&units>0m&&entry.HasExecutableMonetaryOperands()&&
            exit.HasExecutableMonetaryOperands()&&
            string.Equals(entry.Symbol,exit.Symbol,StringComparison.Ordinal);

    // Spotware StopTriggerMethod.Trade uses Bid for a long stop and Ask for a short stop.
    // A trigger is a price observation. The execution price is independent.
    public static bool TradeStopReached(int side,decimal executableSide,decimal stop)
        => side*(executableSide-stop)<=0m;

    public static decimal EstimateNet(LedgerQuote entryQuote, LedgerQuote exitQuote,
        int side, decimal units, decimal entry, decimal exitSide, decimal exitSlippage)
        => EstimateNetOrUnknown(entryQuote,exitQuote,side,units,entry,exitSide,exitSlippage)
            ??throw new ArgumentException("ESTIMATE_NET_EXECUTABLE_PRICE");

    public static decimal? EstimateNetOrUnknown(LedgerQuote entryQuote, LedgerQuote exitQuote,
        int side, decimal units, decimal entry, decimal exitSide, decimal exitSlippage)
    {
        // Entry may be a prior modeled/observed price and exitSide may be a
        // prospective stop or target. Neither needs to equal today's quote.
        if(!ValidTradeMoney(entryQuote,exitQuote,side,units)||entry<=0m||
            !ValidPriceOperands(side,exitSide,exitSlippage))
            throw new ArgumentException("ESTIMATE_NET_MONETARY_OPERANDS");
        if(ExecutableExitPriceOrUnknown(exitSide,side,exitSlippage) is not decimal exit)return null;
        decimal movement = side * units * (exit - entry);
        return NativeFundedLedger.ConvertQuote(exitQuote, movement) -
            NativeFundedLedger.Fee(entryQuote,units,side)-NativeFundedLedger.Fee(exitQuote,units,-side);
    }

    // Incremental to cash: entry fees and posted financing are already booked.
    public static decimal LiquidationIncremental(LedgerQuote mark,int side,decimal units,decimal entryPrice,decimal fallbackSlippage=0m)
        =>LiquidationIncrementalOrUnknown(mark,side,units,entryPrice,fallbackSlippage)
            ??throw new ArgumentException("LIQUIDATION_INCREMENTAL_EXECUTABLE_PRICE");

    public static decimal? LiquidationIncrementalOrUnknown(LedgerQuote mark,int side,decimal units,decimal entryPrice,decimal fallbackSlippage=0m)
    {
        if(side is not (1 or -1)||units<=0m||entryPrice<=0m||!mark.HasExecutableMonetaryOperands()||
            mark.LiquidationSlippagePerSide is <0m||fallbackSlippage<0m)
            throw new ArgumentException("LIQUIDATION_INCREMENTAL_IDENTITY");
        decimal? exit=ExecutableExitPriceOrUnknown(side>0?mark.Bid:mark.Ask,side,
            mark.LiquidationSlippagePerSide??fallbackSlippage);
        return exit is decimal px?NativeFundedLedger.ConvertQuote(mark,side*units*(px-entryPrice))
            -NativeFundedLedger.Fee(mark,units,-side):null;
    }

    public static NativeExecutableBracket Bracket(LedgerQuote quote, int side, decimal units,
        decimal stop, decimal target, decimal entrySlippage, decimal exitSlippage)
        => BracketOrUnknown(quote,side,units,stop,target,entrySlippage,exitSlippage)
            ??throw new ArgumentException("BRACKET_EXECUTABLE_PRICE");

    public static NativeExecutableBracket? BracketOrUnknown(LedgerQuote quote, int side, decimal units,
        decimal stop, decimal target, decimal entrySlippage, decimal exitSlippage)
    {
        // Validate every independent operand even when one supported price
        // calculation has no executable output. Identity errors remain strict.
        decimal entry=EntryPrice(quote,side,entrySlippage);
        if(!ValidTradeMoney(quote,quote,side,units)||
            !ValidPriceOperands(side,stop,exitSlippage)||!ValidPriceOperands(side,target,exitSlippage))
            throw new ArgumentException("BRACKET_MONETARY_OPERANDS");
        if(entry<=0m)return null;
        decimal? stopNet=EstimateNetOrUnknown(quote,quote,side,units,entry,stop,exitSlippage);
        decimal? targetNet=EstimateNetOrUnknown(quote,quote,side,units,entry,target,exitSlippage);
        return stopNet is decimal loss&&targetNet is decimal reward?new(entry,-loss,reward):null;
    }

    internal static (decimal Gross,decimal Spread,decimal Slippage,decimal Conversion,decimal Converted) ClosedPriceMoney(
        LedgerQuote entry,LedgerQuote exit,int side,decimal units,decimal entryPrice,decimal exitPrice,
        decimal entrySlippage,decimal exitSlippage)
    {
        // This decomposition is for quote-bound modeled settlement (including
        // explicitly projected quotes), not arbitrary independent price inputs.
        if(!ValidTradeMoney(entry,exit,side,units)||entryPrice<=0m||exitPrice<=0m||
            entrySlippage<0m||exitSlippage<0m||
            entryPrice!=EntryPrice(entry,side,entrySlippage)||
            exitPrice!=ExitPrice(side>0?exit.Bid:exit.Ask,side,exitSlippage))
            throw new ArgumentException("CLOSED_PRICE_MONEY_OPERANDS");
        decimal converted=NativeFundedLedger.ConvertQuote(exit,side*units*(exitPrice-entryPrice));
        decimal reference=(exit.EurCredit+exit.EurDebit)/2;
        decimal gross=side*units*((exit.Bid+exit.Ask)/2-(entry.Bid+entry.Ask)/2)*reference;
        decimal spread=units*((entry.Ask-entry.Bid)+(exit.Ask-exit.Bid))/2*reference;
        decimal slip=units*(entrySlippage+exitSlippage)*reference;
        decimal conversion=gross-spread-slip-converted;
        if(conversion<-.000000001m)throw new InvalidOperationException("NATIVE_LEDGER_CONVERSION_COST");
        return (gross,spread,slip,Math.Max(0m,conversion),converted);
    }
}
