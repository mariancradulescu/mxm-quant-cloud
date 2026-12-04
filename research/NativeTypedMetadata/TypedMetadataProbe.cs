using cAlgo.API;
namespace Mxm.Research;
public enum MetadataSignalMode { ObserveOnly=0, ClosedPrice=1, CrossMarket=2 }
// Research-only metadata probe. Never instantiated by an authorized workflow.
// No trade, account, storage, network or restoration API is invoked.
[Robot(TimeZone=TimeZones.UTC,AccessRights=AccessRights.None)]
public sealed class TypedMetadataProbe:Robot
{
    [Parameter("Lookback",DefaultValue=12,MinValue=3,MaxValue=96,Step=3)]
    public int Lookback {get;set;}
    [Parameter("RiskFraction",DefaultValue=.05,MinValue=.01,MaxValue=.15,Step=.01)]
    public double RiskFraction {get;set;}
    [Parameter("Enabled",DefaultValue=false)]
    public bool Enabled {get;set;}
    [Parameter("Mode",DefaultValue=MetadataSignalMode.ObserveOnly)]
    public MetadataSignalMode Mode {get;set;}
    [Parameter("MarketName",DefaultValue="EURUSD")]
    public string MarketName {get;set;}="";
    [Parameter("ContextFrame",DefaultValue="Minute5")]
    public TimeFrame ContextFrame {get;set;}=TimeFrame.Minute5;
    protected override void OnStart() { }
}
