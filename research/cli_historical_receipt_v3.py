"""Offline semantic validation of normalized evidence. Not an executor or raw report adapter.
No credential handling. V2 compiler remains immutable; no real authentication.
"""
from decimal import Decimal
import hashlib, json
from .cli_historical_contract_v2 import compile_plan, require

def exact_json(raw):
    def pairs(xs):
        d={}
        for k,v in xs:
            require(k not in d,"V3_DUPLICATE_KEY")
            d[k]=v
        return d
    return json.loads(raw,object_pairs_hook=pairs,parse_float=Decimal)

def validate_metadata(raw, expected_sha, assignments):
    require(hashlib.sha256(raw).hexdigest()==expected_sha,"V3_METADATA_HASH")
    data=exact_json(raw)
    require(data["Type"]=="cBot" and data["AccessRights"]=="None","V3_METADATA_TYPE")
    params={p["PropertyName"]:p for p in data["Parameters"]}
    require(len(params)==len(data["Parameters"]) and set(assignments)==set(params),"V3_EXPLICIT_METADATA_CLOSURE")
    for name,value in assignments.items():
        kind=params[name]["Type"]
        # Current actual product metadata has only Boolean/String.
        require((kind=="Boolean" and type(value) is bool) or (kind=="String" and type(value) is str),"V3_TYPE_OR_UNIMPLEMENTED_TYPE")
    return params

def expected_context(plan):
    return {"FromUtc":plan["FromUtc"],"ToUtc":plan["ToUtc"],"Symbol":plan["Symbol"],
        "Timeframes":plan["Timeframes"],"Currency":"EUR","StartingBalance":"300",
        "DataMode":plan["DataMode"],"Cost":plan["Cost"],"PreciseConversion":True}

def check_receipt(plan, raw_metadata, metadata_sha, assignments, receipt):
    contract=compile_plan(plan)
    validate_metadata(raw_metadata,metadata_sha,assignments)
    require(set(receipt)=={"Schema","Route","PlanSha256","MetadataSha256","InputHashes","EffectiveContext","Passes"},"V3_RECEIPT_FIELDS")
    require(receipt["Schema"]=="MXM_NORMALIZED_HISTORICAL_RECEIPT_V1" and receipt["Route"]=="BATCH","V3_ROUTE")
    require(receipt["PlanSha256"]==contract["PlanSha256"] and receipt["MetadataSha256"]==metadata_sha and receipt["InputHashes"]==plan["InputsSha256"],"V3_BINDING")
    require(receipt["EffectiveContext"]==expected_context(plan),"V3_EFFECTIVE_CONTEXT")
    # Fixed-parameter/backtest subset only. No fake optimizer pass parser.
    require(plan["Operation"] in ("BACKTEST","BACKTEST_NATIVE_MC"),"V3_OPTIMIZER_ADAPTER_NOT_IMPLEMENTED")
    require(type(receipt["Passes"]) is list and len(receipt["Passes"])==1,"V3_SINGLE_PASS")
    p=receipt["Passes"][0]
    require(set(p)=={"Timeframe","Parameters","NativeTrades"} and p["Timeframe"]==plan["Timeframes"][0] and p["Parameters"]==assignments and type(p["NativeTrades"]) is int and p["NativeTrades"]>=0,"V3_EFFECTIVE_PASS")
    return {"NormalizedReceiptMatched":True,"NativeTrades":p["NativeTrades"],"RawProviderOutputAdapterVerified":False,
        "InputBytesVerified":False,"RealExecutionAuthorized":False,"NativeEconomicParity":False,
        "CBotCredentialIsolationCertified":False,"Orders":0,"CloudActivated":False}
