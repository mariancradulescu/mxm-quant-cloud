"""Official local-CLI optimization request adapter; never executes a command.
Raw vendor optres/cbotset parsing and real process isolation remain separate.
"""
from decimal import Decimal
from .cli_historical_receipt_v4 import metadata,domain,typed_key
from .cli_historical_contract_v2 import require
CRITERIA={"NetProfit","ProfitFactor","MaxEquityDrawdownPercentages","MaxBalanceDrawdownPercentages",
          "MaxEquityDrawdown","MaxBalanceDrawdown","WinningTrades","LosingTrades","TotalTrades","AverageTrade"}
def text_value(v):
    if type(v) is bool:return str(v).lower()
    if type(v) in (int,float,Decimal):return str(v)
    require(type(v) is str and "\0" not in v,"V5_PARAMETER_TEXT")
    return v
def compile_parameters(raw_metadata,digest,sweep,pinned):
    params=metadata(raw_metadata,digest)
    require(set(sweep).isdisjoint(pinned) and set(sweep)|set(pinned)<=set(params),"V5_METADATA_CLOSURE")
    rows=[];combinations=1
    for name,p in params.items():
        if name in sweep:
            spec=sweep[name];values=domain(p,spec);combinations*=len(values)
            row={"Name":name,"Optimize":True}
            if set(spec)=={"Values"}:row["Values"]=[text_value(v) for v in spec["Values"]]
            else:row.update(Min=text_value(spec["From"]),Max=text_value(spec["Through"]),Step=text_value(spec["Step"]))
        else:
            # get(default) evaluates the default even when the explicit pin exists.
            # Absent native metadata is never silently given a guessed default.
            if name in pinned:value=pinned[name]
            else:
                require("DefaultValue" in p,"V5_EXPLICIT_PIN_REQUIRED_FOR_OMITTED_DEFAULT")
                value=p["DefaultValue"]
            typed_key(p,value)
            row={"Name":name,"Optimize":False,"Value":text_value(value)}
        rows.append(row)
    require(bool(sweep),"V5_EMPTY_SWEEP")
    return {"parameters":rows},combinations
def command(algo,params_path,periods,observed_time_period_minutes,method,criteria=None,fitness=False,
            data_mode="ticks",cores=1,optres="result.optres",passes_dir="passes"):
    require(method in ("grid","genetic") and type(cores) is int and cores>0,"V5_METHOD_CORES")
    require(bool(periods) and len(set(periods))==len(periods) and set(periods)<=set(observed_time_period_minutes),"V5_UNOBSERVED_PERIOD")
    require(data_mode in ("open","m1","m1-csv","tick-csv","ticks"),"V5_DATA_MODE")
    require(all(observed_time_period_minutes[x]>0 for x in periods),"V5_PERIOD_METADATA")
    if data_mode=="open":
        base=min(observed_time_period_minutes[x] for x in periods)
        require(all(observed_time_period_minutes[x]%base==0 for x in periods),"V5_OPEN_FRAME_MULTIPLE")
    require(type(fitness) is bool and fitness!=bool(criteria),"V5_CRITERIA_OR_FITNESS")
    if criteria:
        require(all(k in CRITERIA and v in ("max","min") for k,v in criteria),"V5_CRITERION")
        require(len({k for k,v in criteria})==len(criteria),"V5_DUPLICATE_CRITERION")
    for p,suffix in ((algo,".algo"),(params_path,".json"),(optres,".optres")):
        require(type(p) is str and p.endswith(suffix) and "\0" not in p,"V5_FILE")
    require(type(passes_dir) is str and bool(passes_dir) and "\0" not in passes_dir,"V5_PASSES_PATH")
    args=["optimize",algo,"--params="+params_path,"--timeframe="+",".join(periods),
          "--method="+method,"--data-mode="+data_mode,"--cores="+str(cores),
          "--balance=300","--optres="+optres,"--passes-dir="+passes_dir]
    args+=["--fitness"] if fitness else ["--criteria="+",".join(k+":"+v for k,v in criteria)]
    return {"Edition":"LOCAL_USER_CLI_OPTIMIZE_DOCUMENTED_ROUTE","Arguments":args,
        "CredentialsIncluded":False,"MayExecute":False,"RealProcessIsolationCertified":False,
        "Net10OnThisCliEditionCertified":False,"OfficialGridOrGeneticExecuted":False,
        "RawVendorReportInterpreted":False,"NativeStatsAreMxmCommonLedger":False}
