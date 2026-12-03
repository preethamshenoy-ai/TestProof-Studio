# TestProof Studio

Offline Windows QA & UAT screenshot evidence workbench built on **.NET 10**, **WPF**, **Windows Graphics Capture**, **ClosedXML**, **SQLite**, **OpenXML (Word)**, and **PDFsharp**.

## Features (v1.0)
- **Excel Import & Column Mapping**: Inspects client `.xlsx` workbooks, auto-detects headers, maps Test Case ID, Title, Step #, Step Description, Expected Result, and round-trip output columns.
- **True Excel Round-Trip**: Writes Pass/Fail/Blocked status, Actual Result, Tester Notes, Timestamp, Tester ID, and hyperlinked Evidence Refs back into the client's original workbook while preserving existing sheets and formulas—plus embeds screenshots into a dedicated `TestProof Evidence` worksheet.
- **Global Capture Hotkey & Floating HUD**: Captures active windows via Windows Graphics Capture (`Windows.Graphics.Capture`) with GDI fallback, screen region snipping, or full-display capture (`Ctrl+Shift+S` by default).
- **Annotation, Blur & Redaction**: Select, Arrow, Rectangle, Ellipse, Numbered Step Badges, Highlight, Text Callout, Freehand Pen, Pixel Blur, and Solid Redaction—plus optional Timestamp/Window Title/Tester ID metadata footer.
- **Multi-Format Export**: Filled-in `.xlsx`, executive `.pdf` sign-off report, editable `.docx` evidence pack, and `.zip` bundle with organized PNGs and a SHA-256 `manifest.json`.
- **100% Offline SQLite Storage & Recovery**: Auto-saves every step, capture, and annotation stroke in `%LocalAppData%\TestProofStudio\testproof.db` with automatic session recovery on launch.
- **Trial & Licensing**: Free trial up to 10 test cases; offline signed keys for Founding ($49), Single ($79), and 5-Seat Team ($299).

## Project Structure
- `src/TestProofStudio.Core` — Models, SQLite repository, Excel round-trip, AnnotationRenderer, PDF/Word/ZIP exporters, Licensing
- `src/TestProofStudio.App` — WPF Studio, Windows Graphics Capture engine, Global Hotkey manager, Region selector, Floating HUD, Dialogs
- `tests/TestProofStudio.Tests` — xUnit integration & unit tests
- `packaging/Package.appxmanifest` & `scripts/build-msix.ps1` — MSIX Store & direct-distribution packaging
- `website/` — Astro static landing page with Paddle checkout integration

## Build, Test & Package
```powershell
# Run all automated tests
dotnet test --no-restore

# Build self-contained release & MSIX installer
powershell -ExecutionPolicy Bypass -File scripts\build-msix.ps1
```
