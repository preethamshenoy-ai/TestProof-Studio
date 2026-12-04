# TestProof Studio: Microsoft Store upload procedure

**Last updated:** 2026-12-04
**Folder:** `C:\Users\preetamshenoy\Programming\TestProof Studio`
**Repository:** `https://github.com/preethamshenoy-ai/TestProof-Studio`, branch `main`

Follow `C:\Users\preetamshenoy\Programming\WINDOWS-STORE-PUBLISHING.md` and its section 1 rules.
This file is the project-specific record. No Partner Center submission, public website deployment,
commit or push has been performed.

## 1. Where things stand (2026-12-04)

| Item | State |
|---|---|
| Code | `main`, commit `a33fb6b`; Release tests 21/21 passed; Release app build 0 warnings/errors |
| Partner Center product | `TestProof Studio` reserved 2026-12-04; Store ID `9PDMC229L6QQ`. Partner Center requires submission within three months (2027-03-04; confirm the exact deadline in Partner Center) |
| Add-on | None created; app has externally sold/offline license tiers in its UI. Confirm the Store commercial model and policy before listing |
| Privacy and support pages | Local Astro drafts at `/privacy/` and `/support/`; not deployed. `https://testproofstudio.com/privacy/` did not resolve during preflight |
| Website repo | No `testproof` website repository found under `preethamshenoy-ai`; creating/publishing one needs publisher approval |
| Upload package | `AppPackages\PreetamShenoy.TestProofStudio_1.0.0.0_x64.msix`, x64, 76,152,921 bytes; Store identity and step 5 manifest check passed. SHA-256 `3CB759C6198C9C0A983DD4DF7C5310B69C80D5EFAF3243BE3FB7DA874F9F7659`. Unsigned as required; not submitted |
| Certification kit | Installed, but not run; requires an elevated interactive publisher session |
| Installed-app testing | Not done. The unpackaged Release executable opened a responsive main window; this is not an installed-package test |
| Screenshots | Not captured; must be taken from the installed Store-identity build using sample data only |
| App submission | Not started; no Partner Center browser access in this session |
| Working tree | The publishing guide's `.github/copilot-instructions.md` is untracked; it was not changed or included in the package |

## 2. Fixed facts

| Field | Value |
|---|---|
| `Package/Identity/Name` | `PreetamShenoy.TestProofStudio` |
| `Package/Identity/Publisher` | `CN=9EB9AD0D-A7E1-41FE-9350-58CBA5BDD1DC` |
| `PublisherDisplayName` | `Preetam Shenoy` |
| Store ID / Package Family Name | `9PDMC229L6QQ` / `PreetamShenoy.TestProofStudio_2rp36cd9831vm` |
| Reserved name | `TestProof Studio`; reserved in Partner Center on 2026-12-04. Publisher trademark search remains pending |
| App type and packaging route | WPF desktop app, self-contained .NET 10 x64 publish, then MSIX via MakeAppx with `Windows.FullTrustApplication` |
| Version | Store package built as `1.0.0.0`; confirm no earlier certified package in Partner Center before submission. Last local test build was `1.0.2.0` |
| Architectures | x64 only (`win-x64`); project does not currently target ARM64 |
| Minimum Windows | Windows Desktop `10.0.19041.0`; manifest max tested `10.0.26100.0` |
| Capabilities | Restricted `runFullTrust`; justify WPF desktop execution, global capture hotkey, Windows screen capture, and local workbook/evidence file workflows |
| Price, free and paid features | Trial permits the first 10 steps per workbook. UI displays one-time offline tiers: $49 Founding (first 20), $79 Single, $299 Team (5 seats). Publisher must confirm these prices and whether the Store app is free or paid. Website Paddle token and production price IDs are not configured |
| Data and network use | App stores database, workbook copies, screenshots, annotations, execution notes, settings, license key and licensee name under `%LOCALAPPDATA%\TestProofStudio`. App source has no app-level HTTP/network client, telemetry or analytics. Product website loads Paddle JavaScript from `cdn.paddle.com`; current checkout is not configured |
| Package languages | `en-US`, `de`, `es`, `fr`, `ja`; each needs a complete Partner Center listing or removal from package resources |
| Personal information | Declare Yes: user-selected screenshots, window titles, tester IDs, workbook data and notes may contain personal information |
| Support contact | `pete.studioz.ai@gmail.com` |
| `Developed by` | Publisher confirmation required |

## 3. Build commands

Preflight on `a33fb6b`:

```powershell
dotnet test tests\TestProofStudio.Tests\TestProofStudio.Tests.csproj --no-restore -c Release
dotnet build src\TestProofStudio.App\TestProofStudio.App.csproj --no-restore -c Release
Set-Location website
npm run build
```

Results: 21/21 tests passed; Release build succeeded with 0 warnings and 0 errors; Astro built
`/`, `/privacy/` and `/support/`. After adding the locale declarations to the appx manifest, rerun
tests/build and regenerate the package on a clean, explicitly approved source tree.

Store package command using the identity copied from Partner Center:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-msix.ps1 `
    -PackageVersion '1.0.0.0' `
    -PackageName 'PreetamShenoy.TestProofStudio' `
    -Publisher 'CN=9EB9AD0D-A7E1-41FE-9350-58CBA5BDD1DC' `
    -PublisherDisplayName 'Preetam Shenoy'
```

This is the first Store submission version unless Partner Center shows an earlier certified
package. The package script produces a Store-identity MSIX without signing it; Partner Center
signs Store packages. Do not upload a file ending `_local.msix`.

Step 5 package check (must show the reserved identity, publisher, version, architecture and
display names):

```powershell
Add-Type -AssemblyName System.IO.Compression.FileSystem
$Out = Join-Path (Get-Location) 'AppPackages'
Get-ChildItem -LiteralPath $Out -Filter 'PreetamShenoy.TestProofStudio_*.msix' |
  ForEach-Object {
    $zip = [IO.Compression.ZipFile]::OpenRead($_.FullName)
    try {
      $r = New-Object IO.StreamReader($zip.GetEntry('AppxManifest.xml').Open())
      try { [xml]$m = $r.ReadToEnd() } finally { $r.Close() }
    } finally { $zip.Dispose() }
    [pscustomobject]@{
      File = $_.FullName; SizeMB = [math]::Round($_.Length / 1MB, 1)
      Name = $m.Package.Identity.Name; Publisher = $m.Package.Identity.Publisher
      Version = $m.Package.Identity.Version; Arch = $m.Package.Identity.ProcessorArchitecture
      DisplayName = $m.Package.Properties.DisplayName
      PublisherDisplayName = $m.Package.Properties.PublisherDisplayName
    }
  } | Format-List
```

Store-identity package built 2026-12-04 from the current, uncommitted worktree:

```text
AppPackages\PreetamShenoy.TestProofStudio_1.0.0.0_x64.msix
Size: 76,152,921 bytes
SHA-256: 3CB759C6198C9C0A983DD4DF7C5310B69C80D5EFAF3243BE3FB7DA874F9F7659
Signature: NotSigned (expected; Partner Center signs Store packages)
Step 5 check: Name PreetamShenoy.TestProofStudio; Publisher
CN=9EB9AD0D-A7E1-41FE-9350-58CBA5BDD1DC; Version 1.0.0.0; Arch x64;
DisplayName TestProof Studio; PublisherDisplayName Preetam Shenoy
```

Previous local-test package (not suitable for Store upload):

```text
AppPackages\TestProofStudio_1.0.2.0_x64_local.msix
SHA-256: 353D1CB6F6048507C926ECA83F5D40534A2FFE8D993AECB93D23436EE6844C84
```

It uses the unsigned local-test publisher marker and is not suitable for Store upload.

## 4. Partner Center answers (draft)

**Product name:** TestProof Studio (reserved in Partner Center 2026-12-04; trademark search pending).
**Category:** Productivity (publisher to confirm).
**Copyright:** `© 2026 Preetam Shenoy`.
**Developed by:** publisher to confirm.
**Keywords:** UAT; QA evidence; screenshot annotation; test evidence; spreadsheet test cases; test execution; evidence report. Seven terms, 14 words total; no third-party product name.

**Description:**

TestProof Studio helps QA and user acceptance testing (UAT) teams keep test steps, results and screenshot evidence together. Import an `.xlsx` test workbook, map its columns, and work through the steps in order. Capture an active window, screen region or display, then add notes, callouts, arrows, highlights, blur or redaction.

Write verdicts, notes and evidence links into an exported copy of the workbook. Create PDF and editable Word reports, or a ZIP evidence bundle with a SHA-256 manifest. Sessions and original captures are stored locally so you can resume work without an app account.

The included sample workbook lets you try the workflow. The trial supports execution and export for the first 10 test steps in a workbook. Additional steps require a valid offline license key. The desktop app does not send workbook or screenshot data to the publisher.

**Product features:**
1. Import `.xlsx` test workbooks and map the columns used by your team.
2. Capture an active window, a screen region or a full display.
3. Assign screenshots to individual test steps.
4. Add arrows, text, highlights, blur and solid redaction to screenshots.
5. Record Pass, Fail or Blocked results, actual results and tester notes.
6. Save sessions locally and recover your last working step.
7. Export an updated workbook, PDF report, editable Word report or ZIP evidence bundle.

**Notes for certification:**

1. Launch the app; no app account or sign-in is required.
2. Select **Sample** to load the included test workbook.
3. Select a step and capture a window or screen region containing sample content only.
4. Select the screenshot, add an annotation, and mark the step Pass, Fail or Blocked.
5. Select **Export** and choose a local folder for the workbook, reports and evidence ZIP.

The sample workbook fits within the trial. The desktop app makes no app-level network requests.
Windows handles Store delivery and updates. The MSIX uses `runFullTrust` for its WPF desktop
process, Windows screen capture, global hotkey and local file workflows.

**Restricted capability justification (under 500 characters):**

> runFullTrust is required for the WPF desktop UI, global capture hotkey, Windows Graphics Capture/GDI fallback, region selection and local workbook/evidence file workflows. The app makes no app-level network requests; Microsoft Store handles package delivery and updates.

**Privacy/support URLs:** do not submit until the pages are published and return HTTP 200. The
currently configured `https://testproofstudio.com/privacy/` did not resolve. Proposed GitHub Pages
repository and URL are not yet approved or created.

**Pricing and availability:** publisher to select price, markets and public audience. Current site
pricing/checkout uses placeholder Paddle IDs with no live Paddle client token; the checkout is not
operational. Confirm this commercial arrangement before representing it as purchasable.

**Age rating:** publisher completes the IARC questionnaire and accepts its terms. Do not guess
answers or tick the terms box on the publisher's behalf. Confirm the purchase/digital-goods answers
against the final commercial model.

## 5. Submission log

| Date | Who | Step | Result |
|---|---|---|---|
| 2026-12-04 | Publisher | Partner Center name reservation | Reserved `TestProof Studio`; `Package/Identity/Name` `PreetamShenoy.TestProofStudio`; Store ID `9PDMC229L6QQ`; family `PreetamShenoy.TestProofStudio_2rp36cd9831vm`. Submission required within three months; trademark search remains with publisher |
| 2026-12-04 | Copilot | Store package build and step 5 check | Built unsigned x64 MSIX `1.0.0.0` from the current worktree; verified exact Partner Center identity, publisher, version, architecture and display names. SHA-256 `3CB759C6198C9C0A983DD4DF7C5310B69C80D5EFAF3243BE3FB7DA874F9F7659`. No submission or WACK run |
| 2026-12-04 | Copilot | Preflight on `a33fb6b` | Release tests 21/21 passed; Release app build 0 warnings/errors; Astro site build succeeded |
| 2026-12-04 | Copilot | Local package and startup check | Built/unpacked local x64 MSIX `1.0.2.0`; verified manifest, runtime and tile assets; app executable opened a responsive main window. Not installed or Store-identity tested |
| 2026-12-04 | Copilot | Privacy endpoint check | `https://testproofstudio.com/privacy/` did not resolve; no publish performed |
| 2026-12-04 | Copilot | Partner Center / WACK | No Partner Center browser access; WACK not run because an elevated interactive session is required |
| 2026-12-04 | Copilot | Local procedure and listing drafts | Added this record, English listing draft, locale listing drafts and local support/privacy page drafts. No commit/push or website deployment |

## Known gaps and next actions

- **Publisher:** complete the USPTO/WIPO trademark search for the reserved `TestProof Studio`
  name. Reservation does not establish trademark clearance.
- **Publisher:** approve a website repository name and explicitly approve publishing the website.
  The current configured custom domain does not resolve.
- **Publisher:** confirm commercial model/prices, `Developed by`, market availability, and IARC
  answers. The website's Paddle checkout is not live.
- **Tool after approval:** set up the public site source from `website/`, publish only after the
  publisher's approval, then verify every privacy/support URL returns HTTP 200.
- **Tool:** build the Store-identity MSIX with the exact Partner Center values and first valid
  version; verify identity, publisher, version and architecture in package.
- **Publisher:** run WACK in an elevated PowerShell session, review the complete report, install the
  Store-identity app, and smoke-test each advertised feature.
- **Publisher:** capture Store screenshots from the installed app using sample content only.
- **Publisher:** complete Partner Center listing sections. Review the English and machine-translated
  listing drafts with native speakers. Do not submit for certification or publish until the
  publisher reviews the submission and says yes in chat.
