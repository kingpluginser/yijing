param([Parameter(Mandatory)][string]$ZipPath, [string]$ProbePath)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$zip = (Resolve-Path -LiteralPath $ZipPath).Path
$expected = (Get-Content -LiteralPath "$zip.sha256" -Raw).Split(' ')[0]
if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $expected) { throw 'ZIP checksum mismatch.' }
Push-Location $root
try {
    if (!$ProbePath) {
        & dotnet build tools/PortableProbe/PortableProbe.csproj -c Release -p:NuGetAudit=false
        if ($LASTEXITCODE -ne 0) { throw 'Portable probe build failed.' }
        $ProbePath = Join-Path $root 'tools/PortableProbe/bin/Release/net10.0-windows10.0.19041.0/Yijing.PortableProbe.dll'
    }
    $hook = (Resolve-Path -LiteralPath $ProbePath).Path
    if (!(Test-Path -LiteralPath (Join-Path (Split-Path $hook -Parent) 'ocr-bilingual.png'))) { throw 'Offline probe fixture is missing.' }
    $workspace = Join-Path $root ('dist/验收 中文 space,comma-' + [guid]::NewGuid().ToString('N'))
    [IO.Compression.ZipFile]::ExtractToDirectory($zip, $workspace)
    $folder = @(Get-ChildItem -LiteralPath $workspace -Directory)
    if ($folder.Count -ne 1) { throw 'Expected one application directory in ZIP.' }
    $app = $folder[0].FullName
    $results = @()
    foreach ($mode in @('extracted','relocated')) {
        if ($mode -eq 'relocated') {
            $moved = Join-Path $workspace '移动后 portable path'
            if (![IO.Path]::GetFullPath($moved).StartsWith([IO.Path]::GetFullPath($workspace) + [IO.Path]::DirectorySeparatorChar)) { throw 'Move target escaped test workspace.' }
            Move-Item -LiteralPath $app -Destination $moved
            $app = $moved
        }
        foreach ($line in Get-Content -LiteralPath "$app/FILES.sha256") {
            $hash, $relative = $line -split '  ', 2
            $file = [IO.Path]::GetFullPath((Join-Path $app $relative))
            if (!$file.StartsWith($app + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Invalid manifest path.' }
            if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $hash) { throw "File checksum mismatch: $relative" }
        }
        $marker = Join-Path $workspace "$mode.json"
        $info = [Diagnostics.ProcessStartInfo]::new((Join-Path $app 'Yijing.exe'))
        $info.UseShellExecute = $false
        $info.WorkingDirectory = $env:SystemRoot
        foreach ($name in @('DOTNET_ROOT','DOTNET_ROOT_X64','DOTNET_ADDITIONAL_DEPS','DOTNET_SHARED_STORE')) { $info.Environment.Remove($name) | Out-Null }
        $info.Environment['DOTNET_STARTUP_HOOKS'] = $hook
        $info.Environment['YIJING_PORTABLE_PROBE_OUTPUT'] = $marker
        $info.Environment['DOTNET_MULTILEVEL_LOOKUP'] = '0'
        $info.Environment['DOTNET_DISABLE_GUI_ERRORS'] = '1'
        $process = [Diagnostics.Process]::Start($info)
        try {
            if (!$process.WaitForExit(30000)) { $process.Kill(); throw "Portable probe timed out: $mode" }
            if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $marker)) {
                $detail = if (Test-Path -LiteralPath $marker) { Get-Content -LiteralPath $marker -Raw } else { 'No probe evidence.' }
                throw "Portable launch failed ($mode, $($process.ExitCode)): $detail"
            }
        } finally { $process.Dispose() }
        $results += @{ mode=$mode; evidence=$marker; result=(Get-Content -LiteralPath $marker -Raw | ConvertFrom-Json) }
    }
    @{ zip=$zip; results=$results; cleanWindowsValidated=$false; limitation='Local credential-free probe, not a clean Windows VM.' } |
        ConvertTo-Json -Depth 10 | Set-Content "$zip.verification.json" -Encoding utf8
    Get-Content -LiteralPath "$zip.verification.json" -Raw
} finally { Pop-Location }
