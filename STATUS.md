# 译镜便携版与截图原文复制

Updated: 2026-11-26 (Asia/Shanghai)

## Outcome

Implementation and local verification are complete for 0.2.0. Clean Windows
10/11 ordinary-user acceptance remains pending. Private source synchronization is
authorized after upload-readiness checks; public releases and package uploads are outside this task.

## Authorized Scope and Constraints

- Edit the application, tests, release scripts, third-party resources and documentation in this repository.
- Use official upstream packages/resources and the already installed .NET/C++ build tools.
- Do not read, change, log or transmit production API credentials. Translation tests use dummy keys and loopback HTTP only; OCR uses a fixed generated PNG.
- Settings/history/logs/index databases remain in %LOCALAPPDATA%/Yijing. Keys remain in Windows Credential Manager. None are included in the program ZIP.
- No service installation, elevation, code signing or automatic updates are included. A local Git checkpoint was completed on 2026-11-26; the user subsequently authorized a private GitHub repository and first push, with screenshots removed from history while preserving multiple commits.

## Delivered

1. .NET 10.0.15 self-contained win-x64 folder build; direct Yijing.exe launch.
   Multi-file publishing, no WPF trimming, no Start-Yijing.cmd dependency.
   Obsolete WinRT OCR references are disabled. The common dist/yijing-win-x64
   directory is refreshed; its old framework-dependent output is backed up in dist/.previous.
2. Tesseract NuGet 5.2.0, Leptonica 1.82.0, chi_sim/eng tessdata_fast at commit
   87416418657359cb625c412a48b6e1d6d41c29bd and three official signed x64 VC++
   runtime DLLs are bundled. Models, native files and notices have SHA-256 locks.
   IOcrService and OcrBlock shape/grouping are preserved; no Windows OCR language packages are used.
3. SearchDirectories defaults to an empty list for old settings. Settings offers
   add/remove and unavailable-folder status without deleting configured paths.
   Everything indexes only selected folders, with auto volume indexing disabled.
   The SDK is rebuilt from official source to target only the Yijing instance;
   default Everything is not queried, configured or stopped. Database stays local.
4. Screenshot source-copy button and Ctrl+Shift+C are available after OCR, including
   pending/failed translation. Ctrl+C still copies translation. Empty/vision-only
   OCR disables source copy. No automatic clipboard writes. The global listener
   excludes Shift/Alt/Win copies and app-owned windows, and ignores held-key repeats.
5. An already enabled HKCU Run entry is repaired to the current EXE at startup.
   Disabled autostart stays disabled. Users must manually start once after moving.
6. Versioned ZIP, VERSION.json, DEPENDENCIES.json, FILES.sha256, third-party
   licenses, portable/manual-update instructions and adjacent ZIP SHA-256/report files.

## Verification

- Final application/test build: 0 warnings, 0 errors.
- Full suite after final application edits: 67 passed, 0 failed, 0 skipped.
- Pre-commit rerun on 2026-11-26: 67 passed, 0 failed, 0 skipped; all 31 locked dependency file hashes matched and no key-like patterns were found in changed text files.
- Git attributes preserve third-party source/resource bytes across checkouts so automatic line-ending conversion cannot invalidate the locked dependency hashes.
- An export of the staged Git tree preserved all 29 repository dependency hashes. That temporary export was later removed in the user-authorized artifact cleanup.
- Pre-publication rerun on 2026-11-26: 67 passed, 0 failed, 0 skipped; all 31 dependency file hashes matched. Generated reports and test build outputs were then removed as requested.
- Offline fixture recognizes English then Chinese with positive in-image pixel bounds.
- Source-copy tests cover button and shortcut, translation pending, ordinary and
  configuration failure, no OCR text and vision-only fallback. Clipboard writes are injected.
- Search integration covers Chinese/space/comma directories, first scan, ext:,
  wildcard, regex, live directory changes, database restart, unavailable directories,
  no-directory shutdown and unchanged concurrent default Everything process/configuration.
- Isolated registry tests verify relocation repair and disabled-autostart preservation.
- Rendered previews were inspected for source copy, disabled copy and search-directory settings.
- Direct apphost probes in Chinese/space/comma paths and after relocation loaded
  .NET/WPF and all five OCR/native/VC++ modules from the extracted program directory.
  Fixed PNG OCR passed in both locations. Inherited DOTNET_ROOT overrides were removed;
  the hook exits before application startup, settings or credential access.
- Everything SDK repeated native rebuild produced identical SHA-256:
  1f764f7ae647ea59ad25a327fba9d8ab200a9792c95eac179a93dee7919752e4.
- ZIP inventory excludes settings/history/logs, x86 DLLs, PDBs and the old launcher.
  Dependency hashes, ZIP SHA-256 and extracted file hashes passed. Source key-pattern scan
  found no matches. First-party Git diff whitespace checks passed; vendored SDK and license originals retain upstream whitespace.

## Reproduce

Use PowerShell 7, .NET SDK 10.0.404 x64 (installed in C:/Users/Administrator/.dotnet).
Set DOTNET_ROOT and prepend that directory to PATH for SDK commands.

```powershell
./scripts/Build-Portable.ps1
./scripts/Test-PortablePackage.ps1 -ZipPath dist/Yijing-0.2.0-win-x64-portable.zip
# Optional on a test PC without an SDK: supply the prebuilt hook and adjacent PNG.
./scripts/Test-PortablePackage.ps1 -ZipPath dist/Yijing-0.2.0-win-x64-portable.zip -ProbePath tools/PortableProbe/bin/Release/net10.0-windows10.0.19041.0/Yijing.PortableProbe.dll
# Restore deleted local test intermediates, then verify without replacing the ZIP:
dotnet restore Yijing.sln --locked-mode -p:NuGetAudit=false
dotnet test Yijing.sln -c Release --no-restore
git -c core.safecrlf=false diff --check -- . ':(exclude)src/Yijing/ThirdParty/**' ':(exclude)tools/EverythingSdk/sdk/**'
```

## Evidence and Git State

- ZIP: dist/Yijing-0.2.0-win-x64-portable.zip, 85,480,178 bytes (81.52 MiB).
- Extracted: 509 files, 197,871,481 bytes (188.70 MiB).
- ZIP SHA-256: b16f0850c38b2db9e89b9e1d9559a624bdc204d6ca2de108b8dc901e236a7bb5.
- Adjacent .sha256, .release.json and .verification.json are the machine-readable evidence.
- Raw test reports, temporary staged-tree exports and visual QA previews were removed at the user's request. Verification summaries remain above; rerun the commands to regenerate evidence.
- Fixed non-private OCR sample: tests/Yijing.Tests/Fixtures/ocr-bilingual.png.
- Native dependency/license hashes: tools/portable-dependencies.json; NuGet lock: src/Yijing/packages.lock.json.
- main retains the initial implementation and later development checkpoints. The publication history removes old screenshots, so commit hashes change; use git log to resolve the current hashes.
- The existing ZIP was built before this checkpoint and retains its original sourceCommit and workingTreeDirty metadata. It has not been rebuilt or replaced during the checkpoint.
- Intended private source remote: kingpluginser/yijing. Resolve the live synchronization state with git remote -v and git ls-remote origin refs/heads/main; no package is uploaded by this task.

## Repository Cleanup and Upload Review

- Review: docs/REPOSITORY-REVIEW.md. Keep source, regression tests, the offline OCR fixture, required binaries/models, dependency locks and third-party notices.
- Removed 11 old debug/UI screenshots (15,693,858 bytes) from the working tree and publication history. Brand assets are retained.
- Removed 5,784 generated files (2,172,474,993 bytes) from tmp-probe, test/probe build outputs and reports, dist/.staging and five temporary extraction directories. The current release directory, ZIPs, sidecars and dist/.previous remain local.
- Original three-commit history backup: .git/local-backups/prepublish-20261126-37a3a45.bundle (verified complete; 21,730,318 bytes; SHA-256 62346f52dd6712fbd21ef595d0dcaec9072abbe1919bcdcfc140305549bc3b93).
- The backup stays local. Push only the cleaned main branch; do not push original/backup refs. Application behavior and user settings are unchanged by cleanup.

## Remaining Acceptance

No Windows Sandbox or clean Windows VM was available. These results do not establish
clean-machine portability. Run docs/PORTABLE-ACCEPTANCE.md on Windows 10 2004+ and
Windows 11 x64 ordinary-user environments with no preinstalled .NET 10 or Windows
OCR language package, including actual login/autostart and same-user update checks.
Signing and automatic updates are intentionally deferred.

## Search Scope Discussion

Default personal folders, one-click local-disk scope and a scope selector were discussed but have not been implemented or finalized. This checkpoint keeps the existing behavior: only configured directories are indexed, and an empty directory list disables search. Existing user-selected directories are not changed.
