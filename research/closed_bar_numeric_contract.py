"""MXM closed-market-bar wire boundary, V1. Only named fields are converted.
Original source bytes remain immutable. No float, coercion of null, or rounding.
"""
from collections import Counter
from decimal import Decimal
import re
from .decode import need, CaptureContractError

VERSION="MXM_CLOSED_BAR_DECIMAL_I64_V1"
PRICE=("Open","High","Low","Close")
INTEGER=("OpenAt","CloseAt","TickVolume")
FIELDS=INTEGER+PRICE
MAX_I64=2**63-1
MAX_DECIMAL=2**96-1
# Exact invariant decimal lexical grammar (JSON number, or same string).
NUM=re.compile(r"-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?\Z")
INT=re.compile(r"(?:0|[1-9][0-9]*)\Z")

def representation(v):
    if type(v) is int:return "INTEGER_TOKEN"
    if type(v) is Decimal:return "DECIMAL_TOKEN"
    if type(v) is str:return "STRING_TOKEN"
    if v is None:return "NULL"
    return "INVALID_TYPE"

def i64(v):
    if type(v) is str:
        need(len(v)<=19 and INT.fullmatch(v) is not None,"BAR_I64_LEXICAL")
        v=int(v)
    need(type(v) is int and 0<=v<=MAX_I64,"BAR_I64_DOMAIN")
    return v

def price(v):
    if type(v) is str:
        need(len(v)<=128 and NUM.fullmatch(v) is not None,"BAR_DECIMAL_LEXICAL")
        v=Decimal(v)
    elif type(v) is int:v=Decimal(v)
    need(type(v) is Decimal and v.is_finite() and v>0,"BAR_DECIMAL_DOMAIN")
    # Remove only insignificant trailing zeros without applying the ambient
    # Decimal context (which may otherwise round a valid 29-digit .NET value).
    sign,digits,exp=v.as_tuple();digits=list(digits)
    while len(digits)>1 and digits[-1]==0:
        digits.pop();exp+=1
    need(exp>=-28 and len(digits)+max(exp,0)<=29,"BAR_DECIMAL_EXACT_RANGE")
    coefficient=int("".join(map(str,digits)))*10**max(exp,0)
    need(coefficient<=MAX_DECIMAL,"BAR_DECIMAL_96BIT")
    result=Decimal((sign,tuple(digits),exp))
    need(result==v,"BAR_DECIMAL_NO_ROUNDING")
    return result

def ohlc_order(row):
    """Geometry on already normalized prices; no extra consumer field required."""
    return row["Low"]<=min(row["Open"],row["Close"])<=max(row["Open"],row["Close"])<=row["High"]

def bar(raw,width,census):
    need(type(raw) is dict and set(FIELDS)<=set(raw),"BAR_REQUIRED_FIELDS")
    for field in FIELDS:census[field][representation(raw[field])]+=1
    row={k:i64(raw[k]) for k in INTEGER}
    row.update({k:price(raw[k]) for k in PRICE})
    need(type(width) is int and width>0 and row["CloseAt"]-row["OpenAt"]==width and row["CloseAt"]>0,
        "BAR_CLOSED_CLOCK_WIDTH")
    need(ohlc_order(row),"BAR_OHLC_ORDER")
    return row

def series(markets,timeframe,width):
    result=[];census={k:Counter() for k in FIELDS};symbols=set();extra=Counter()
    for entry in markets:
        m=entry["Market"];name=m["Name"];kind=m.get("OfficialAssetClass")
        need(type(name) is str and name.strip()==name and bool(name) and name not in symbols and
            (kind is None or type(kind) is str),"BAR_SERIES_IDENTITY")
        symbols.add(name)
        rows=[];clocks=set()
        need(type(m[timeframe]) is list,"BAR_SERIES_ARRAY")
        for raw in m[timeframe]:
            row=bar(raw,width,census)
            need(row["CloseAt"] not in clocks,"BAR_DUPLICATE_CLOSE_CLOCK")
            clocks.add(row["CloseAt"]);rows.append(row)
            extra.update(set(raw)-set(FIELDS))
        result.append(dict(Symbol=name,AssetClass=kind,Bars=rows))
    return result,dict(Version=VERSION,Timeframe=timeframe,WidthMs=width,Symbols=len(result),
        Bars=sum(len(x["Bars"]) for x in result),FieldTokenTypes={k:dict(v) for k,v in census.items()},
        NonContractFields=dict(extra),SourceOrderPreserved=True,Imputations=0,FloatConversions=0)

def literal():
    from tempfile import TemporaryDirectory
    from pathlib import Path
    from .bounded_exact_json import write
    from .merge_eur_scenarios import read
    p=Decimal("1.2345678901234567890123456789")
    raw=dict(OpenAt=1,CloseAt=3600001,TickVolume=0,Open=p,High="2.00",Low="1",Close=str(p))
    result,c=series([dict(Market=dict(Name="X",OfficialAssetClass=None,H1=[raw]))],"H1",3600000)
    need(result[0]["Bars"][0]["Close"]==p and c["FieldTokenTypes"]["Close"]=={"STRING_TOKEN":1},"BAR_MIXED_LITERAL")
    with TemporaryDirectory() as tmp:
        path=Path(tmp)/"projection.json";write(path,result)
        need(read(path)==result and type(read(path)[0]["Bars"][0]["Close"]) is Decimal,"BAR_SERIALIZER_EXACT")
    for v in (None,True,0,1.2,"NaN","Infinity"," 1","1,5","1_000","1e-29","7922816251426433759354395033.6","79228162514264337593543950336","1.00000000000000000000000000001"):
        accepted=False
        try:price(v);accepted=True
        except (CaptureContractError,ValueError,ArithmeticError):pass
        need(not accepted,"BAR_NEGATIVE_PRICE_CONTROL")
    for v in (None,True,1.0,Decimal("1.0"),"1.0","-1",2**63):
        accepted=False
        try:i64(v);accepted=True
        except (CaptureContractError,ValueError,ArithmeticError):pass
        need(not accepted,"BAR_NEGATIVE_INTEGER_CONTROL")
    for patch in (dict(High="0.9"),dict(CloseAt=3600000),dict(TickVolume=-1),dict(Close=None)):
        accepted=False
        try:bar(dict(raw,**patch),3600000,{k:Counter() for k in FIELDS});accepted=True
        except (CaptureContractError,ValueError,ArithmeticError):pass
        need(not accepted,"BAR_NEGATIVE_GEOMETRY_CONTROL")
    need(price("79228162514264337593543950335")==Decimal(MAX_DECIMAL),"BAR_MAX_DECIMAL_EXACT")
    print("CLOSED_BAR_NUMERIC_CONTRACT_V1_LITERAL_PASS",flush=True)
