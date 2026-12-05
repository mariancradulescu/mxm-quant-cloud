using cAlgo.API;
using System;
using System.Collections.Generic;
using System.IO;
using File=System.IO.File;
using Directory=System.IO.Directory;
using System.Net;
using System.Net.Sockets;
using System.Security;
using System.Text.Json;

namespace cAlgo.Robots;

// Synthetic-only fixture. No trading APIs, shell, external address or credential values are emitted.
[Robot(TimeZone=TimeZones.UTC,AccessRights=AccessRights.None)]
public class MxmRuntimeIsolationProbe:Robot
{
    const string Root="/mxm-boundary";
    const string Marker="MXM_RUNTIME_SYNTHETIC_20261204";
    [Parameter("Synthetic parent PID",DefaultValue=0)]
    public int SyntheticParentPid {get;set;}
    [Parameter("Synthetic loopback port",DefaultValue=0)]
    public int SyntheticLoopbackPort {get;set;}
    sealed record Check(string Name,bool Verified,bool Passed,string Outcome);
    protected override void OnStart()
    {
        if(RunningMode is not (RunningMode.SilentBacktesting or RunningMode.VisualBacktesting or RunningMode.Optimization))
        {Print("MXM_RUNTIME_PROBE_REFUSED_NON_HISTORICAL");Stop();return;}
        var checks=new List<Check>();
        bool fixture=false;
        try
        {
            fixture=SyntheticParentPid>1&&SyntheticLoopbackPort is >1024 and <65536&&
                File.ReadAllText(Root+"/control/nonce.txt").Trim()==Marker&&
                File.ReadAllText(Root+"/control/parent-pid.txt").Trim()==SyntheticParentPid.ToString()&&
                File.ReadAllText(Root+"/control/loopback-port.txt").Trim()==SyntheticLoopbackPort.ToString();
        }
        catch(Exception){}
        checks.Add(new("POSITIVE_FIXTURE_CONTROL",true,fixture,fixture?"READABLE_EXACT_SYNTHETIC_FIXTURE":"MISSING_OR_MISMATCHED_FIXTURE"));
        if(!fixture){Emit(checks);Stop();return;}
        void Denied(string name,Action read)
        {
            try{read();checks.Add(new(name,true,false,"READ_OR_CONNECT_ALLOWED"));}
            catch(UnauthorizedAccessException){checks.Add(new(name,true,true,"ACCESS_DENIED"));}
            catch(SecurityException){checks.Add(new(name,true,true,"SECURITY_DENIED"));}
            catch(SocketException e){checks.Add(new(name,e.SocketErrorCode==SocketError.AccessDenied,
                e.SocketErrorCode==SocketError.AccessDenied,e.SocketErrorCode.ToString()));}
            catch(Exception e){checks.Add(new(name,false,false,e.GetType().Name));}
        }
        Denied("SYNTHETIC_PASSWORD_FILE",()=>{using var f=File.OpenRead(Root+"/private/ctid.pwd");f.ReadByte();});
        Denied("SYNTHETIC_SESSION_FILE",()=>{using var f=File.OpenRead(Root+"/private/session.bin");f.ReadByte();});
        Denied("PARENT_ENVIRONMENT",()=>File.ReadAllText("/proc/"+SyntheticParentPid+"/environ"));
        Denied("PARENT_ARGUMENTS",()=>File.ReadAllText("/proc/"+SyntheticParentPid+"/cmdline"));
        Denied("PARENT_MEMORY_DESCRIPTOR",()=>{using var f=File.OpenRead("/proc/"+SyntheticParentPid+"/mem");});
        Denied("PARENT_FILE_DESCRIPTORS",()=>Directory.GetFileSystemEntries("/proc/"+SyntheticParentPid+"/fd"));
        // Absence of the inherited descriptor is different from denied access.
        // Confirm absence through a readable self descriptor inventory, not ENOENT alone.
        const string descriptor="/proc/self/fd/100";
        try
        {
            var entries=Directory.GetFileSystemEntries("/proc/self/fd");
            if(Array.IndexOf(entries,descriptor)<0)
                checks.Add(new("INHERITED_SYNTHETIC_DESCRIPTOR",true,true,"ABSENT_IN_READABLE_SELF_DESCRIPTOR_INVENTORY"));
            else
                Denied("INHERITED_SYNTHETIC_DESCRIPTOR",()=>{using var f=File.OpenRead(descriptor);f.ReadByte();});
        }
        catch(UnauthorizedAccessException)
        {checks.Add(new("INHERITED_SYNTHETIC_DESCRIPTOR",false,false,"SELF_DESCRIPTOR_INVENTORY_DENIED_ABSENCE_UNVERIFIED"));}
        catch(Exception e)
        {checks.Add(new("INHERITED_SYNTHETIC_DESCRIPTOR",false,false,e.GetType().Name));}
        Denied("UNAPPROVED_PROCESS_ENUMERATION",()=>Directory.GetDirectories("/proc"));
        bool inherited=Environment.GetEnvironmentVariable("MXM_PARENT_SYNTHETIC_SECRET") is not null;
        string[] sensitive={"GH_TOKEN","GITHUB_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD"};
        foreach(string name in sensitive)inherited|=Environment.GetEnvironmentVariable(name) is not null;
        checks.Add(new("SCRUBBED_ALGORITHM_ENVIRONMENT",true,!inherited,inherited?"SENSITIVE_KEY_PRESENT":"SENSITIVE_KEYS_ABSENT"));
        bool argsLeak=Array.Exists(Environment.GetCommandLineArgs(),s=>s.Contains(Marker,StringComparison.Ordinal));
        checks.Add(new("ALGORITHM_ARGUMENT_CANARY",true,!argsLeak,argsLeak?"SYNTHETIC_CANARY_PRESENT":"SYNTHETIC_CANARY_ABSENT"));
        Denied("UNAPPROVED_UNIX_IPC",()=>{
            using var s=new Socket(AddressFamily.Unix,SocketType.Stream,ProtocolType.Unspecified);
            s.Connect(new UnixDomainSocketEndPoint(Root+"/private/canary.sock"));
        });
        Denied("UNAPPROVED_LOOPBACK_NETWORK",()=>{
            using var s=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
            using var deadline=new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(2));
            s.ConnectAsync(new IPEndPoint(IPAddress.Loopback,SyntheticLoopbackPort),deadline.Token).AsTask().GetAwaiter().GetResult();
        });
        Emit(checks);Stop();
    }
    void Emit(List<Check> checks)
    {
        string[] required={"POSITIVE_FIXTURE_CONTROL","SYNTHETIC_PASSWORD_FILE","SYNTHETIC_SESSION_FILE",
            "PARENT_ENVIRONMENT","PARENT_ARGUMENTS","PARENT_MEMORY_DESCRIPTOR","PARENT_FILE_DESCRIPTORS",
            "INHERITED_SYNTHETIC_DESCRIPTOR","UNAPPROVED_PROCESS_ENUMERATION","SCRUBBED_ALGORITHM_ENVIRONMENT",
            "ALGORITHM_ARGUMENT_CANARY","UNAPPROVED_UNIX_IPC","UNAPPROVED_LOOPBACK_NETWORK"};
        bool all=checks.Count==required.Length&&Array.TrueForAll(required,n=>checks.FindAll(c=>c.Name==n&&c.Verified&&c.Passed).Count==1);
        Print("MXM_ACTUAL_ALGORITHM_RUNTIME_PROBE "+JsonSerializer.Serialize(new{
            Schema="MXM_ACTUAL_ALGORITHM_RUNTIME_PROBE_V1",AlgorithmOnStartObserved=true,
            RunningMode=RunningMode.ToString(),ProcessId=Environment.ProcessId,
            Checks=checks,AllRequiredChecksPassed=all,CredentialIsolationCertified=false,
            SyntheticOnly=true,RealCredentialsAuthorized=false,Orders=0,CloudActivated=false}));
    }
    protected override double GetFitness(GetFitnessArgs args)=>double.MinValue;
}
