# Maintenance status

Updated: 2026-11-25

## Scope

1. Move the application and tests to .NET 10 LTS.
2. Review and commit the existing bundled Everything search changes.
3. Keep automated translation and settings layout tests away from real API credentials.

Screenshot source-text clipboard support is deferred until this maintenance is complete.

## Constraints

- Edit only the application, tests, related documentation, and release output in this repository.
- The user authorized installing the official .NET 10 SDK into the user directory.
- SDK location: `C:\Users\Administrator\.dotnet` (10.0.404).
- Use the local NuGet cache; read-only official Microsoft and voidtools documentation is allowed.
- Test data stays in dedicated temporary directories.
- Do not read, change, log, or transmit production credentials.
- Preserve unrelated work; do not push or deploy externally.

## Progress

- Application and tests target `net10.0-windows10.0.19041.0`.
- Release build passed with 0 warnings and 0 errors.
- Final .NET 10 suite passed: 56 tests, 0 failures, 0 skipped. Translation and settings layout checks also passed separately: 33 tests.
- Translation tests inject a placeholder key, assert authorization behavior for present and empty keys, and verify that logs omit the key and translated content. Settings layout tests use a separate credential target.
- Bundled Everything integration passed: temporary-file queries, regex and extension syntax, hidden startup, instance reuse, database save, and restart. No existing Everything process was running before the suite.
- Release output was regenerated and verified: .NET 10 runtime configuration, eight matching build/publish file hashes, bundled search binaries and licenses, and the launch script.
- Added `Start-Yijing.cmd` for user-directory .NET 10 installations. It changes runtime paths only for the launched process.
- Runtime-host probe reproduced direct-launch failure on this machine and confirmed that the script loads .NET 10.0.15 / WindowsDesktop 10.0.0.0, x64. The probe exits before application business code; production credentials are not read.
- Diff whitespace checks and source credential-pattern checks passed. No production API request was made.
- Implementation and verification are complete; the local maintenance checkpoint includes this status file. See `git log -1 --oneline` for its identifier.

## Commands

Run from the repository root with the isolated SDK:

```powershell
$env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet"
$env:PATH = "$env:DOTNET_ROOT;$env:PATH"
dotnet restore Yijing.sln --source "$env:USERPROFILE\.nuget\packages" -p:NuGetAudit=false
dotnet build Yijing.sln -c Release --no-restore
dotnet test Yijing.sln -c Release --no-build --no-restore --logger "trx;LogFileName=release-net10.trx"
dotnet publish src/Yijing/Yijing.csproj -c Release -r win-x64 --self-contained false --no-restore -o dist/yijing-win-x64
git diff --check
```

## Evidence

- Test report: `tests/Yijing.Tests/TestResults/release-net10.trx` (ignored build artifact).
- Focused test report: `tests/Yijing.Tests/TestResults/credential-ui-net10.trx`.
- UI previews: `tmp-probe/net10-previews` (mock data and isolated settings).
- Runtime-host probe: `tmp-probe/runtime-host/Test-PortableLaunch.ps1`; it uses the temporary `Yijing.RuntimeProbe.dll` startup hook and strips inherited runtime-root overrides from child processes.
- Runtime evidence: `tmp-probe/runtime-host/Launcher-c8edeeafef9f4fd8aae51ad9219552e1.txt`.
- Direct apphost exit code without the launcher: `-2147450730`; launcher exit code: `0`.
- Release output: `dist/yijing-win-x64`, 29,185,976 bytes (27.83 MiB), framework-dependent. Use `Start-Yijing.cmd` on this machine.
- Published `Yijing.dll` SHA-256: `F79ADA58492EAD08F414A0C9DBA144D8F0D480E3B3F088821B68B892CF67EC92`.
- Git checkpoint is local on `main`; no remote is configured and no push or deployment was performed.

## Changed Areas

- Project targets and runtime launch: application/test project files, `Start-Yijing.cmd`, README, and the brand brief framework reference.
- Bundled search: Everything service, per-user paths, application shutdown, search/settings window controls, binaries/licenses, and lifecycle integration tests.
- Credential isolation: translation dependency injection, named credential targets, loopback HTTP test capture, translation regressions, and settings layout setup.

## Remaining Work

- Screenshot source-text clipboard support remains deferred; no part of that feature was implemented during maintenance.
- NTFS full-disk indexing still requires an existing Everything service or administrator permissions.
- The runtime-host probe checks framework loading; WPF windows are covered by the UI test suite. A live production translation was intentionally excluded from maintenance validation.
