param(
 [Parameter(Mandatory=$true)][string]$TunnelRuntime,
 [string]$Nsis='',
 [switch]$SkipInstaller
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
Set-Location -LiteralPath $root
$build=Join-Path $root 'build'
$engineDir=Join-Path $build 'native-engine'
New-Item -ItemType Directory -Force $build,$engineDir,(Join-Path $root 'dist')|Out-Null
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
Compile 'NetConfiger-Desktop-MCP.exe' 'DesktopMcpManager.cs' @('System.Windows.Forms.dll','System.Drawing.dll','System.Security.dll','Microsoft.CSharp.dll')
Compile 'ApprovalPrompt.exe' 'ApprovalPrompt.cs' @('System.Windows.Forms.dll','System.Drawing.dll','System.Security.dll','Microsoft.CSharp.dll')
Compile 'SupervisorHost.exe' 'SupervisorHost.cs' @('System.Security.dll')
Copy-Item -LiteralPath $TunnelRuntime -Destination (Join-Path $build 'tunnel-client-runtime.exe') -Force
& dotnet run --project tests/native/NetConfiger.Mcp.Tests.csproj -c Release
if($LASTEXITCODE -ne 0){throw 'Native engine tests failed'}
& (Join-Path $root 'tests\native\supervisor-fixture.ps1')
& (Join-Path $root 'tests\native\gui-control-fixture.ps1')
& dotnet publish src/NetConfiger.Mcp/NetConfiger.Mcp.csproj -c Release -r win-x64 --self-contained true -p:RuntimeFrameworkVersion=8.0.30 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -p:RestoreLockedMode=true "-p:NuGetLockFilePath=$root\src\NetConfiger.Mcp\packages.win-x64.lock.json" -o $engineDir --nologo
if($LASTEXITCODE -ne 0){throw 'Native engine publish failed'}
$python=(Get-Command python.exe -ErrorAction Stop).Source
& $python tests/native/protocol_and_proxy.py (Join-Path $engineDir 'NetConfiger.Mcp.exe')
if($LASTEXITCODE -ne 0){throw 'Published engine protocol/proxy test failed'}
if(!$SkipInstaller){
 if(!$Nsis){$Nsis=(Get-Command makensis.exe -ErrorAction Stop).Source}
 Push-Location (Join-Path $root 'installer')
 try{& $Nsis /V2 installer.nsi;if($LASTEXITCODE -ne 0){throw 'NSIS build failed'}}finally{Pop-Location}
 Get-FileHash (Join-Path $root 'dist\NetConfiger-Desktop-MCP-Setup-1.1.0-x64.exe') -Algorithm SHA256
}
