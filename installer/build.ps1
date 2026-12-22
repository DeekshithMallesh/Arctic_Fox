param([string]$Compiler)
$ErrorActionPreference = 'Stop'
if (!$Compiler) {
    $Compiler = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
                  "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") |
        Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if (!$Compiler) { throw 'Install Inno Setup 6 or supply -Compiler with the path to ISCC.exe.' }
dotnet publish "$PSScriptRoot\..\ArcticFoxHub\ArcticFoxHub.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o "$PSScriptRoot\publish\app"
if ($LASTEXITCODE) { throw 'Publish failed' }
& $Compiler /Qp "$PSScriptRoot\ArcticFoxHub.iss"
if ($LASTEXITCODE) { throw 'Setup compilation failed' }
