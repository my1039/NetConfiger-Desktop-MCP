$ErrorActionPreference='Stop'
$repo=Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$dir=Join-Path $env:TEMP ('netconfiger-gui-fixture-'+[guid]::NewGuid().ToString('N'))
$managed=Join-Path $dir 'managed-runtime'
$state=Join-Path $managed 'test-state'
$name='NetConfiger-GUI-Fixture-v2'
if(Get-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue){throw 'GUI fixture task already exists'}
New-Item -ItemType Directory -Force $state|Out-Null
$csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$hostPath=Join-Path $managed 'SupervisorHost.exe'
$mock=Join-Path $dir 'tunnel-client-runtime.exe'
$gui=Join-Path $dir 'GuiFixture.dll'
$registered=$false
$folder=$null
try{
 & $csc /nologo /define:TEST_FIXTURE /target:winexe /reference:System.Security.dll /out:$hostPath (Join-Path $repo 'managed-runtime\SupervisorHost.cs')
 if($LASTEXITCODE -ne 0){throw 'Fixture supervisor compilation failed'}
 & $csc /nologo /target:exe /out:$mock (Join-Path $PSScriptRoot 'MockTunnel.cs')
 if($LASTEXITCODE -ne 0){throw 'Mock tunnel compilation failed'}
 Copy-Item $mock (Join-Path $managed 'NetConfiger.Mcp.exe')
 & $csc /nologo /define:GUI_FIXTURE /target:library /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Security.dll /reference:Microsoft.CSharp.dll /out:$gui (Join-Path $repo 'managed-runtime\DesktopMcpManager.cs')
 if($LASTEXITCODE -ne 0){throw 'GUI compilation failed'}
 $user=[Security.Principal.WindowsIdentity]::GetCurrent().Name
 $a=New-ScheduledTaskAction -Execute $hostPath -WorkingDirectory $dir
 $pr=New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
 $tr=New-ScheduledTaskTrigger -AtLogOn -User $user;$tr.Enabled=$false
 $settings=New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
 Register-ScheduledTask -TaskName $name -Action $a -Principal $pr -Trigger $tr -Settings $settings|Out-Null
 $registered=$true
 $type=[Reflection.Assembly]::LoadFile($gui).GetType('DesktopMcpManager')
 $obj=[Runtime.Serialization.FormatterServices]::GetUninitializedObject($type)
 $flags=[Reflection.BindingFlags]'Instance,NonPublic'
 $type.GetField('root',$flags).SetValue($obj,$dir+'\')
 function CallGui([string]$method,[object[]]$parameters=@()){
  try{for($i=0;$i -lt $parameters.Count;$i++){if($null -ne $parameters[$i]){$parameters[$i]=$parameters[$i].PSObject.BaseObject}};return $type.GetMethod($method,$flags).Invoke($obj,$parameters)}
  catch{if($_.Exception.InnerException){throw $_.Exception.InnerException};throw}
 }
 function Check([bool]$ok,[string]$label){if(!$ok){throw $label};"PASS $label"}
 Check ((CallGui 'Query') -eq 'Ready|True|0|True') 'GUI task identity and initial state'
 try{CallGui 'StartNative';throw 'Expected missing configuration rejection'}catch{if($_.Exception.Message -notmatch 'Tunnel|隧道'){throw};'PASS missing credential rejection'}
 Add-Type -AssemblyName System.Security
 $enc=[Security.Cryptography.ProtectedData]::Protect([Text.Encoding]::Unicode.GetBytes('fixture-only'),$null,[Security.Cryptography.DataProtectionScope]::CurrentUser)
 [IO.File]::WriteAllLines((Join-Path $state 'tunnel-settings.txt'),@('tunnel_fixture',[BitConverter]::ToString($enc).Replace('-','')))
 CallGui 'StartNative'
 $snapshot=[string[]](CallGui 'HostSnapshot')
 Check ($snapshot[0] -eq 'running' -and (CallGui 'HostAlive' ([object[]]@(,$snapshot)))) 'GUI startup waits for real local health'
 $pid1=[int]$snapshot[4]
 CallGui 'SetAuto' @($true)
 Check ((CallGui 'Query') -eq 'Running|True|1|True') 'GUI enables logon startup and verifies readback'
 Check ((Get-Process -Id $pid1 -ErrorAction SilentlyContinue) -ne $null) 'auto setting preserves active runtime'
 CallGui 'SetAuto' @($false)
 Check ((CallGui 'Query') -eq 'Running|True|0|True') 'GUI disables logon startup and verifies readback'
 $proxy=Join-Path $managed 'tunnel-proxy.txt'
 CallGui 'SaveProxy' @($proxy,'http://127.0.0.1:12345/')
 Check ((Get-Content $proxy -Raw) -eq 'http://127.0.0.1:12345/') 'proxy atomic save and readback'
 Check (CallGui 'HasPendingConfiguration' ([object[]]@(,$snapshot))) 'configuration pending restart'
 CallGui 'SaveProxy' @($proxy,'')
 CallGui 'StopNative'
 Check ((CallGui 'Query') -eq 'Ready|True|0|True') 'GUI stop confirms actual task stopped'
 Check (!(Get-Process -Id $pid1 -ErrorAction SilentlyContinue)) 'GUI stop terminates runtime'
 CallGui 'StartNative'
 $new=[string[]](CallGui 'HostSnapshot')
 Check ($new[0] -eq 'running' -and [int]$new[4] -ne $pid1) 'GUI reconnect starts new runtime'
 Check (!(CallGui 'HasPendingConfiguration' ([object[]]@(,$new)))) 'saved configuration effective after restart'
 CallGui 'StopNative'
 [IO.File]::WriteAllText($proxy,'invalid')
 try{CallGui 'StartNative';throw 'Expected invalid proxy rejection'}catch{if($_.Exception.Message -notmatch '代理'){throw};'PASS GUI propagates startup failure'}
 $type.GetField('root',$flags).SetValue($obj,(Join-Path $dir 'wrong')+'\')
 Check ((CallGui 'Query') -match '\|False$') 'GUI identifies mismatched installation'
 try{CallGui 'StopNative';throw 'Expected identity rejection'}catch{if($_.Exception.Message -notmatch '不一致'){throw};'PASS GUI refuses to control foreign installation'}
 # Exercise the actual WinForms click event during an in-flight periodic refresh.
 Add-Type -AssemblyName System.Windows.Forms,System.Drawing
 [IO.File]::WriteAllText($proxy,'')
 $obj=[Activator]::CreateInstance($type,$true)
 $type.GetField('root',$flags).SetValue($obj,$dir+'\')
 try{
  $type.GetField('refreshing',$flags).SetValue($obj,$true)
  $button=$type.GetField('start',$flags).GetValue($obj)
  $button.GetType().GetMethod('OnClick',$flags).Invoke($button,@([EventArgs]::Empty))|Out-Null
  Check ([bool]$type.GetField('busy',$flags).GetValue($obj)) 'button click retained while periodic refresh is active'
  $type.GetField('refreshing',$flags).SetValue($obj,$false)
  $deadline=(Get-Date).AddSeconds(25)
  do{
   [Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 50
   $action=[string]$type.GetField('lastAction',$flags).GetValue($obj)
  }while(!$action -and (Get-Date) -lt $deadline)
  Check ($action -match '成功') 'actual start button reports success after health confirmation'
  Check ((CallGui 'Query') -eq 'Running|True|0|True') 'button click changed real task state'
  $button=$type.GetField('restart',$flags).GetValue($obj)
  $previous=[string[]](CallGui 'HostSnapshot')
  $type.GetField('lastAction',$flags).SetValue($obj,'')
  $button.GetType().GetMethod('OnClick',$flags).Invoke($button,@([EventArgs]::Empty))|Out-Null
  $deadline=(Get-Date).AddSeconds(25)
  do{[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 50;$action=[string]$type.GetField('lastAction',$flags).GetValue($obj)}while(!$action -and (Get-Date) -lt $deadline)
  $current=[string[]](CallGui 'HostSnapshot')
  Check ($action -match '成功' -and $current[0] -eq 'running' -and $current[4] -ne $previous[4]) 'actual restart button replaces runtime and confirms health'
  CallGui 'StopNative'
 }finally{
  $tray=$type.GetField('tray',$flags).GetValue($obj);if($tray){$tray.Dispose()}
  $obj.Dispose()
 }
 'GUI_CONTROL_FIXTURE_PASS'
}finally{
 if($registered){Stop-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue;Unregister-ScheduledTask -TaskName $name -Confirm:$false -ErrorAction SilentlyContinue}
 Start-Sleep -Milliseconds 300
 Get-Process SupervisorHost,tunnel-client-runtime,NetConfiger.Mcp -ErrorAction SilentlyContinue|Where-Object {$_.Path -and $_.Path.StartsWith($dir+'\',[StringComparison]::OrdinalIgnoreCase)}|Stop-Process -Force -ErrorAction SilentlyContinue
 Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
}