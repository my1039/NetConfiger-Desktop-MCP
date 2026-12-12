param([Parameter(Mandatory=$true)][string]$NewRoot)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$name='OpenAI-Local-Desktop-MCP'
$task=Get-ScheduledTask -TaskName $name
$oldHost=([string]($task.Actions|Select-Object -First 1).Execute).Trim('"')
$oldRoot=Split-Path (Split-Path $oldHost -Parent) -Parent
$NewRoot=[IO.Path]::GetFullPath($NewRoot)
$newHost=Join-Path $NewRoot 'managed-runtime\SupervisorHost.exe'
$newGui=Join-Path $NewRoot 'NetConfiger-Desktop-MCP.exe'
if($oldRoot -ieq $NewRoot){throw 'Already migrated.'}
if(!(Test-Path -LiteralPath $oldHost) -or !(Test-Path -LiteralPath (Join-Path $oldRoot 'managed-runtime\supervisor.ps1'))){throw 'Legacy installation not identified.'}
foreach($file in @($newHost,$newGui,(Join-Path $NewRoot 'managed-runtime\NetConfiger.Mcp.exe'),(Join-Path $NewRoot 'tunnel-client-runtime.exe'))){if(!(Test-Path -LiteralPath $file)){throw 'New package incomplete.'}}
$confirm=[Windows.Forms.MessageBox]::Show("将断开当前 MCP 连接，关闭旧版后台及其正在执行的本地任务，并切换到独立 C# 版本。旧目录、凭据和代理配置保留；本地启动失败时自动尝试恢复旧版。请先结束正在运行的开发任务。是否继续？","NetConfiger C# 版本迁移",[Windows.Forms.MessageBoxButtons]::YesNo,[Windows.Forms.MessageBoxIcon]::Warning)
if($confirm -ne [Windows.Forms.DialogResult]::Yes){exit 0}
$stateDir=Join-Path $env:LOCALAPPDATA 'OpenAI-Local-Desktop-MCP'
$cfg=Join-Path $stateDir 'tunnel-settings.txt'
if(!(Test-Path $cfg)){throw 'Connection configuration missing.'}
$backup=Join-Path $stateDir ('migration-backup-'+(Get-Date -Format yyyyMMdd-HHmmss))
New-Item -ItemType Directory $backup|Out-Null
$xml=Export-ScheduledTask -TaskName $name
[IO.File]::WriteAllText((Join-Path $backup 'legacy-task.xml'),$xml,[Text.Encoding]::Unicode)
$log=Join-Path $backup 'migration.log'
function Note($m){Add-Content -LiteralPath $log -Value ((Get-Date -Format o)+' '+$m)}
$oldRuntime=Join-Path $oldRoot 'tunnel-client-runtime.exe'
$legacyScript=Join-Path $oldRoot 'managed-runtime\supervisor.ps1'
$bridge=Join-Path $oldRoot 'managed-runtime\socks-bridge.mjs'
$guard=Join-Path $oldRoot 'managed-runtime\mcp-guard.mjs'
$legacyPattern='(?i)(?:^|\s)-File\s+(?:"'+[regex]::Escape($legacyScript)+'"|'+[regex]::Escape($legacyScript)+')(?:\s|$)'
$currentUser=[Security.Principal.WindowsIdentity]::GetCurrent().Name
function FindLegacyRoots($all){
 @($all|Where-Object{
  ($_.ExecutablePath -ieq $oldHost) -or ($_.ExecutablePath -ieq $oldRuntime) -or
  ($_.Name -ieq 'powershell.exe' -and $_.CommandLine -match $legacyPattern) -or
  ($_.Name -ieq 'node.exe' -and ($_.CommandLine -like "*$bridge*" -or $_.CommandLine -like "*$guard*" -or $_.CommandLine -like ("*"+$oldRoot.Replace('\','/')+"/managed-runtime/mcp-guard.mjs*")))
 })
}
function StopVerifiedLegacy {
 $all=@(Get-CimInstance Win32_Process)
 $roots=@(FindLegacyRoots $all)
 $found=@{}
 foreach($p in $roots){
  $owner=Invoke-CimMethod -InputObject $p -MethodName GetOwner
  if($owner.ReturnValue -ne 0 -or ("$($owner.Domain)\$($owner.User)" -ine $currentUser)){throw 'Legacy process owner cannot be verified.'}
  $found[[int]$p.ProcessId]=$p
 }
 do{
  $before=$found.Count
  foreach($p in $all){$parent=[int]$p.ParentProcessId;if($found.ContainsKey($parent) -and $p.CreationDate -ge $found[$parent].CreationDate){$found[[int]$p.ProcessId]=$p}}
 }while($found.Count -gt $before)
 # Never terminate the migration launcher or any of its ancestors.
 $ancestor=$PID
 while($ancestor -gt 0){if($found.ContainsKey([int]$ancestor)){throw 'Run migration directly from the Windows desktop, not through the active tunnel.'};$parent=$all|Where-Object ProcessId -eq $ancestor|Select-Object -First 1;if(!$parent){break};$ancestor=[int]$parent.ParentProcessId}
 $ordered=@($roots)+@($found.Values|Where-Object{$_.ProcessId -notin $roots.ProcessId})
 foreach($p in $ordered){
  $fresh=Get-CimInstance Win32_Process -Filter ("ProcessId="+$p.ProcessId) -ErrorAction SilentlyContinue
  if($fresh -and $fresh.CreationDate -eq $p.CreationDate -and $fresh.ExecutablePath -eq $p.ExecutablePath){
   Stop-Process -Id $p.ProcessId -Force -ErrorAction Stop
  }
 }
}
function WaitFree {
 $end=(Get-Date).AddSeconds(15)
 while((Get-Date) -lt $end){
  $occupied=Get-NetTCPConnection -LocalPort 18789 -State Listen -ErrorAction SilentlyContinue
  $mutex=$false
  foreach($n in @('Global\OpenAI-Local-Desktop-MCP-Supervisor-v2','Local\OpenAI-Local-Desktop-MCP-Supervisor')){
   try{$m=[Threading.Mutex]::OpenExisting($n);$m.Dispose();$mutex=$true}catch [Threading.WaitHandleCannotBeOpenedException]{}
  }
  if(!$occupied -and !$mutex){return}
  Start-Sleep -Milliseconds 400
 }
 throw 'Previous tunnel or port still occupied; refusing a second connection.'
}
$wasAuto=[bool](@($task.Triggers|Where-Object {$_.CimClass.CimClassName -eq 'MSFT_TaskLogonTrigger' -and $_.Enabled}).Count)
$wasActive=($task.State -eq 'Running' -or @(FindLegacyRoots @(Get-CimInstance Win32_Process)).Count -gt 0)
$oldGui=@((Join-Path $oldRoot 'LocalDesktopMCP.exe'),(Join-Path $oldRoot 'NetConfiger-Desktop-MCP.exe'))
$changed=$false
try{
 # Preflight the owner and ancestry before disabling anything.
 $all=@(Get-CimInstance Win32_Process)
 $ancestor=$PID
 $rootIds=@((FindLegacyRoots $all)|ForEach-Object{[int]$_.ProcessId})
 while($ancestor -gt 0){if($ancestor -in $rootIds){throw 'Migration must be launched locally from Explorer.'};$parent=$all|Where-Object ProcessId -eq $ancestor|Select-Object -First 1;if(!$parent){break};$ancestor=[int]$parent.ParentProcessId}
 $proxy=Join-Path $oldRoot 'managed-runtime\tunnel-proxy.txt'
 if(Test-Path $proxy){Copy-Item -LiteralPath $proxy -Destination (Join-Path $NewRoot 'managed-runtime\tunnel-proxy.txt') -Force}
 Note 'PREPARED'
 $changed=$true
 Disable-ScheduledTask -TaskName $name|Out-Null
 if((Get-ScheduledTask -TaskName $name).State -eq 'Running'){Stop-ScheduledTask -TaskName $name}
 foreach($p in @(Get-Process -Name 'LocalDesktopMCP','NetConfiger-Desktop-MCP' -ErrorAction SilentlyContinue)){
  if($p.Path -in $oldGui){Stop-Process -Id $p.Id -Force}
 }
 StopVerifiedLegacy
 WaitFree
 Note 'LEGACY_STOPPED'
 $action=New-ScheduledTaskAction -Execute $newHost -WorkingDirectory $NewRoot
 $trigger=New-ScheduledTaskTrigger -AtLogOn -User $currentUser;$trigger.Enabled=$wasAuto
 $settings=New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
 Set-ScheduledTask -TaskName $name -Action $action -Trigger @($trigger) -Settings $settings|Out-Null
 Enable-ScheduledTask -TaskName $name|Out-Null
 Start-ScheduledTask -TaskName $name
 $status=Join-Path $NewRoot 'managed-runtime\supervisor-state.txt'
 $deadline=(Get-Date).AddSeconds(65)
 $ready=$false
 while((Get-Date) -lt $deadline){
  if(Test-Path $status){
   $a=@(Get-Content $status -ErrorAction SilentlyContinue)
   if($a.Count -eq 6 -and $a[0] -eq 'failed'){throw ('Native startup failed: '+$a[1])}
   if($a.Count -eq 6 -and $a[0] -eq 'running' -and $a[1] -eq 'LOCAL_READY'){
    $p=Get-Process -Id ([int]$a[2]) -ErrorAction SilentlyContinue
    try{$h=Invoke-RestMethod 'http://127.0.0.1:18789/health' -TimeoutSec 2;if($p -and $p.Path -ieq $newHost -and $h.ready -and $h.live){$ready=$true;break}}catch{}
   }
  }
  Start-Sleep -Milliseconds 500
 }
 if(!$ready){throw 'Native startup not confirmed.'}
 Note 'NATIVE_LOCAL_READY'
 $desktop=[Environment]::GetFolderPath('DesktopDirectory')
 $shell=New-Object -ComObject WScript.Shell
 $shortcut=$shell.CreateShortcut((Join-Path $desktop 'NetConfiger Desktop MCP.lnk'))
 $shortcut.TargetPath=$newGui;$shortcut.WorkingDirectory=$NewRoot;$shortcut.IconLocation=$newGui;$shortcut.Save()
 Start-Process -FilePath $newGui -WorkingDirectory $NewRoot
 [void][Windows.Forms.MessageBox]::Show("C# 新版已启动，本地健康检查通过。请在 ChatGPT 网页重新连接 MCP 并验证工具调用。旧版目录已保留。","NetConfiger 迁移完成")
}catch{
 Note ('MIGRATION_FAILED '+$_.Exception.GetType().Name)
 $rollback=$false
 if($changed){
  try{
   $t=Get-ScheduledTask -TaskName $name
   $exe=([string]($t.Actions|Select-Object -First 1).Execute).Trim('"')
   if($exe -ieq $newHost){Disable-ScheduledTask -TaskName $name|Out-Null;Stop-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue;WaitFree}
   Register-ScheduledTask -TaskName $name -Xml $xml -Force|Out-Null
   if($wasActive){Enable-ScheduledTask -TaskName $name|Out-Null;Start-ScheduledTask -TaskName $name}
   $rollback=$true;Note 'LEGACY_TASK_RESTORED'
  }catch{Note ('ROLLBACK_FAILED '+$_.Exception.GetType().Name)}
 }
 $message=if(!$changed){"迁移未开始，旧版未改动。"}elseif($rollback){"新版启动未确认，已恢复旧版任务配置；请检查旧版连接状态。"}else{"迁移失败且未确认自动回退，请勿重复启动。旧目录和任务备份均保留。"}
 [void][Windows.Forms.MessageBox]::Show($message+" 日志："+$log,"NetConfiger 迁移未完成",[Windows.Forms.MessageBoxButtons]::OK,[Windows.Forms.MessageBoxIcon]::Warning)
 exit 1
}
