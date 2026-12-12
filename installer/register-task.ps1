param([ValidateSet('check','install','uninstall','locate')][string]$Mode,[string]$InstallPath)
$ErrorActionPreference='Stop'
$name='OpenAI-Local-Desktop-MCP'
$t=Get-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue
if($Mode -eq 'locate'){
 if($t){$exe=[string]($t.Actions|Select-Object -First 1).Execute; if($exe){$dir=Split-Path ($exe.Trim('"')) -Parent; if((Split-Path $dir -Leaf) -eq 'managed-runtime'){[Console]::Write((Split-Path $dir -Parent))}}}
 exit 0
}
$hostExe=Join-Path $InstallPath 'managed-runtime\SupervisorHost.exe'
if($t){
 if(!(@($t.Actions|Where-Object {$_.Execute.Trim('"') -ieq $hostExe}).Count)){exit 12}
 if($t.State -eq 'Running'){exit 13}
}
$paths=@((Join-Path $InstallPath 'NetConfiger-Desktop-MCP.exe'),(Join-Path $InstallPath 'LocalDesktopMCP.exe'))
if(@(Get-Process -Name 'NetConfiger-Desktop-MCP','LocalDesktopMCP' -ErrorAction SilentlyContinue|Where-Object{$paths -contains $_.Path}).Count){exit 14}
# A legacy supervisor may survive its scheduled task. Never overwrite an active tree.
try { $m=[Threading.Mutex]::OpenExisting('Global\OpenAI-Local-Desktop-MCP-Supervisor-v2');$m.Dispose();exit 15 }
catch [Threading.WaitHandleCannotBeOpenedException] {}
try { $m=[Threading.Mutex]::OpenExisting('Local\OpenAI-Local-Desktop-MCP-Supervisor');$m.Dispose();exit 15 }
catch [Threading.WaitHandleCannotBeOpenedException] {}
if(Get-NetTCPConnection -LocalPort 18789 -State Listen -ErrorAction SilentlyContinue){exit 15}
if($Mode -eq 'check'){exit 0}
if($Mode -eq 'uninstall'){if($t){Unregister-ScheduledTask -TaskName $name -Confirm:$false};exit 0}
if(!$t){
 $user=[Security.Principal.WindowsIdentity]::GetCurrent().Name
 $action=New-ScheduledTaskAction -Execute $hostExe -WorkingDirectory $InstallPath
 $principal=New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
 $logon=New-ScheduledTaskTrigger -AtLogOn -User $user

 $logon.Enabled=$false

 $settings=New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
 Register-ScheduledTask -TaskName $name -Action $action -Principal $principal -Trigger @($logon) -Settings $settings -Description 'NetConfiger Desktop MCP background connection'|Out-Null
}
else {
 $logon=New-ScheduledTaskTrigger -AtLogOn -User $t.Principal.UserId
 $logon.Enabled=[bool](@($t.Triggers|Where-Object {$_.CimClass.CimClassName -eq 'MSFT_TaskLogonTrigger' -and $_.Enabled}).Count)
 Set-ScheduledTask -TaskName $name -Trigger @($logon) | Out-Null
}
exit 0