# Portable acceptance record

Status: implementation and local verification only. Clean Windows 10/11 x64
ordinary-user acceptance is pending; no Windows Sandbox is available on the build PC.

## Reproduce local gates

1. Use .NET SDK 10.0.404 x64. Run scripts/Build-Portable.ps1 from the repository.
2. Run scripts/Test-PortablePackage.ps1 -ZipPath dist/Yijing-0.2.0-win-x64-portable.zip.
3. Inspect the TRX report, ZIP SHA-256, .release.json and .verification.json.
4. To test on a machine without an SDK, copy the prebuilt Yijing.PortableProbe.dll
   and ocr-bilingual.png from tools/PortableProbe/bin/Release/net10.0-windows10.0.19041.0
   into a separate test-tools folder, then pass -ProbePath to Test-PortablePackage.ps1.
   This bypasses the build step and runs with the runtime inside the ZIP. The test
   tools are not part of the end-user ZIP. Run scripts with PowerShell 7.

The probe validates fixed English/Chinese pixels rather than rendering text with
machine-installed fonts. It runs before application startup, does not instantiate
settings or credential services, and exits without sending any API requests.
It checks core/WPF and all five OCR/VC++ native modules load from the extracted
folder, using a Chinese/space/comma path, then moves the folder and repeats.

## Required clean-machine checks (not yet performed)

Perform separately on Windows 10 2004+ x64 and Windows 11 x64. Record OS/build,
user token, runtime/language-package absence, ZIP SHA-256, results and screenshots.
Do not install a .NET runtime or OCR language package to make the tests pass.

- Extract the ZIP into a Chinese/space path and start Yijing.exe as an ordinary
  user. Check the tray and first-run settings window. No elevation or service
  installation should be requested.
- Keep API Key empty and vision fallback off. Open the bundled test PNG in an
  image viewer, capture it, and verify OCR text order, bounds and source copy
  even though translation reports the missing configuration. Do not test a real API.
- Verify Ctrl+Shift+C and the source button, no automatic clipboard replacement,
  and no recursive translation from copying inside Yijing. Verify Ctrl+C copies
  translation using the mocked UI suite on the build machine (real API excluded).
- Select Chinese, space and comma directories with unique files. Test first scan,
  ext:, *.txt and regex searches. Files outside the selected folders must be absent.
  Remove a selected directory and verify its results disappear on the next query.
- Temporarily disconnect a configured folder, reopen settings/search, verify
  unavailable status and preserved configuration, then reconnect and restart.
- Run default Everything alongside Yijing. Verify the default process and its
  settings remain unchanged after Yijing search, settings changes and exit.
- Enable autostart, exit Yijing, move the program directory, launch the new EXE
  once, then check the current user's Run/Yijing value points to the new EXE.
  Verify login behavior; disable the test autostart afterward.
- Exit, replace with a new unpacked build and verify same-user settings/history
  remain local. Check a different Windows user has no inherited Key or history.

Signing and automatic updates are excluded from this release.
