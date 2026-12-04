"""Read exact SDK/native-CLI metadata without inventing a vendor report schema."""
import hashlib,json
from pathlib import Path
ROOT=Path("evidence/native-typed-metadata")
def main():
    sdk=json.loads((ROOT/"sdk-metadata.json").read_text())
    assert isinstance(sdk,list) and len(sdk)==1 and sdk[0]["Flags"]=="Robot"
    params=sdk[0]["Parameters"]
    expected={"Lookback","RiskFraction","Enabled","Mode","MarketName","ContextFrame"}
    observed={x.get("PropertyName",x.get("Name")) for x in params}
    assert observed==expected,(observed,params)
    raw=(ROOT/"cli-metadata.txt").read_text()
    assert all(x in raw for x in expected),"CLI_DID_NOT_EXPOSE_ALL_TYPED_PROPERTIES"
    result={"Study":"NATIVE_TYPED_CLI_METADATA_NET10_1","TargetFramework":"net10.0","Sdk":"10.0.404",
        "RobotTypes":1,"NativeParameters":params,"ParameterNames":sorted(observed),
        "AlgoSha256":hashlib.sha256((ROOT/"NATIVE_TYPED_METADATA_PROBE_NOT_PRODUCT.algo").read_bytes()).hexdigest(),
        "NativeCliMetadataExecuted":True,"NativeAlgoProcessExecuted":False,"BacktestsExecuted":0,
        "GridExecuted":False,"GeneticExecuted":False,"RealCredentialsUsed":False,
        "AlgorithmCredentialIsolationCertified":False,"OperationalProduct":False,"Orders":0,"CloudActivated":False}
    (ROOT/"receipt.json").write_text(json.dumps(result,indent=2))
    print(json.dumps(result))
if __name__=="__main__":main()
