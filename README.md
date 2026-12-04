# TestProof Studio

Offline Windows QA & UAT screenshot evidence workbench built on **.NET 10**, **WPF**, **Windows Graphics Capture**, **ClosedXML**, **SQLite**, **OpenXML (Word)**, and **PDFsharp**.

## Features (v1.0)
- **Excel Import & Column Mapping**: Inspects client `.xlsx` workbooks, auto-detects headers, maps Test Case ID, Title, Step #, Step Description, Expected Result, and round-trip output columns.
- **True Excel Round-Trip**: Writes Pass/Fail/Blocked status, Actual Result, Tester Notes, Timestamp, Tester ID, and hyperlinked Evidence Refs back into the client's original workbook while preserving existing sheets and formulas—plus embeds screenshots into a dedicated `TestProof Evidence` worksheet.
- **Global Capture Hotkey & Floating HUD**: Captures active windows via Windows Graphics Capture (`Windows.Graphics.Capture`) with GDI fallback, screen region snipping, or full-display capture (`Ctrl+Shift+S` by default).
- **Annotation, Blur & Redaction**: Select, Arrow, Rectangle, Ellipse, Numbered Step Badges, Highlight, Text Callout, Freehand Pen, Pixel Blur, and Solid Redaction—plus optional Timestamp/Window Title/Tester ID metadata footer.
- **Multi-Format Export**: Filled-in `.xlsx`, executive `.pdf` sign-off report, editable `.docx` evidence pack, and `.zip` bundle with organized PNGs and a SHA-256 `manifest.json`.
- **100% Offline SQLite Storage & Recovery**: Auto-saves every step, capture, and annotation stroke in `%LocalAppData%\TestProofStudio\testproof.db` with automatic session recovery on launch.
- **Trial & Licensing**: Free trial for the first 10 test steps per workbook, with offline license activation for additional steps.

## Project Structure
- `src/TestProofStudio.Core` — Models, SQLite repository, Excel round-trip, AnnotationRenderer, PDF/Word/ZIP exporters, Licensing
- `src/TestProofStudio.App` — WPF Studio, Windows Graphics Capture engine, Global Hotkey manager, Region selector, Floating HUD, Dialogs
- `tests/TestProofStudio.Tests` — xUnit integration & unit tests
- `packaging/Package.appxmanifest` & `scripts/build-msix.ps1` — Windows x64 MSIX packaging
- `website/` — Astro landing page with a Paddle checkout scaffold
- `STORE-UPLOAD-PROCEDURE.md` — current Microsoft Store readiness record and remaining publisher actions

## Build, Test & Package

Use the latest serviced .NET 10 SDK on Windows so the self-contained package includes its patched runtime. If multiple SDK installations are available, pass `-DotNetPath 'C:\Program Files\dotnet\dotnet.exe'` to select the desired executable. MSIX packaging also requires MakeAppx from the Windows SDK.

```powershell
# Restore and run the automated tests with dependency auditing enabled
dotnet test -p:NuGetAudit=true -p:NuGetAuditMode=all

# Build a self-contained x64 package for local Windows 11 testing
powershell -ExecutionPolicy Bypass -File scripts\build-msix.ps1
```

The local build includes the .NET Desktop Runtime and writes `AppPackages\TestProofStudio_1.0.0.0_x64_local.msix`. Its publisher includes the Windows unsigned-package marker. Use an elevated PowerShell session to install it on a test machine. [Microsoft's unsigned MSIX instructions](https://learn.microsoft.com/windows/msix/package/unsigned-package)

```powershell
Add-AppxPackage -Path '.\AppPackages\TestProofStudio_1.0.0.0_x64_local.msix' -AllowUnsigned
```

## Microsoft Store Package

Reserve **TestProof Studio** in Partner Center. On its **Product identity** page, copy the exact package name, publisher and publisher display name into the three script arguments below. The manifest's app display name is **TestProof Studio**. [Microsoft's product identity instructions](https://learn.microsoft.com/windows/apps/publish/view-app-identity-details)

```powershell
.\scripts\build-msix.ps1 -PackageVersion '1.0.0.0' `
    -PackageName '<Package/Identity/Name>' `
    -Publisher '<Package/Identity/Publisher>' `
    -PublisherDisplayName '<Package/Properties/PublisherDisplayName>'
```

The Store package is written to `AppPackages\<PackageName>_<PackageVersion>_x64.msix`. For updates, increase the package version and keep its fourth component at zero. The script preserves any existing package at the output path. [Microsoft's package requirements](https://learn.microsoft.com/windows/apps/publish/publish-your-app/msix/app-package-requirements)

Smoke-test the app on Windows and run the Windows App Certification Kit before uploading the Store package to the Partner Center submission. Microsoft signs the package for Store distribution. [Microsoft's MSIX readiness checklist](https://learn.microsoft.com/windows/apps/publish/store-readiness-checklist)
