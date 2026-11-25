param([string]$BuildToolsPath)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (!$BuildToolsPath) {
    $vswhere = "${env:ProgramFiles(x86)}/Microsoft Visual Studio/Installer/vswhere.exe"
    $BuildToolsPath = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
}
$vcvars = Join-Path $BuildToolsPath 'VC/Auxiliary/Build/vcvars64.bat'
if (!(Test-Path -LiteralPath $vcvars)) { throw 'Install Visual Studio C++ x64 build tools first.' }
$source = Join-Path $root 'tools/EverythingSdk'
$output = Join-Path $root 'src/Yijing/ThirdParty/Everything64.dll'
$temp = Join-Path $env:TEMP ('yijing-sdk-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
Push-Location $temp
try {
    & $env:ComSpec /d /s /c """$vcvars"" >nul && cl /nologo /O2 /MT /LD /DUNICODE /D_UNICODE /Brepro ""$source/YijingEverything.c"" user32.lib shell32.lib advapi32.lib /link /DEF:""$source/sdk/src/Everything64.def"" /OUT:""$output"" /Brepro"
    if ($LASTEXITCODE -ne 0) { throw 'Everything SDK build failed.' }
} finally { Pop-Location }
Get-FileHash -LiteralPath $output -Algorithm SHA256
