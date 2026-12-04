# TestProof Studio: Microsoft Store upload procedure

**Last updated** 2026-12-04

**Folder** `C:\Users\preetamshenoy\Programming\TestProof Studio`

**Repository** `https://github.com/preethamshenoy-ai/TestProof-Studio`, branch `feature/store-identity-prep-20261204`

This file is the project record. Follow section 1 of
`C:\Users\preetamshenoy\Programming\WINDOWS-STORE-PUBLISHING.md` before acting.

## 1. Where things stand (2026-12-04)

| Item | State |
|---|---|
| Code | Tracked commit `beaf95f`. Release tests 21/21 passed using SDK 10.0.404. |
| Partner Center product | TestProof Studio, Store ID `9PDMC229L6QQ`. [Application overview](https://partner.microsoft.com/en-us/dashboard/products/9PDMC229L6QQ/overview) |
| Add-on | None. Existing offline keys unlock steps beyond the app's trial. |
| Privacy and support pages | [Product page](https://preethamshenoy-ai.github.io/testproof-studio-site/index.html), [Privacy policy](https://preethamshenoy-ai.github.io/testproof-studio-site/privacy.html), [Support](https://preethamshenoy-ai.github.io/testproof-studio-site/support.html). All returned HTTP 200 and matched the approved local source on 2026-12-04. |
| Website deployment | [Public website repository](https://github.com/preethamshenoy-ai/testproof-studio-site), commit `3c052e4`. Publisher approved publishing the three static pages. |
| Upload package | `AppPackages\PreetamShenoy.TestProofStudio_1.0.0.0_x64.msix`, unsigned x64, 76,109,922 bytes. Exact Partner Center identity and .NET Desktop 10.0.15 verified. Hash in section 3. |
| Certification Kit | The earlier local test package passed a full run with the optional Blocked executables test failing. The rebuilt Store package needs a separate elevated run. |
| Installed-app testing | Existing Store-identity development registration found at `AppPackages\LocalTest\x64`. Installed smoke tests of the rebuilt package remain pending. |
| Screenshots | Sample WPF preview renders are in `AppPackages\StoreListing`. Capture Store assets from the installed rebuilt MSIX using sample data and save them in `StoreAssets`. |
| App submission | Submission 1 is In draft. Pricing and availability and Properties are Complete. Package upload, age ratings, Store listings and certification notes are pending. Manual publishing hold is saved. |

## 2. Fixed facts

| Field | Value |
|---|---|
| `Package/Identity/Name` | `PreetamShenoy.TestProofStudio` |
| `Package/Identity/Publisher` | `CN=9EB9AD0D-A7E1-41FE-9350-58CBA5BDD1DC` |
| `PublisherDisplayName` | `Preetam Shenoy` |
| Store ID and package family name | `9PDMC229L6QQ` and `PreetamShenoy.TestProofStudio_2rp36cd9831vm` |
| Reserved name | TestProof Studio. Reserved on 2026-12-04. |
| App type and packaging route | WPF desktop app, self-contained .NET 10 x64 publish, then MakeAppx MSIX with `Windows.FullTrustApplication`. |
| Version and architecture | `1.0.0.0` x64 (`win-x64`). |
| Minimum Windows | Windows Desktop build `10.0.19041.0`. Manifest max version tested `10.0.26100.0`. |
| Capabilities | Restricted `runFullTrust`. |
| Price, trial and paid features | Publisher approved free download, worldwide markets and public discovery. Trial covers the first 10 test steps in a workbook. Existing offline keys unlock additional steps. The UI displays one-time offline tiers priced at $49 Founding (first 20), $79 Single and $299 Team (5 seats). Paddle checkout in the separate marketing site is unconfigured. |
| Data and network use | The desktop app stores the session database, workbook copies, original screenshots, annotations, notes, settings and offline license details in the user's profile. It makes no app-level network requests and has no advertising, analytics or telemetry. Microsoft handles Store delivery and updates. |
| Package languages | `en-US`, `de`, `es`, `fr` and `ja`. [Local translation drafts](docs/store-listing-translations.md) need native review. |
| Personal information | Yes. User-selected screenshots, workbook content, tester IDs, titles and test notes can contain personal information. |
| Support contact | `pete.studioz.ai@gmail.com` |
| Developed by | `Preetam Shenoy`, approved by publisher. |

## 3. Build and certification commands

The Store package came from an isolated `git archive` of tracked commit `beaf95f`. The
untracked Copilot instructions and site drafts were outside that build. Use the patched SDK
installed under Program Files and build from the root of the tracked export.

```powershell
$dotnet = 'C:\Program Files\dotnet\dotnet.exe'
& $dotnet test tests\TestProofStudio.Tests\TestProofStudio.Tests.csproj -c Release -p:NuGetAudit=true -p:NuGetAuditMode=all
powershell -ExecutionPolicy Bypass -File scripts\build-msix.ps1 `
    -DotNetPath $dotnet `
    -PackageVersion '1.0.0.0' `
    -PackageName 'PreetamShenoy.TestProofStudio' `
    -Publisher 'CN=9EB9AD0D-A7E1-41FE-9350-58CBA5BDD1DC' `
    -PublisherDisplayName 'Preetam Shenoy'
```

Verified Release tests 21/21, no NuGet vulnerabilities reported and successful Release
publish and MakeAppx. The generated manifest matches Partner Center and declares Windows
Desktop x64. The app and core assemblies match the isolated release output. Microsoft signs
the unsigned MSIX after submission.

```text
AppPackages\PreetamShenoy.TestProofStudio_1.0.0.0_x64.msix
76,109,922 bytes
SHA-256 5AAD728D7F227216712D53BB26429753293381BBB99EF095DC6F991F0B85EDAA
Microsoft.NETCore.App 10.0.15 and Microsoft.WindowsDesktop.App 10.0.15
```

Run the Certification Kit in **Windows PowerShell → Run as administrator** while signed
in to Windows. The report should show `Overall: PASS` and `Partial run: FALSE`.

```powershell
Set-Location -LiteralPath 'C:\Users\preetamshenoy\Programming\TestProof Studio'
$appcert = 'C:\Program Files (x86)\Windows Kits\10\App Certification Kit\appcert.exe'
$msix = (Resolve-Path -LiteralPath 'AppPackages\PreetamShenoy.TestProofStudio_1.0.0.0_x64.msix').Path
$report = Join-Path (Get-Location).Path 'AppPackages\wack-report-store-x64.xml'
Start-Process -FilePath $appcert -ArgumentList 'reset' -WindowStyle Hidden -Wait
$test = Start-Process -FilePath $appcert -ArgumentList "test -appxpackagepath `"$msix`" -reportoutputpath `"$report`"" -WindowStyle Hidden -Wait -PassThru
if ($test.ExitCode -eq 1) {
    Start-Process -FilePath $appcert -ArgumentList "finalizereport -reportfilepath `"$report`"" -WindowStyle Hidden -Wait
}
if (Test-Path -LiteralPath $report) {
    $result = ([xml](Get-Content -LiteralPath $report -Raw)).REPORT
    "Overall: $($result.OVERALL_RESULT)   Partial run: $($result.PARTIAL_RUN)"
}
```

The earlier Store package built with runtime 10.0.3 is archived in `AppPackages\Precheck`.
Use only the canonical rebuilt file for the upload.

## 4. Partner Center answers

**Pricing and availability** USD 0, all worldwide markets, public audience and discoverable.
App-managed trial and offline keys. No Microsoft Store add-on or Store-managed trial.

**Properties** Productivity. Personal information Yes. Product, privacy and support URLs
from section 1. Standard product declarations. Windows x64 desktop minimum per section 2.

**Age ratings** Select All Other App Types. This is a productivity utility with no ads, online
interaction or in-app checkout. An existing offline key unlocks more steps. Review the
purchase question against this behavior and accept the IARC terms as the publisher.

**Packages** Use the verified 1.0.0.0 x64 MSIX from section 3. Wait for Validated.
Keep Windows 10/11 Desktop as the supported family.

**Store listing** TestProof Studio. Copyright © 2026 Preetam Shenoy. Developed by
Preetam Shenoy.

**Short description** Capture and annotate screenshots, record QA and UAT verdicts, and export evidence to Excel, PDF, Word or ZIP.

**Description**

TestProof Studio helps QA and user acceptance testing (UAT) teams keep test steps, results and screenshot evidence together. Import an .xlsx test workbook, map its columns, and work through the steps in order. Capture an active window, screen region or display, then add notes, callouts, arrows, highlights, blur or redaction.

Write verdicts, notes and evidence links into an exported copy of the workbook. Create PDF and editable Word reports, or a ZIP evidence bundle with a SHA-256 manifest. Sessions and original captures are stored locally so you can resume work without an app account.

The included sample workbook lets you try the workflow. The free download supports execution and export for the first 10 test steps in a workbook. Additional steps require a valid offline license key. The desktop app does not send workbook or screenshot data to the publisher.

**Product features**

1. Import .xlsx test workbooks and map the columns used by your team.
2. Capture an active window, a screen region or a full display.
3. Assign screenshots to individual test steps.
4. Add arrows, text, highlights, blur and solid redaction to screenshots.
5. Record Pass, Fail or Blocked results, actual results and tester notes.
6. Save sessions locally and recover your last working step.
7. Export an updated workbook, PDF report, editable Word report or ZIP evidence bundle.

**Keywords** UAT, QA evidence, screenshot annotation, test evidence, spreadsheet test cases,
test execution, evidence report.

**Restricted capability explanation**

> runFullTrust is required to run the WPF desktop app. TestProof Studio uses Windows Graphics Capture and GDI to capture user-selected screen content, registers a global capture shortcut, and opens and exports local workbooks and evidence. The app makes no network requests. Microsoft Store handles download and updates.

**Notes for certification**

1. Launch the app. No application account or sign-in is required.
2. Select **Sample** to load the included test workbook.
3. Select a step and capture a window or screen region containing sample data.
4. Select the screenshot, add an annotation and mark the step Pass, Fail or Blocked.
5. Select **Export** and choose a local folder for the workbook, reports and evidence ZIP.

The sample workbook fits within the app's trial. The desktop app makes no app-level
network requests. Windows handles Store delivery and updates.

**Submission Options** Manual publishing hold, **Don't publish this submission until I select Publish now**.
Partner Center currently directs the notes to **Supplemental info → Additional Testing Information**.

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
| 2026-12-04 | Codex | Partner Center draft | Verified the live product identity and Store ID. Started Submission 1 (`1152921505702597975`) and saved the manual publishing hold. |
| 2026-12-04 | Publisher and Codex | Pricing | Publisher approved free download, worldwide markets, existing offline keys and Preetam Shenoy as Developed by. Partner Center marked Pricing and availability Complete. |
| 2026-12-04 | Publisher and Codex | Privacy and support | Publisher approved public hosting. GitHub Pages deployed `3c052e4`. Verified HTTP 200 and exact content for the three approved pages. |
| 2026-12-04 | Codex | Properties | Saved Productivity, Yes for personal information, and the verified website, privacy and support URLs. Partner Center marked Properties Complete. |
| 2026-12-04 | Codex | Patched MSIX | Built from tracked `beaf95f` with SDK `10.0.404` and runtime `10.0.15`. 21/21 tests passed. Validated the local package against the live product identity. |
| 2026-12-04 | Codex | Listing and notes screens | Store listings showed “We’ll display languages here after you upload packages.” Submission Options directs “Notes for certification” to Additional Testing Information. Both fields await completion. |

## Known gaps and next actions

1. Run the Certification Kit from an elevated Windows PowerShell window using section 3. Test the rebuilt Store-identity app and capture sample-only PNGs at 1366 × 768 or larger. The earlier development registration needs to be updated for this smoke test.
2. Open **TestProof Studio → Submission 1 → Packages** and upload the canonical rebuilt MSIX. Wait for **Validated**. Complete **Age ratings** and accept the IARC terms as the publisher.
3. Fill the five Store listings after the upload exposes the package languages. Review the localization drafts and use the sample-only screenshots. Complete the capability explanation and certification notes.
4. Review the complete draft and confirm **Submit for certification**. After certification, use **Publish now** at the intended release time.
5. Record the USPTO and WIPO manual trademark-search results separately after checking the exact reserved name. Neither database result was verified in this session.
