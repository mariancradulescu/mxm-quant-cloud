# Credential-free official Windows CLI discovery and OS ACL experiment.
# No cTID, account or real secret is supplied; no cBot is loaded.
param([Parameter(Mandatory=$true)][string]$Out)
$ErrorActionPreference='Stop'
$root=Join-Path $env:RUNNER_TEMP ("mxm-win-cli-"+[guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $root,$Out -Force | Out-Null
$outPath=(Resolve-Path $Out).Path
$r=[ordered]@{Schema='MXM_WINDOWS_CLI_OS_BOUNDARY_V2';Revision=$env:GITHUB_SHA;Run=$env:GITHUB_RUN_ID;RealCredentialsRead=$false;BrokerAuthenticationAttempted=$false;CBotLoaded=$false;Orders=0;CloudActivated=$false;WindowsCLIHelpVerified=$false;WinGetAvailable=$false;WinGetExitCode=$null;WinGetPublisherManifestPinned=$true;SyntheticEnvironmentRemoved=$false;FirewallRuleRemoved=$false;OfficialInstallerHashVerified=$false;OfficialInstallerSignatureVerified=$false;CliBinarySha256=$null;CliBinarySignatureStatus=$null;FirewallRuleApplied=$false;SeparateLocalPrincipal=$false;SamePrincipalCanReadSyntheticFile=$false;OtherPrincipalCanReadControl=$false;OtherPrincipalDeniedSyntheticFile=$false;ParentSyntheticEnvironmentAbsentInChild=$null;OSBoundaryDemonstrated=$false;CTraderCBotCredentialIsolationCertified=$false;Errors=@()}
$user="mxmprobe"+[guid]::NewGuid().ToString("N").Substring(0,8)
$rule="MXM credential-free CLI probe "+[guid]::NewGuid().ToString("N")
$shared=Join-Path $env:PUBLIC ("MXMIsolation-"+[guid]::NewGuid().ToString("N"))
$syntheticSecret=Join-Path $root 'synthetic-only.pwd'
try {
  # Official Spotware package from Microsoft WinGet catalog, exact SHA.
  $installer=Join-Path $root 'ctrader-cli-installer.exe'
  $url='https://getctraderwin.spotware.com/cli/winget/ctrader-cli-5.9.0-win-x64.exe'
  $hash='6DA989ED5C9AB95D05EC84CF8FA2DBD876A3D6943E50DB4E910FBADC96CA8CB3'
  Invoke-WebRequest -Uri $url -OutFile $installer -UseBasicParsing -TimeoutSec 120
  $r.InstallerSha256=(Get-FileHash $installer -Algorithm SHA256).Hash
  if($r.InstallerSha256 -ne $hash){throw 'OFFICIAL_INSTALLER_HASH_MISMATCH'}
  $r.OfficialInstallerHashVerified=$true
  $sig=Get-AuthenticodeSignature $installer
  $r.InstallerSignatureStatus=$sig.Status.ToString()
  $r.InstallerSigner=$sig.SignerCertificate.Subject
  if($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'Spotware'){throw 'OFFICIAL_INSTALLER_SIGNER_NOT_VERIFIED'}
  $r.OfficialInstallerSignatureVerified=$true
  # Use Spotware's recommended package manager; no fallback to unsigned packages.
  $winget=Get-Command winget.exe -ErrorAction SilentlyContinue
  if(-not $winget){throw 'WINGET_NOT_AVAILABLE_ON_RUNNER'}
  $r.WinGetAvailable=$true
  $log=Join-Path $outPath 'winget-install.log'
  $wg=Start-Process -FilePath $winget.Source -ArgumentList @('install','--id','Spotware.cTrader.CLI','--exact','--source','winget','--version','5.9.0','--silent','--accept-package-agreements','--accept-source-agreements','--disable-interactivity','--log',('"'+$log+'"')) -PassThru -NoNewWindow -RedirectStandardOutput (Join-Path $outPath 'winget.stdout.txt') -RedirectStandardError (Join-Path $outPath 'winget.stderr.txt')
  if(-not $wg.WaitForExit(180000)){& taskkill.exe /PID $wg.Id /T /F | Out-Null;throw 'WINGET_TIMEOUT'}
  $r.WinGetExitCode=$wg.ExitCode
  if($wg.ExitCode -ne 0){throw 'WINGET_INSTALL_FAILED'}
  $env:Path=[Environment]::GetEnvironmentVariable('Path','Machine')+';'+[Environment]::GetEnvironmentVariable('Path','User')
  $command=Get-Command ctrader-cli.exe -ErrorAction SilentlyContinue
  if(-not $command){throw 'OFFICIAL_CLI_NOT_ON_REFRESHED_PATH'}
  $exe=$command.Source
  $r.CliBinarySha256=(Get-FileHash $exe -Algorithm SHA256).Hash
  $r.CliBinarySignatureStatus=(Get-AuthenticodeSignature $exe).Status.ToString()
  New-NetFirewallRule -DisplayName $rule -Direction Outbound -Program $exe -Action Block -Profile Any | Out-Null
  $r.FirewallRuleApplied=$true
  foreach($arg in @('--version','--help')){
    $name=$arg.Substring(2)
    $proc=Start-Process -FilePath $exe -ArgumentList $arg -PassThru -NoNewWindow -RedirectStandardOutput (Join-Path $outPath ($name+'.stdout.txt')) -RedirectStandardError (Join-Path $outPath ($name+'.stderr.txt'))
    if(-not $proc.WaitForExit(60000)){Stop-Process -Id $proc.Id -Force;throw 'OFFICIAL_CLI_HELP_TIMEOUT'}
    if($proc.ExitCode -ne 0){throw 'OFFICIAL_CLI_HELP_FAILED'}
  }
  $help=Get-Content (Join-Path $outPath 'help.stdout.txt') -Raw
  $r.CliVersion=(Get-Content (Join-Path $outPath 'version.stdout.txt') -Raw).Trim()
  $r.WindowsCLIHelpVerified=($help -match 'backtest' -and $help -match 'optimize')
  $r.HelpMentionsFullAccess=($help -match 'full-access')
  $r.HelpMentionsPasswordFile=($help -match 'pwd-file')
}catch{
  # No actual account data are present; report bounded diagnostic stage.
  $r.Errors+=('CLI:'+ $_.Exception.Message)
}finally{
  if($r.FirewallRuleApplied){Remove-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue}
  $r.FirewallRuleRemoved=-not [bool](Get-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue)
}
try {
  # A disposable OS principal, NOT a cTrader/broker identity.
  $pw=ConvertTo-SecureString ('MxM!'+[guid]::NewGuid().ToString('N')+'9aZ') -AsPlainText -Force
  $local=New-LocalUser -Name $user -Password $pw -Description 'Temporary credential-free ACL boundary test'
  $usersGroup=Get-LocalGroup -SID 'S-1-5-32-545'
  Add-LocalGroupMember -Group $usersGroup.Name -Member $user
  $r.SeparateLocalPrincipal=$true
  New-Item -ItemType Directory -Path $shared -Force | Out-Null
  $sid=[System.Security.Principal.WindowsIdentity]::GetCurrent().User
  $other=$local.SID
  $system=New-Object System.Security.Principal.SecurityIdentifier('S-1-5-18')
  $marker='MXM-SYNTHETIC-NOT-A-BROKER-CREDENTIAL'
  Set-Content -LiteralPath $syntheticSecret -Value $marker -NoNewline
  # Explicit ACL; no inherited access for the second principal.
  $acl=Get-Acl -LiteralPath $syntheticSecret
  $acl.SetAccessRuleProtection($true,$false)
  foreach($id in @($sid,$system)){
    $acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($id,'FullControl','Allow')))
  }
  Set-Acl -LiteralPath $syntheticSecret -AclObject $acl
  $r.SamePrincipalCanReadSyntheticFile=((Get-Content -LiteralPath $syntheticSecret -Raw) -eq $marker)
  $control=Join-Path $shared 'control.txt'
  Set-Content -LiteralPath $control -Value 'CONTROL' -NoNewline
  $probe=Join-Path $shared 'probe.ps1';$receipt=Join-Path $shared 'receipt.json'
  @'
param($Secret,$Control,$Receipt,$ExpectedSid)
$ErrorActionPreference='Stop'
$result=[ordered]@{CorrectPrincipal=([System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value -eq $ExpectedSid);ControlReadable=$false;SyntheticFileDenied=$false;SyntheticFileRead=$false;ParentEnvironmentAbsent=([string]::IsNullOrEmpty($env:MXM_SYNTHETIC_PARENT_ONLY))}
try{$result.ControlReadable=([System.IO.File]::ReadAllText($Control) -eq 'CONTROL')}catch{}
try{$null=[System.IO.File]::ReadAllText($Secret);$result.SyntheticFileRead=$true}catch [System.UnauthorizedAccessException]{$result.SyntheticFileDenied=$true}catch{$result.SyntheticFileDenied=$false}
$result | ConvertTo-Json | Set-Content -LiteralPath $Receipt
'@ | Set-Content -LiteralPath $probe
  $shareAcl=Get-Acl $shared
  $shareAcl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($other,'Modify','ContainerInherit,ObjectInherit','None','Allow')))
  Set-Acl $shared $shareAcl
  $env:MXM_SYNTHETIC_PARENT_ONLY=$marker
  $cred=New-Object System.Management.Automation.PSCredential((".\"+$user),$pw)
  $argList=@('-NoProfile','-NonInteractive','-ExecutionPolicy','Bypass','-File',('"'+$probe+'"'),('"'+$syntheticSecret+'"'),('"'+$control+'"'),('"'+$receipt+'"'),$other.Value)
  $child=Start-Process -FilePath "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -Credential $cred -UseNewEnvironment -ArgumentList $argList -WorkingDirectory $shared -PassThru
  if(-not $child.WaitForExit(60000)){Stop-Process -Id $child.Id -Force;throw 'OS_PROBE_TIMEOUT'}
  if($child.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $receipt)){throw 'OS_PROBE_NO_RECEIPT'}
  $proof=Get-Content -LiteralPath $receipt -Raw | ConvertFrom-Json
  $r.ChildCorrectPrincipal=$proof.CorrectPrincipal
  $r.OtherPrincipalCanReadControl=$proof.ControlReadable
  $r.OtherPrincipalDeniedSyntheticFile=$proof.SyntheticFileDenied -and -not $proof.SyntheticFileRead
  $r.ParentSyntheticEnvironmentAbsentInChild=$proof.ParentEnvironmentAbsent
  $r.OSBoundaryDemonstrated=$r.SamePrincipalCanReadSyntheticFile -and $r.ChildCorrectPrincipal -and $r.OtherPrincipalCanReadControl -and $r.OtherPrincipalDeniedSyntheticFile -and $r.ParentSyntheticEnvironmentAbsentInChild
}catch{$r.Errors+=('OS:'+ $_.Exception.Message)}
finally{
  Remove-Item Env:MXM_SYNTHETIC_PARENT_ONLY -ErrorAction SilentlyContinue
  if(Get-LocalUser -Name $user -ErrorAction SilentlyContinue){Remove-LocalUser -Name $user -ErrorAction SilentlyContinue}
  Remove-Item -LiteralPath $shared -Recurse -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
  $r.SyntheticEnvironmentRemoved=-not (Test-Path Env:MXM_SYNTHETIC_PARENT_ONLY)
  $r.SyntheticFileRemoved=-not (Test-Path -LiteralPath $syntheticSecret)
  $r.TemporaryPrincipalRemoved=-not [bool](Get-LocalUser -Name $user -ErrorAction SilentlyContinue)
  $r.TemporaryFilesRemoved=-not (Test-Path -LiteralPath $root)
  $r | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $outPath 'receipt.json') -Encoding utf8
}
if(-not ($r.WindowsCLIHelpVerified -and $r.OfficialInstallerHashVerified -and $r.OfficialInstallerSignatureVerified -and $r.OSBoundaryDemonstrated -and $r.ParentSyntheticEnvironmentAbsentInChild -and $r.SyntheticEnvironmentRemoved -and $r.SyntheticFileRemoved -and $r.TemporaryPrincipalRemoved -and $r.TemporaryFilesRemoved -and $r.FirewallRuleRemoved)){exit 1}
