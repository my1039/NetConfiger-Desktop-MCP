$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$exe=Join-Path $root 'tunnel-client-runtime.exe'
$engine=Join-Path $PSScriptRoot 'NetConfiger.Mcp.exe'
$log=Join-Path $PSScriptRoot 'supervisor.log'
function Note([string]$m){ Add-Content -LiteralPath $log -Value ((Get-Date -Format o)+' '+$m) }
Set-Location -LiteralPath $root
$delay=5
$globalMtx=New-Object System.Threading.Mutex($false,'Global\OpenAI-Local-Desktop-MCP-Supervisor-v2')
$globalOwned=$false
try{$globalOwned=$globalMtx.WaitOne(0)}catch [System.Threading.AbandonedMutexException]{$globalOwned=$true}
if(-not $globalOwned){$globalMtx.Dispose();exit 0}
# 单实例：防止多个 supervisor 并存（每次重启/登录各开一个，互相等待锁死）
$mtx=New-Object System.Threading.Mutex($false,'Local\OpenAI-Local-Desktop-MCP-Supervisor')
$owned=$false
try{ $owned=$mtx.WaitOne(0) }catch [System.Threading.AbandonedMutexException]{ $owned=$true }
if(-not $owned){ exit 0 }
# 清理历史遗留：其它 supervisor 实例（旧版无锁）+ 孤儿 tunnel + 残留 bridge（PowerShell 被杀不级联子进程，会留孤儿）
try{
 Get-Process -Name 'tunnel-client-runtime' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force -ErrorAction SilentlyContinue
 Start-Sleep -Milliseconds 1200
 Note 'Cleaned up stale supervisor/tunnel/bridge processes'
}catch{}
while($true){
 $bridge=$null
 try{
  $listener=Get-NetTCPConnection -LocalPort 18789 -State Listen -ErrorAction SilentlyContinue
  if($listener){throw 'Health port occupied'}
  $cfg=Get-Content -LiteralPath (Join-Path $env:LOCALAPPDATA 'OpenAI-Local-Desktop-MCP\tunnel-settings.txt')
  if($cfg.Count -ne 2 -or $cfg[0] -notmatch '^tunnel_[A-Za-z0-9_-]+$'){throw 'Invalid tunnel settings'}
  $secret=ConvertTo-SecureString $cfg[1]
  $ptr=[Runtime.InteropServices.Marshal]::SecureStringToBSTR($secret)
  try{$env:CONTROL_PLANE_API_KEY=[Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr)}finally{[Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr)}
  $env:CONTROL_PLANE_TUNNEL_ID=$cfg[0]
  if(-not (Test-Path -LiteralPath $engine)){throw 'Native MCP engine missing'}
  $env:MCP_COMMAND='"' + $engine + '"'
  $proxyFile=Join-Path $PSScriptRoot 'tunnel-proxy.txt'
  Remove-Item Env:TUNNEL_CLIENT_HTTP_PROXY -ErrorAction SilentlyContinue
  if(Test-Path -LiteralPath $proxyFile){
   $proxy=(Get-Content -LiteralPath $proxyFile -Raw).Trim()
   if($proxy){
    $u=$null
    if(![Uri]::TryCreate($proxy,[UriKind]::Absolute,[ref]$u) -or !$u.Host){throw 'Invalid proxy configuration'}
    if($u.Scheme -eq 'socks5' -or $u.Scheme -eq 'socks5h'){
     # Native authenticated loopback CONNECT bridge.
     $token=[Guid]::NewGuid().ToString('N')
     $psi=New-Object System.Diagnostics.ProcessStartInfo
     $psi.FileName=$engine
     $psi.Arguments='--socks-bridge'
     $psi.UseShellExecute=$false
     $psi.CreateNoWindow=$true
     $psi.RedirectStandardInput=$true
     $psi.RedirectStandardOutput=$true
     $psi.RedirectStandardError=$true
     $psi.EnvironmentVariables['LOCAL_MCP_SOCKS_URL']=$u.AbsoluteUri
     $psi.EnvironmentVariables['LOCAL_MCP_BRIDGE_TOKEN']=$token
     foreach($key in @('CONTROL_PLANE_API_KEY','CONTROL_PLANE_TUNNEL_ID','OPENAI_API_KEY','TUNNEL_CLIENT_HTTP_PROXY','CONTROL_PLANE_HTTP_PROXY')){ $psi.EnvironmentVariables.Remove($key) }
     $bridge=[System.Diagnostics.Process]::Start($psi)
     $readTask=$bridge.StandardOutput.ReadLineAsync()
     if(-not $readTask.Wait(10000)){throw 'SOCKS bridge start timeout'}
     $bridgeOut=$readTask.Result
     if($bridgeOut -notmatch '^READY (\d+)$'){throw ('SOCKS bridge failed: ' + $bridgeOut)}
     $bridgePort=[int]$Matches[1]
     $env:TUNNEL_CLIENT_HTTP_PROXY='http://localmcp:' + $token + '@127.0.0.1:' + $bridgePort
     Note ('SOCKS5 proxy bridged to 127.0.0.1:' + $bridgePort)
    } elseif($u.Scheme -eq 'http' -or $u.Scheme -eq 'https'){
     if($u.UserInfo -or $u.AbsolutePath -ne '/' -or $u.Query -or $u.Fragment){throw 'Invalid explicit proxy configuration'}
     $env:TUNNEL_CLIENT_HTTP_PROXY=$u.AbsoluteUri
    } else {
     throw ('Unsupported proxy scheme: ' + $u.Scheme + ' (use http/https/socks5)')
    }
   }
  }
  $env:HEALTH_LISTEN_ADDR='127.0.0.1:18789'
  $env:MCP_STDIO_FAILURE_POLICY='restart'
  $env:LOG_LEVEL='info'
  $env:LOG_FILE=Join-Path $PSScriptRoot 'tunnel.log'
  if((Test-Path $env:LOG_FILE) -and (Get-Item $env:LOG_FILE).Length -gt 10MB){Move-Item -LiteralPath $env:LOG_FILE -Destination ($env:LOG_FILE+'.previous') -Force}
  Note 'Launching managed tunnel'
  $started=Get-Date
  try{& $exe run; $code=$LASTEXITCODE}finally{Remove-Item Env:CONTROL_PLANE_API_KEY -ErrorAction SilentlyContinue}
  Note "Tunnel exited code=$code"
  if(((Get-Date)-$started).TotalSeconds -gt 120){$delay=5}
 }catch{Remove-Item Env:CONTROL_PLANE_API_KEY -ErrorAction SilentlyContinue; Note ('Supervisor error: '+$_.Exception.GetType().Name)}
 finally{ if($bridge){try{$bridge.StandardInput.Close();if(!$bridge.WaitForExit(1500)){$bridge.Kill()}}catch{};try{$bridge.Dispose()}catch{}}; $bridge=$null }
 Start-Sleep -Seconds $delay
 $delay=[Math]::Min(60,$delay*2)
}

