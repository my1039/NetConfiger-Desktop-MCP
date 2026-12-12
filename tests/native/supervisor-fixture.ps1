$ErrorActionPreference='Stop'
$r=Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$dir=Join-Path $env:TEMP ('netconfiger-supervisor-fixture-'+[guid]::NewGuid().ToString('N'))
$managed=Join-Path $dir 'managed-runtime'
$state=Join-Path $managed 'test-state'
New-Item -ItemType Directory -Force $state|Out-Null
$csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$hostPath=Join-Path $managed 'SupervisorHost.exe'
$mockPath=Join-Path $dir 'tunnel-client-runtime.exe'
& $csc /nologo /define:TEST_FIXTURE /target:winexe /reference:System.Security.dll /out:$hostPath (Join-Path $r 'managed-runtime\SupervisorHost.cs')
if($LASTEXITCODE -ne 0){throw 'Fixture host compile failed'}
& $csc /nologo /target:exe /out:$mockPath (Join-Path $PSScriptRoot 'MockTunnel.cs')
if($LASTEXITCODE -ne 0){throw 'Mock compile failed'}
# No actual tunnel runtime, credential, production port or mutex is used.
Copy-Item $mockPath (Join-Path $managed 'NetConfiger.Mcp.exe')
Add-Type -AssemblyName System.Security
$cfg=Join-Path $state 'tunnel-settings.txt'
$status=Join-Path $managed 'supervisor-state.txt'
function WaitPhase($phase,$code=''){
 $end=(Get-Date).AddSeconds(20)
 while((Get-Date) -lt $end){
  if(Test-Path $status){try{$a=Get-Content $status;if($a.Count -eq 6 -and $a[0] -eq $phase -and (!$code -or $a[1] -eq $code)){return ,$a}}catch{}}
  Start-Sleep -Milliseconds 100
 }
 if(Test-Path $status){Get-Content $status|Write-Host};if(Test-Path (Join-Path $managed 'supervisor.log')){Get-Content (Join-Path $managed 'supervisor.log')|Write-Host};throw ('State not observed: '+$phase+' '+$code)
}
function WaitGone([int]$procId){
 $end=(Get-Date).AddSeconds(10)
 while((Get-Date) -lt $end){if(!(Get-Process -Id $procId -ErrorAction SilentlyContinue)){return};Start-Sleep -Milliseconds 100}
 throw "Process survived: $procId"
}
function StartFixture {
 if(Test-Path $status){Remove-Item $status -Force}
 Start-Process $hostPath -PassThru
}
$h=$null
$fixtureTask="NetConfiger-Fixture-"+[Guid]::NewGuid().ToString("N")
$fixturePids=New-Object 'System.Collections.Generic.List[int]'
try{
 $h=StartFixture;$fixturePids.Add($h.Id)
 $a=WaitPhase 'failed' 'CREDENTIAL_MISSING'
 WaitGone $h.Id
 'PASS missing credential diagnosis'
 $raw=[Text.Encoding]::Unicode.GetBytes('fixture-only')
 $enc=[Security.Cryptography.ProtectedData]::Protect($raw,$null,[Security.Cryptography.DataProtectionScope]::CurrentUser)
 [IO.File]::WriteAllLines($cfg,@('tunnel_fixture',[BitConverter]::ToString($enc).Replace('-','')))
 $listener=New-Object Net.Sockets.TcpListener([Net.IPAddress]::Loopback,28789)
 $listener.Start()
 try{$h=StartFixture;$fixturePids.Add($h.Id);$a=WaitPhase 'failed' 'PORT_OCCUPIED';WaitGone $h.Id;'PASS port conflict diagnosis'}finally{$listener.Stop()}
 [IO.File]::WriteAllText((Join-Path $managed 'tunnel-proxy.txt'),'invalid')
 $h=StartFixture;$fixturePids.Add($h.Id);$a=WaitPhase 'failed' 'PROXY_INVALID';WaitGone $h.Id;'PASS invalid proxy diagnosis'
 Remove-Item (Join-Path $managed 'tunnel-proxy.txt')
 $h=StartFixture;$fixturePids.Add($h.Id);$a=WaitPhase 'running' 'LOCAL_READY';$tunnel=[int]$a[4];$child=[int](Get-Content (Join-Path $dir 'fixture-child.pid'));$fixturePids.Add($tunnel);$fixturePids.Add($child)
 'PASS startup and health'
 $dup=Start-Process $hostPath -PassThru;$fixturePids.Add($dup.Id);WaitGone $dup.Id
 if(!(Get-Process -Id $h.Id -ErrorAction SilentlyContinue)){throw 'Duplicate displaced owner'}
 'PASS duplicate blocked'
 $e=[Threading.EventWaitHandle]::OpenExisting('Local\NetConfiger-Supervisor-Fixture-Stop-v2')
 try{[void]$e.Set()}finally{$e.Dispose()}
 $a=WaitPhase 'stopped' 'USER_STOP';WaitGone $h.Id;WaitGone $tunnel;WaitGone $child
 'PASS graceful stop kills entire process tree'
 $h=StartFixture;$fixturePids.Add($h.Id);$a=WaitPhase 'running' 'LOCAL_READY';$tunnel=[int]$a[4];$child=[int](Get-Content (Join-Path $dir 'fixture-child.pid'));$fixturePids.Add($tunnel);$fixturePids.Add($child)
 Stop-Process -Id $h.Id -Force
 WaitGone $h.Id;WaitGone $tunnel;WaitGone $child
 'PASS abrupt host termination kills descendants'
 $h=StartFixture;$fixturePids.Add($h.Id);$a=WaitPhase 'running' 'LOCAL_READY';$tunnel=[int]$a[4];$child=[int](Get-Content (Join-Path $dir 'fixture-child.pid'));$fixturePids.Add($tunnel);$fixturePids.Add($child)
 Stop-Process -Id $tunnel -Force
 $a=WaitPhase 'retrying'
 WaitGone $child
 $a=WaitPhase 'running' 'LOCAL_READY';$newTunnel=[int]$a[4];$newChild=[int](Get-Content (Join-Path $dir 'fixture-child.pid'));$fixturePids.Add($newTunnel);$fixturePids.Add($newChild)
 if($newTunnel -eq $tunnel){throw 'Runtime not replaced'}
 'PASS runtime crash recovery'
 $e=[Threading.EventWaitHandle]::OpenExisting('Local\NetConfiger-Supervisor-Fixture-Stop-v2');try{[void]$e.Set()}finally{$e.Dispose()}
 WaitGone $h.Id;WaitGone $newTunnel;WaitGone $newChild
 # Exercise Task Scheduler COM under a disposable task.
 $service=New-Object -ComObject 'Schedule.Service';$service.Connect();$folder=$service.GetFolder('\')
 $def=$service.NewTask(0);$user=[Security.Principal.WindowsIdentity]::GetCurrent().Name
 $def.Principal.UserId=$user;$def.Principal.LogonType=3;$def.Principal.RunLevel=0
 $def.Settings.Enabled=$true;$def.Settings.MultipleInstances=2;$def.Settings.ExecutionTimeLimit='PT0S';$def.Settings.DisallowStartIfOnBatteries=$false;$def.Settings.StopIfGoingOnBatteries=$false
 $tr=$def.Triggers.Create(9);$tr.UserId=$user;$tr.Enabled=$false
 $act=$def.Actions.Create(0);$act.Path=$hostPath;$act.WorkingDirectory=$dir
 $task=$folder.RegisterTaskDefinition($fixtureTask,$def,6,$user,$null,3,$null)
 $def=$task.Definition;$def.Triggers.Item(1).Enabled=$true
 $task=$folder.RegisterTaskDefinition($fixtureTask,$def,6,$def.Principal.UserId,$null,3,$null)
 if(!$task.Definition.Triggers.Item(1).Enabled){throw 'COM enable auto failed'}
 $def=$task.Definition;$def.Triggers.Item(1).Enabled=$false
 $task=$folder.RegisterTaskDefinition($fixtureTask,$def,6,$def.Principal.UserId,$null,3,$null)
 if($task.Definition.Triggers.Item(1).Enabled){throw 'COM disable auto failed'}
 Remove-Item $status -Force
 $null=$task.Run($null)
 $a=WaitPhase 'running' 'LOCAL_READY';$hostPid=[int]$a[2];$tunnel=[int]$a[4];$child=[int](Get-Content (Join-Path $dir 'fixture-child.pid'));$fixturePids.Add($hostPid);$fixturePids.Add($tunnel);$fixturePids.Add($child)
 if([int]$folder.GetTask($fixtureTask).State -ne 4){throw 'Task state not running'}
 'PASS Windows scheduled task starts and owns C# host'
 $folder.GetTask($fixtureTask).Stop(0)
 WaitGone $hostPid;WaitGone $tunnel;WaitGone $child
 'PASS scheduled task force-stop clears whole tree'
 $folder.DeleteTask($fixtureTask,0)
 'SUPERVISOR_FIXTURE_PASS'
}finally{
 foreach($n in $fixturePids){$p=Get-Process -Id $n -ErrorAction SilentlyContinue;if($p){try{if($p.Path -and $p.Path.StartsWith($dir+'\',[StringComparison]::OrdinalIgnoreCase)){Stop-Process -Id $n -Force -ErrorAction SilentlyContinue}}catch{}}}
 if(Test-Path $dir){Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue}
}
