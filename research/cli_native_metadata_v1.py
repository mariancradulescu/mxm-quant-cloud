"""Adapter of genuinely observed CLI 5.10.1 and SDK metadata to requests only."""
import hashlib,json
from pathlib import Path
from .cli_historical_receipt_v4 import exact_json,typed_key,domain,NUMERIC_TYPES
from .cli_historical_contract_v2 import require
from .cli_optimizer_adapter_v5 import text_value
SDK_SHA="dd8233b61a1df15a99207502d95a57861860ec3355cea41ecdb7dc7581ed4ea9"
CLI_SHA="46d6bc0d21cbc40214f52063f29fcf0e68666b3bc51ddee16985529929f61428"
ALGO_SHA="925edf8b163bbf43d9fc28a32c3436d79fd8092bc86e0cf5d17d893c43eb4448"
FIXTURES=Path("research/fixtures/native-typed-cli-net10")
def decode(sdk_raw,cli_raw):
    require(hashlib.sha256(sdk_raw).hexdigest()==SDK_SHA and hashlib.sha256(cli_raw).hexdigest()==CLI_SHA,"NATIVE_METADATA_ORIGINAL_HASH")
    sdk=exact_json(sdk_raw);cli=exact_json(cli_raw)
    require(len(sdk)==1 and sdk[0]["Flags"]=="Robot" and cli["Type"]=="cBot" and cli["AccessRights"]=="None","NATIVE_METADATA_SCOPE")
    left={p["PropertyName"]:p for p in sdk[0]["Parameters"]};right={p["PropertyName"]:p for p in cli["Parameters"]}
    require(len(left)==len(sdk[0]["Parameters"]) and len(right)==len(cli["Parameters"]) and set(left)==set(right),"NATIVE_METADATA_CLOSURE")
    result={}
    for name,s in left.items():
        c=right[name];kind=s["ParameterType"]
        require(c["Type"]==kind,"NATIVE_METADATA_TYPE_CONTRADICTION")
        for bound in ("MinValue","MaxValue"):
            require(s.get(bound)==c.get(bound),"NATIVE_METADATA_BOUND_CONTRADICTION")
        p={"PropertyName":name,"NativeType":kind,"Type":"Int32" if kind=="Integer" else kind,
            "DefaultValue":s["DefaultValue"]}
        for bound in ("MinValue","MaxValue","Step"):
            if bound in s:p[bound]=s[bound]
        if kind=="Enum":
            require(s["EnumValues"]==c["EnumValues"] and bool(s["EnumValues"]),"NATIVE_ENUM_CONTRADICTION")
            p["EnumValues"]=s["EnumValues"]
        if kind=="TimeFrame":
            require(type(s["DefaultValue"]) is str and type(c["DefaultValue"]) is dict,"NATIVE_FRAME_DEFAULT_WITNESS")
            p["NativeDefaultObject"]=c["DefaultValue"]
            # Exact observed default pair. No invented general enum-code mapping
            # or claim that other officially supported timeframes are unavailable.
            p["ObservedTimeframeTokens"]=[s["DefaultValue"]]
        else:require(s["DefaultValue"]==c["DefaultValue"],"NATIVE_DEFAULT_CONTRADICTION")
        check(p,p["DefaultValue"]);result[name]=p
    return result
def check(p,value):
    if p["Type"]=="Enum":
        key=typed_key({"Type":"Int32"},value)
        require(key[1] in p["EnumValues"].values(),"NATIVE_ENUM_VALUE_UNDECLARED")
        return key
    if p["Type"]=="TimeFrame":
        require(type(value) is str and value in p["ObservedTimeframeTokens"],"UNOBSERVED_TIMEFRAME_VALUE_REQUIRES_CATALOG")
        return ("TimeFrame",value)
    return typed_key(p,value)
def compile_parameters(params,sweep,pinned):
    require(set(sweep).isdisjoint(pinned) and (set(sweep)|set(pinned))<=set(params),"NATIVE_REQUEST_CLOSURE")
    require(bool(sweep),"NATIVE_EMPTY_SWEEP")
    rows=[];passes=1
    for name,p in params.items():
        if name not in sweep:
            v=pinned.get(name,p["DefaultValue"]);check(p,v)
            rows.append({"Name":name,"Optimize":False,"Value":text_value(v)});continue
        spec=sweep[name]
        if p["Type"] in NUMERIC_TYPES:
            values=domain(p,spec)
            row={"Name":name,"Optimize":True}
            if set(spec)=={"Values"}:row["Values"]=[text_value(v) for v in spec["Values"]]
            else:row.update(Min=text_value(spec["From"]),Max=text_value(spec["Through"]),Step=text_value(spec["Step"]))
        else:
            require(set(spec)=={"Values"} and type(spec["Values"]) is list and bool(spec["Values"]),"NATIVE_DISCRETE_DOMAIN")
            values=[check(p,v) for v in spec["Values"]]
            require(len(set(values))==len(values),"NATIVE_DUPLICATE_NATIVE_VALUE")
            row={"Name":name,"Optimize":True,"Values":[text_value(v) for v in spec["Values"]]}
        passes*=len(values);rows.append(row)
    return {"parameters":rows},passes
def main():
    sdk=(FIXTURES/"sdk-metadata.json").read_bytes();cli=(FIXTURES/"cli-metadata.txt").read_bytes();params=decode(sdk,cli)
    config,count=compile_parameters(params,{"Lookback":{"Values":[3,6]},"RiskFraction":{"Values":[.01,.02,.03]},
        "Mode":{"Values":[0,1,2]}},{"Enabled":False})
    out=Path("evidence/native-metadata-adapter");out.mkdir(parents=True,exist_ok=True)
    (out/"parameters.json").write_text(json.dumps(config,indent=2))
    receipt={"Study":"ACTUAL_NATIVE_METADATA_REQUEST_ADAPTER_1","SourceRun":47364867017,
        "AlgoSha256":ALGO_SHA,"SdkMetadataSha256":SDK_SHA,"CliMetadataSha256":CLI_SHA,
        "Parameters":list(params),"NativeEnumNames":list(params["Mode"]["EnumValues"]),
        "TimeframeDefaultWitness":{"SdkToken":params["ContextFrame"]["DefaultValue"],
            "CliObject":params["ContextFrame"]["NativeDefaultObject"]},
        "PlannedGridCombinations":count,"ActualGridPasses":0,"ActualGeneticPasses":0,
        "ActualBacktests":0,"RawOptresParsed":False,"AlgorithmCredentialIsolationCertified":False,
        "RealCredentialsUsed":False,"Orders":0,"CloudActivated":False}
    (out/"receipt.json").write_text(json.dumps(receipt,indent=2));print(json.dumps(receipt))
if __name__=="__main__":main()
