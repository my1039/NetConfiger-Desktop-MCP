param(
 [Parameter(Mandatory=$true)][string]$TunnelRuntime,
 [string]$NodeExe=(Get-Command node.exe -ErrorAction Stop).Source,
 [string]$Nsis=(Get-Command makensis.exe -ErrorAction Stop).Source,
 [switch]$SkipInstaller
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
Set-Location -LiteralPath $root
$build=Join-Path $root 'build'
New-Item -ItemType Directory -Force $build,(Join-Path $root 'dist')|Out-Null
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$icon=Join-Path $root 'assets\netconfiger.ico'
function Compile([string]$name,[string]$src,[string[]]$refs){
 $target=Join-Path $build $name
 $args=@('/nologo','/target:winexe','/optimize+',"/out:$target","/win32icon:$icon")
 $args+= $refs|ForEach-Object{"/reference:$_"}
 $args+= Join-Path $root ('managed-runtime\'+$src)
 & $csc @args
 if($LASTEXITCODE -ne 0){throw ('Compilation failed: '+$name)}
}
Compile 'NetConfiger-Desktop-MCP.exe' 'DesktopMcpManager.cs' @('System.Windows.Forms.dll','System.Drawing.dll','System.Security.dll')
Compile 'ApprovalPrompt.exe' 'ApprovalPrompt.cs' @('System.Windows.Forms.dll','System.Drawing.dll','System.Security.dll')
Compile 'SupervisorHost.exe' 'SupervisorHost.cs' @()
Copy-Item -LiteralPath $TunnelRuntime -Destination (Join-Path $build 'tunnel-client-runtime.exe') -Force
Copy-Item -LiteralPath $NodeExe -Destination (Join-Path $build 'node.exe') -Force
& $NodeExe tests/authorization-policy-test.mjs
if($LASTEXITCODE -ne 0){throw 'Policy tests failed'}
& $NodeExe tests/authorization-guard-test.mjs
if($LASTEXITCODE -ne 0){throw 'Guard tests failed'}
if(!$SkipInstaller){
 if(!(Test-Path 'node_modules\@wonderwhy-er\desktop-commander\dist\index.js')){throw 'Run npm ci first'}
 Push-Location (Join-Path $root 'installer')
 try{& $Nsis /V2 installer.nsi;if($LASTEXITCODE -ne 0){throw 'NSIS build failed'}}finally{Pop-Location}
 Get-FileHash (Join-Path $root 'dist\NetConfiger-Desktop-MCP-Setup-1.0.0-x64.exe') -Algorithm SHA256
}
