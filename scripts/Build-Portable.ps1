param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    $nuget = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget/packages' }
    $dependencies = Get-Content tools/portable-dependencies.json -Raw | ConvertFrom-Json
    foreach ($file in $dependencies.files) {
        $source = if ($file.source.StartsWith('nuget:')) { Join-Path $nuget $file.source.Substring(6) } else { Join-Path $root $file.source }
        if ((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne $file.sha256) { throw "Dependency hash mismatch: $($file.source)" }
    }
    & dotnet restore Yijing.sln --locked-mode -p:NuGetAudit=false
    if ($LASTEXITCODE -ne 0) { throw 'Restore failed.' }
    & dotnet test Yijing.sln -c Release --no-restore --logger 'trx;LogFileName=portable-release.trx'
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    [xml]$project = Get-Content src/Yijing/Yijing.csproj
    $version = [string]$project.Project.PropertyGroup.Version
    $runtime = [string]$project.Project.PropertyGroup.YijingRuntimeVersion
    $name = "Yijing-$version-win-x64-portable"
    $stage = Join-Path $root ('dist/.staging/' + [guid]::NewGuid().ToString('N'))
    $output = Join-Path $stage $name
    & dotnet publish src/Yijing/Yijing.csproj -c Release -r win-x64 --self-contained true --no-restore -o $output -p:DebugType=None -p:DebugSymbols=false
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
    foreach ($file in $dependencies.files) {
        if ((Get-FileHash -LiteralPath (Join-Path $output $file.publishPath) -Algorithm SHA256).Hash -ne $file.sha256) {
            throw "Published dependency mismatch: $($file.publishPath)"
        }
    }
    foreach ($forbidden in @('Start-Yijing.cmd','x86','settings.json','history.json','app.log')) {
        if (Test-Path -LiteralPath (Join-Path $output $forbidden)) { throw "Unexpected release content: $forbidden" }
    }
    Copy-Item docs/PORTABLE.md "$output/便携使用说明.md"
    Copy-Item docs/THIRD-PARTY.md "$output/THIRD-PARTY.md"
    Copy-Item tools/portable-dependencies.json "$output/DEPENDENCIES.json"
    $commit = & git rev-parse HEAD
    $dirty = [bool](& git status --porcelain)
    @{ version=$version; platform='Windows 10 (2004+) / 11 x64'; selfContained=$true; runtime=$runtime;
        sourceCommit=$commit; workingTreeDirty=$dirty; cleanWindowsValidation='not performed';
        localData='%LOCALAPPDATA%/Yijing'; credentials='Windows Credential Manager' } |
        ConvertTo-Json | Set-Content "$output/VERSION.json" -Encoding utf8
    $hashes = Get-ChildItem -LiteralPath $output -File -Recurse | Sort-Object FullName | ForEach-Object {
        (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + [IO.Path]::GetRelativePath($output, $_.FullName).Replace([IO.Path]::DirectorySeparatorChar, '/')
    }
    $hashes | Set-Content "$output/FILES.sha256" -Encoding utf8
    $zip = Join-Path $root "dist/$name.zip"
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $name.zip" | Set-Content "$zip.sha256" -Encoding ascii
    $files = @(Get-ChildItem -LiteralPath $output -File -Recurse)
    $report = [ordered]@{ zip=$zip; version=$version; sha256=$hash; fileCount=$files.Count;
        extractedBytes=($files | Measure-Object Length -Sum).Sum; zipBytes=(Get-Item -LiteralPath $zip).Length;
        sourceCommit=$commit; workingTreeDirty=$dirty; cleanWindowsValidated=$false }
    $report | ConvertTo-Json | Set-Content "$zip.release.json" -Encoding utf8
    $current = Join-Path $root 'dist/yijing-win-x64'
    $backup = Join-Path $root ('dist/.previous/yijing-win-x64-' + [guid]::NewGuid().ToString('N'))
    $boundary = [IO.Path]::GetFullPath((Join-Path $root 'dist')) + [IO.Path]::DirectorySeparatorChar
    foreach ($path in @($output, $current, $backup)) {
        if (![IO.Path]::GetFullPath($path).StartsWith($boundary, [StringComparison]::OrdinalIgnoreCase)) { throw 'Release move escaped dist.' }
    }
    if (Test-Path -LiteralPath $current) {
        New-Item -ItemType Directory -Force (Split-Path $backup -Parent) | Out-Null
        Move-Item -LiteralPath $current -Destination $backup
    }
    try { Move-Item -LiteralPath $output -Destination $current }
    catch {
        if (!(Test-Path -LiteralPath $current) -and (Test-Path -LiteralPath $backup)) { Move-Item -LiteralPath $backup -Destination $current }
        throw
    }
    $report | ConvertTo-Json
} finally { Pop-Location }
