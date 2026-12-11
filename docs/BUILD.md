# Build on Windows x64

Prerequisites: Node.js 22.21.0, npm, NSIS 3.x, Windows PowerShell 5.1 and the .NET Framework 4.x C# compiler.

1. Download the Windows x64 tunnel-client v0.0.22 runtime from https://github.com/openai/tunnel-client/releases/tag/v0.0.22. Verify the upstream SHA-256 before extracting.
2. Run npm ci in the repository root.
3. Run the following command, substituting the verified runtime path:

    powershell -NoProfile -File scripts/build.ps1 -TunnelRuntime "C:\path\to\tunnel-client-runtime.exe"

If Node or NSIS are not on PATH, pass -NodeExe and -Nsis explicitly. Use -SkipInstaller to compile executables and run tests only. Output goes into build/ and dist/. The installer is unsigned; it must be tested on a clean Windows system before a stable release. Do not place runtime credentials in the repository or build directory.