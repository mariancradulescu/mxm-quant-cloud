"""Protected decode of already-authenticated original account deal packets.
No broker request, no raw deal/ID/amount exported, no historical policy replay.
"""
from pathlib import Path
import base64, json, os, subprocess, tempfile
from decimal import Decimal
from . import source_history_universe as s
from .owner_source_history_use import verified_original, SOURCE_RUN, PLAIN_SHA, RECEIPT_SHA
from .ctrader_proto import OpenApiMessages_pb2 as m, OpenApiModelMessages_pb2 as model
from .decode import need

def main():
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    packets, receipt=verified_original(Path("original-source-history"), key)
    account=s.decode(packets[0]["reqType"],packets[0]["req"]).ctidTraderAccountId
    need(s.original_account(account),"DEAL_ORIGINAL_ACCOUNT")
    trader=None; assets={}; symbols={}
    for packet in packets:
        q=s.decode(packet["reqType"],packet["req"])
        r=s.decode(packet["resType"],packet["res"])
        need(q.ctidTraderAccountId==r.ctidTraderAccountId==account,"DEAL_PACKET_ACCOUNT")
        if type(r) is m.ProtoOATraderRes: trader=r.trader
        if type(r) is m.ProtoOAAssetListRes: assets={a.assetId:a.name for a in r.asset}
        if type(r) is m.ProtoOASymbolsListRes: symbols={a.symbolId:a for a in r.symbol}
    need(trader is not None and assets.get(trader.depositAssetId)=="EUR","DEAL_DEPOSIT_EUR")
    rows=[]; seen=set(); missing_symbols=0; terminal=0
    complete={(w["start"],w["end"]) for w in receipt["dealWindows"] if w["status"]==s.VERIFIED}
    for packet in packets:
        if packet["reqType"]!="ProtoOADealListReq": continue
        q=s.decode(packet["reqType"],packet["req"])
        r=s.decode(packet["resType"],packet["res"])
        if (q.fromTimestamp,q.toTimestamp) not in complete: continue
        need(s.matching(r,m.ProtoOADealListRes,account) and not r.hasMore,"DEAL_TERMINAL_PACKET")
        terminal+=1
        for d in r.deal:
            need(d.IsInitialized() and d.dealId not in seen and
                 (q.fromTimestamp<=d.createTimestamp<=q.toTimestamp or q.fromTimestamp<=d.executionTimestamp<=q.toTimestamp),
                 "DEAL_ROW_BINDING")
            seen.add(d.dealId)
            sym=symbols.get(d.symbolId)
            if sym is None or not sym.HasField("symbolName"):
                missing_symbols+=1; continue
            c=d.closePositionDetail if d.HasField("closePositionDetail") else None
            def field(o,n): return s.field(o,n) if o is not None else None
            raw=base64.b64decode(packet["res"],validate=True)
            evidence=s.digest(s.canonical(dict(source=SOURCE_RUN,plaintext=PLAIN_SHA,receipt=RECEIPT_SHA,
                packetSha256=s.digest(raw),dealId=d.dealId,availableAt=packet["availableAt"])))
            price=field(d,"executionPrice")
            if price is not None and (not Decimal(str(price)).is_finite() or price<=0): price=None
            rows.append(dict(AccountBinding=s.digest(("ctrader-account:"+str(account)).encode("ascii")),
                DealId=str(d.dealId),OrderId=str(d.orderId),PositionId=str(d.positionId),Symbol=sym.symbolName,
                Side=1 if d.tradeSide==model.BUY else -1 if d.tradeSide==model.SELL else 0,
                Units=d.filledVolume/100,At=d.executionTimestamp,KnownAt=packet["availableAt"],
                Status=model.ProtoOADealStatus.Name(d.dealStatus),ExecutionPrice=price,
                CommissionRaw=field(d,"commission"),DealMoneyDigits=field(d,"moneyDigits"),
                HasCloseDetail=c is not None,ClosedVolumeRaw=field(c,"closedVolume"),CloseMoneyDigits=field(c,"moneyDigits"),
                GrossRaw=field(c,"grossProfit"),SwapRaw=field(c,"swap"),CloseCommissionRaw=field(c,"commission"),
                ConversionFeeRaw=field(c,"pnlConversionFee"),QuoteIsDepositCurrency=sym.HasField("quoteAssetId") and
                    sym.quoteAssetId==trader.depositAssetId,PacketEvidenceHash=evidence))
    need(terminal==receipt["dealSummary"]["successfulTerminalWindows"] and
         len(seen)==receipt["dealSummary"]["uniqueDeals"],"DEAL_TERMINAL_ROSTER")
    with tempfile.TemporaryDirectory(prefix="mxm-deal-money-") as temp:
        p=Path(temp); (p/"input.json").write_bytes(s.canonical(rows))
        env=dict(os.environ);env.pop("R3_CUSTODY_PRIVATE_KEY_PEM",None)
        subprocess.run(["dotnet","src/Mxm.Replay/bin/Release/net10.0/Mxm.Replay.dll","--owner-official-deal-money-readback",
                        str(p/"input.json"),str(p/"out.json")],env=env,check=True,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
        report=json.loads((p/"out.json").read_text())
    report.update(SourceRun=SOURCE_RUN,SourcePlaintextSha256=PLAIN_SHA,SourceReceiptSha256=RECEIPT_SHA,
                  OriginalVerifiedTerminalWindows=terminal,OriginalUniqueDeals=len(seen),UnmappedSymbolDeals=missing_symbols,
                  SourceBindingVerified=True,SourceBrokerRequests=0,OriginalStrategyReplays=0,
                  NoRawDealDataExported=True)
    Path("official-deal-money-public.json").write_bytes(s.canonical(report)+b"\n")

if __name__=="__main__":
    try: main()
    except Exception as error:
        print("OFFICIAL_DEAL_MONEY_READBACK_FAILED",type(error).__name__,flush=True)
        raise SystemExit(1) from None
