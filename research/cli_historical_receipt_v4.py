"""Credential-free normalized multipass evidence validator.
V2/V3 and certified AUTHENTICATE_ONLY v7 stay immutable.
This does not parse a vendor .optres format or authorize native execution.
"""
from decimal import Decimal
import hashlib, itertools, json, math, struct
from .cli_historical_contract_v2 import compile_plan, require
from .cli_historical_receipt_v3 import exact_json, expected_context

INTEGER_TYPES={"Int32":(-2**31,2**31-1),"Int64":(-2**63,2**63-1)}
NUMERIC_TYPES=set(INTEGER_TYPES)|{"Double","Single","Decimal"}

def number(v):
    require(type(v) in (int,float,Decimal),"V4_NUMBER_TYPE")
    d=Decimal(str(v));require(d.is_finite(),"V4_NONFINITE")
    return d

def typed_key(p,v):
    kind=p["Type"]
    if kind=="Boolean":
        require(type(v) is bool,"V4_BOOLEAN");return ("Boolean",v)
    if kind=="String":
        require(type(v) is str,"V4_STRING");return ("String",v)
    require(kind in NUMERIC_TYPES,"V4_UNOBSERVED_METADATA_TYPE")
    d=number(v)
    if kind in INTEGER_TYPES:
        lo,hi=INTEGER_TYPES[kind]
        require(d==d.to_integral_value() and lo<=d<=hi,"V4_INTEGER")
    if kind in ("Double","Single"):
        f=float(d)
        if kind=="Single":
            try:f=struct.unpack("!f",struct.pack("!f",f))[0]
            except OverflowError:raise ValueError("V4_NATIVE_FLOAT_RANGE")
        require(math.isfinite(f) and (d==0 or f!=0),"V4_NATIVE_FLOAT_RANGE")
        d=Decimal(str(f))
    if kind=="Decimal":
        require(d.copy_abs()<=Decimal("79228162514264337593543950335"),"V4_NATIVE_DECIMAL_RANGE")
        if d==0:d=Decimal(0)
        sign,digits,exponent=d.as_tuple()
        digits=list(digits)
        while exponent<0 and digits and digits[-1]==0:
            digits.pop();exponent+=1
        require(exponent>=-28,"V4_NATIVE_DECIMAL_SCALE")
        coefficient=int("".join(map(str,digits)) or "0")*10**max(exponent,0)
        require(coefficient<=79228162514264337593543950335,"V4_NATIVE_DECIMAL_COEFFICIENT")
    for field,sign in (("MinValue",1),("MaxValue",-1)):
        if p.get(field) is not None:
            bound=number(p[field])
            require(d>=bound if sign==1 else d<=bound,"V4_METADATA_BOUND")
    return (kind,d)

def metadata(raw,digest):
    require(hashlib.sha256(raw).hexdigest()==digest,"V4_METADATA_HASH")
    data=exact_json(raw)
    require(data["Type"]=="cBot" and data["AccessRights"]=="None","V4_METADATA_SCOPE")
    rows=data["Parameters"];params={p["PropertyName"]:p for p in rows}
    require(len(params)==len(rows),"V4_DUPLICATE_PARAMETER")
    return params

def domain(p,spec):
    require(type(spec) is dict,"V4_DOMAIN")
    if set(spec)=={"Values"}:
        values=spec["Values"]
        require(type(values) is list and len(values)>0,"V4_VALUES")
        keys=[typed_key(p,v) for v in values]
    else:
        require(set(spec)=={"From","Through","Step"} and p["Type"] in NUMERIC_TYPES,"V4_RANGE")
        first,last,step=(number(spec[k]) for k in ("From","Through","Step"))
        require(step>0 and last>=first and (last-first)%step==0,"V4_RANGE_ALIGNMENT")
        count=int((last-first)/step)+1
        keys=[typed_key(p,first+i*step) for i in range(count)]
    require(len(set(keys))==len(keys),"V4_DUPLICATE_DOMAIN_VALUE")
    return set(keys)

def validate(plan,raw_metadata,metadata_sha,domains,receipt,artifacts):
    contract=compile_plan(plan);params=metadata(raw_metadata,metadata_sha)
    require(set(domains)==set(params),"V4_EXPLICIT_PARAMETER_CLOSURE")
    allowed={name:domain(params[name],spec) for name,spec in domains.items()}
    fields={"Schema","PlanSha256","MetadataSha256","InputHashes","EffectiveContext","Passes","Complete"}
    require(type(receipt) is dict and set(receipt)==fields,"V4_RECEIPT_FIELDS")
    require(receipt["Schema"]=="MXM_NORMALIZED_MULTIPASS_V4" and receipt["Complete"] is True,"V4_COMPLETE")
    require(receipt["PlanSha256"]==contract["PlanSha256"] and receipt["MetadataSha256"]==metadata_sha
        and receipt["InputHashes"]==plan["InputsSha256"],"V4_BINDING")
    require(receipt["EffectiveContext"]==expected_context(plan),"V4_CONTEXT")
    require(type(receipt["Passes"]) is list and len(receipt["Passes"])>0,"V4_PASSES")
    seen=set();configs=[];zero=0
    for p in receipt["Passes"]:
        require(set(p)=={"PassId","Timeframe","Parameters","NativeTrades","ReportSha256","CbotsetSha256"},"V4_PASS_FIELDS")
        require(type(p["PassId"]) is str and p["PassId"] and p["PassId"] not in seen,"V4_PASS_ID")
        seen.add(p["PassId"])
        require(p["Timeframe"] in plan["Timeframes"] and type(p["Parameters"]) is dict
            and set(p["Parameters"])==set(params),"V4_EFFECTIVE_PARAMETERS")
        keys=tuple(typed_key(params[n],p["Parameters"][n]) for n in sorted(params))
        require(all(k in allowed[n] for n,k in zip(sorted(params),keys)),"V4_EFFECTIVE_DOMAIN")
        configs.append((p["Timeframe"],keys))
        require(type(p["NativeTrades"]) is int and p["NativeTrades"]>=0,"V4_NATIVE_TRADES")
        zero+=p["NativeTrades"]==0
        for field in ("ReportSha256","CbotsetSha256"):
            digest=p[field]
            require(type(digest) is str and digest in artifacts and type(artifacts[digest]) is bytes
                and hashlib.sha256(artifacts[digest]).hexdigest()==digest,"V4_ARTIFACT_BYTES")
    op=plan["Operation"]
    if op.startswith("GRID_"):
        expected=len(plan["Timeframes"])*math.prod(len(x) for x in allowed.values())
        require(len(configs)==expected and len(set(configs))==expected,"V4_GRID_COVERAGE")
    elif op.startswith("GENETIC_"):
        expected=None
    else:
        expected=1
        require(len(configs)==1 and all(len(x)==1 for x in allowed.values()),"V4_BACKTEST_FIXED")
    return {"ValidatedPasses":len(configs),"ZeroTradePassesPreserved":zero,"ExpectedGridPasses":expected,
        "RepeatedGeneticConfigurations":len(configs)-len(set(configs)),
        "EvidenceLevel":"NORMALIZED_WITH_HASHED_BYTES","RawProviderSemanticsVerified":False,
        "AuthenticExecutionCertified":False,"NativeOptimizerExecutedByValidator":False,
        "CBotCredentialIsolationCertified":False,"RealExecutionAuthorized":False,
        "NativeEconomicParity":False,"Orders":0,"CloudActivated":False}
