# Native Windows x64 build

Build tools: Windows PowerShell 5.1, .NET 8 SDK, .NET Framework 4.x C# compiler, Python 3 (test-only), and NSIS 3.x (installer only). Node.js and npm are not required.

Obtain the Windows x64 OpenAI tunnel runtime v0.0.22 from its official release, check the upstream SHA-256, and extract the executable.

Run from the repository root:

    powershell -NoProfile -File scripts/build.ps1 -TunnelRuntime "C:\path\to\tunnel-client-runtime.exe"

Pass -Nsis with the NSIS compiler path if it is not on PATH. Pass -SkipInstaller to compile and test the native engine without packaging.

The self-contained C# engine is published for win-x64 with .NET runtime 8.0.30, using the NuGet lockfile. The build runs isolated engine tests and the actual published executable's stdio/SOCKS5 fixture. Python is only a test/build dependency. The Windows manager uses the system .NET Framework.

Outputs: build/native-engine/NetConfiger.Mcp.exe and dist/NetConfiger-Desktop-MCP-Setup-1.1.0-x64.exe. The installer is an unsigned development candidate until clean installation, upgrade and real tunnel acceptance pass. Do not put personal credentials or logs into the repository or installer.
