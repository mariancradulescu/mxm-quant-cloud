# A disposable, unauthenticated Windows runner. No account or algorithm start.
# No CLI compiler is invoked. Build is attempted only through observed GUI UIA.
$ErrorActionPreference = 'Stop'
$out = Join-Path (Get-Location) 'desktop-gui-public'
New-Item $out -ItemType Directory | Out-Null
$receipt = [ordered]@{
    Route='ACTUAL_WINDOWS_DESKTOP_GUI'; Authenticated=$false; Orders=0
    CloudActivated=$false; AlgoStarted=$false; CliCompilerInvoked=$false
    GuiBuildInvoked=$false; Net8AlgoCertified=$false; ExternalNet8ReferenceCertified=$false
    SessionId=(Get-Process -Id $PID).SessionId; UserInteractive=[Environment]::UserInteractive
    Result='NOT_YET_OBSERVED'; Source='https://ctrader.com/download'
}
function Save-Receipt { $receipt | ConvertTo-Json -Depth 10 | Set-Content (Join-Path $out 'receipt.json') -Encoding UTF8 }
function Write-UiSnapshot([string]$name) {
    $script:elements = @()
    $queue = New-Object System.Collections.Queue
    $queue.Enqueue(@([System.Windows.Automation.AutomationElement]::RootElement,0))
    $nodes = New-Object System.Collections.Generic.List[object]
    while ($queue.Count -gt 0 -and $nodes.Count -lt 6000) {
        $pair=$queue.Dequeue(); $el=$pair[0]; $depth=[int]$pair[1]
        try {
            $current=$el.Current
            $nodes.Add([pscustomobject]@{Depth=$depth; Name=$current.Name; AutomationId=$current.AutomationId;
                Class=$current.ClassName; Type=$current.ControlType.ProgrammaticName; ProcessId=$current.ProcessId;
                Enabled=$current.IsEnabled; Offscreen=$current.IsOffscreen})
            $script:elements += $el
            if ($depth -lt 10) {
                $children=$el.FindAll([System.Windows.Automation.TreeScope]::Children,[System.Windows.Automation.Condition]::TrueCondition)
                foreach($child in $children) { $queue.Enqueue(@($child,$depth+1)) }
            }
        } catch { }
    }
    $nodes | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $out ($name+'.json')) -Encoding UTF8
    try {
        $bounds=[System.Windows.Forms.SystemInformation]::VirtualScreen
        $bitmap=New-Object System.Drawing.Bitmap($bounds.Width,$bounds.Height)
        $graphics=[System.Drawing.Graphics]::FromImage($bitmap)
        $graphics.CopyFromScreen($bounds.Left,$bounds.Top,0,0,$bitmap.Size)
        $bitmap.Save((Join-Path $out ($name+'.png')),[System.Drawing.Imaging.ImageFormat]::Png)
        $graphics.Dispose();$bitmap.Dispose()
    } catch { $_.Exception.Message | Set-Content (Join-Path $out ($name+'-screenshot-error.txt')) }
    return ,$nodes.ToArray()
}
function Invoke-Observed([string]$exactName) {
    $candidates=@($script:elements | Where-Object { try { $_.Current.Name -eq $exactName -and $_.Current.IsEnabled -and -not $_.Current.IsOffscreen } catch { $false } })
    foreach($el in $candidates) {
        $pattern=$null
        if($el.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern,[ref]$pattern)) { $pattern.Invoke(); return $true }
        if($el.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern,[ref]$pattern)) { $pattern.Select(); return $true }
    }
    return $false
}
try {
    Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,System.Windows.Forms,System.Drawing
    dotnet --list-sdks | Set-Content (Join-Path $out 'installed-sdks.txt')
    $installer=Join-Path $env:RUNNER_TEMP 'ctrader-spotware-setup.exe'
    $url='https://getctraderwin.spotware.com/ctrader-spotware-setup.exe'
    Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $installer
    $signature=Get-AuthenticodeSignature $installer
    $receipt.Installer=[ordered]@{Url=$url; Sha256=(Get-FileHash $installer -Algorithm SHA256).Hash;
        Signature=[string]$signature.Status; Signer=$signature.SignerCertificate.Subject}
    Save-Receipt
    if($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'Spotware|cTrader') { throw 'Official installer signature unconfirmed' }
    $p=Start-Process $installer -PassThru
    if(-not $p.WaitForExit(240000)) { throw 'Normal Desktop installer did not finish in four minutes' }
    $receipt.Installer.ExitCode=$p.ExitCode
    if($p.ExitCode -ne 0) { throw 'Normal Desktop installer failed' }
    # A normal source project in the documented cAlgo project folder. This is
    # diagnostic compilation input, not a loaded/running trading instance.
    $documents=[Environment]::GetFolderPath('MyDocuments')
    $project=Join-Path $documents 'cAlgo\Sources\Robots\MxmGuiNet8Probe'
    New-Item $project -ItemType Directory -Force | Out-Null
    $csproj='<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><AlgoPublish>false</AlgoPublish></PropertyGroup><ItemGroup><PackageReference Include="cTrader.Automate" Version="1.0.21" /></ItemGroup></Project>'
    $cs='using cAlgo.API; namespace cAlgo.Robots { [Robot(AccessRights=AccessRights.None)] public class MxmGuiNet8Probe : Robot { protected override void OnStart() { Print(System.TimeProvider.System.GetUtcNow()); } } }'
    $csproj | Set-Content (Join-Path $project 'MxmGuiNet8Probe.csproj') -Encoding UTF8
    $cs | Set-Content (Join-Path $project 'MxmGuiNet8Probe.cs') -Encoding UTF8
    Copy-Item (Join-Path $project '*') $out
    $root=Join-Path $env:LOCALAPPDATA 'Spotware\cTrader'
    $executables=@(Get-ChildItem $root -Recurse -Filter '*.exe' -ErrorAction SilentlyContinue |
        Where-Object {$_.Name -in @('cTrader.exe','cTrader.Desktop.exe')})
    $receipt.DesktopExecutables=@($executables | ForEach-Object {
        [ordered]@{File=$_.FullName;Version=$_.VersionInfo.FileVersion;Sha256=(Get-FileHash $_.FullName -Algorithm SHA256).Hash}
    })
    $processes=@(Get-Process -ErrorAction SilentlyContinue | Where-Object {$_.ProcessName -match '^cTrader($|\.)'})
    if($processes.Count -eq 0 -and $executables.Count -gt 0) {
        $exe=$executables | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
        $sig=Get-AuthenticodeSignature $exe.FullName
        if($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'Spotware|cTrader') { throw 'Desktop executable signature unconfirmed' }
        Start-Process $exe.FullName | Out-Null
    }
    Start-Sleep -Seconds 20
    $nodes=Write-UiSnapshot 'desktop-initial'
    $receipt.DesktopProcesses=@(Get-Process -ErrorAction SilentlyContinue | Where-Object {$_.ProcessName -match 'cTrader|Spotware'} |
        Select-Object Id,ProcessName,SessionId,MainWindowTitle,MainWindowHandle)
    $names=@($nodes | Where-Object {-not $_.Offscreen} | ForEach-Object {$_.Name})
    if($names -match '(?i)cTrader ID|Log in|Sign in|Email or cTrader') {
        $receipt.Result='OBSERVED_AUTHENTICATION_SURFACE_GUI_COMPILER_NOT_REACHED'
    } else {
        if(Invoke-Observed 'Algo') { Start-Sleep -Seconds 5; $nodes=Write-UiSnapshot 'desktop-algo' }
        if(Invoke-Observed 'MxmGuiNet8Probe') {
            Start-Sleep -Seconds 3; $nodes=Write-UiSnapshot 'desktop-selected-project'
            if(Invoke-Observed 'Build') {
                $receipt.GuiBuildInvoked=$true
                Start-Sleep -Seconds 30
                $nodes=Write-UiSnapshot 'desktop-after-build'
                $receipt.Result='GUI_BUILD_INVOKED_INSPECT_LOGS_AND_ARTIFACTS'
            } else { $receipt.Result='GUI_PROJECT_OBSERVED_BUILD_CONTROL_NOT_AVAILABLE' }
        } else { $receipt.Result='GUI_PROJECT_OR_ACCESSIBLE_DESKTOP_NOT_REACHED' }
    }
    # The existence of a DLL, csproj label or metadata does not certify net10.
    # Conserve actual generated files only if an observed Build was invoked.
    $receipt.GeneratedFiles=@()
    if($receipt.GuiBuildInvoked) {
        $generated=@(Get-ChildItem $project -Recurse -File | Where-Object {$_.Extension -in @('.algo','.dll','.json')})
        $receipt.GeneratedFiles=@($generated | ForEach-Object {[ordered]@{File=$_.FullName;Bytes=$_.Length;Sha256=(Get-FileHash $_.FullName -Algorithm SHA256).Hash}})
        foreach($file in $generated) { Copy-Item $file.FullName (Join-Path $out ($file.Name+'-'+(Get-FileHash $file.FullName -Algorithm SHA256).Hash.Substring(0,12)+$file.Extension)) }
    }
} catch {
    $receipt.Result='GUI_PROBE_ENVIRONMENT_OR_INSTALLATION_ERROR'
    $receipt.Error=$_.Exception.Message
    $_ | Out-String | Set-Content (Join-Path $out 'error.txt')
} finally { Save-Receipt }
Write-Output ($receipt | ConvertTo-Json -Depth 10)
