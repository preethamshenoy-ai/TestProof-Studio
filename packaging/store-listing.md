# TestProof Studio Microsoft Store listing draft

The English copy below is a factual draft. Confirm the commercial model, reserved name and
publisher fields in Partner Center before submitting. Machine-translated listing drafts are in
`docs/store-listing-translations.md`; a native speaker must review each translation.

## Description

TestProof Studio helps QA and user acceptance testing (UAT) teams keep test steps, results and screenshot evidence together. Import an `.xlsx` test workbook, map its columns, and work through the steps in order. Capture an active window, screen region or display, then add notes, callouts, arrows, highlights, blur or redaction.

Write verdicts, notes and evidence links into an exported copy of the workbook. Create PDF and editable Word reports, or a ZIP evidence bundle with a SHA-256 manifest. Sessions and original captures are stored locally so you can resume work without an app account.

The included sample workbook lets you try the workflow. The trial supports execution and export for the first 10 test steps in a workbook. Additional steps require a valid offline license key. The desktop app does not send workbook or screenshot data to the publisher.

## Product features

1. Import `.xlsx` test workbooks and map the columns used by your team.
2. Capture an active window, a screen region or a full display.
3. Assign screenshots to individual test steps.
4. Add arrows, text, highlights, blur and solid redaction to screenshots.
5. Record Pass, Fail or Blocked results, actual results and tester notes.
6. Save sessions locally and recover your last working step.
7. Export an updated workbook, PDF report, editable Word report or ZIP evidence bundle.

## Search terms

UAT, QA evidence, screenshot annotation, test evidence, spreadsheet test cases, test execution, evidence report

## Notes for certification

1. Launch the app; no app account or sign-in is required.
2. Select **Sample** to load the included test workbook.
3. Select a step and capture a window or screen region containing sample content only.
4. Select the screenshot, add an annotation, and mark the step Pass, Fail or Blocked.
5. Select **Export** and choose a local folder for the workbook, reports and evidence ZIP.

The sample workbook fits within the trial. The desktop app makes no app-level network requests. Windows handles Store delivery and updates. The MSIX uses the `runFullTrust` capability for its WPF desktop process, Windows screen capture, global hotkey and local file workflows.

## Partner Center fields

- Suggested category: Productivity; publisher to confirm.
- Copyright: `© 2026 Preetam Shenoy`.
- Developed by: publisher to confirm.
- Pricing and availability: publisher decision required. Current app UI documents one-time offline licenses; the website's Paddle checkout is still an unconfigured scaffold.
- Personal information declaration: Yes. User-selected screenshots, window titles, tester IDs, workbook data and execution notes can contain personal information.
- Privacy and support pages: local drafts at `/privacy/` and `/support/`; do not enter their URLs until deployed publicly and each returns HTTP 200.
- Reserved product name: `TestProof Studio` (Partner Center reservation date: 2026-12-04; publisher trademark search remains pending).
- Package identity: `PreetamShenoy.TestProofStudio`.
- Store ID: `9PDMC229L6QQ`.
- Package Family Name: `PreetamShenoy.TestProofStudio_2rp36cd9831vm`.
- Package publisher: `CN=9EB9AD0D-A7E1-41FE-9350-58CBA5BDD1DC`; PublisherDisplayName: `Preetam Shenoy`.
- Age rating: publisher completes the IARC questionnaire and accepts its terms.
- Screenshot: capture the tested installed app using sample data only; no real client workbooks or personal information.
- Package notes: include only the app's MSIX, not any dependencies directory.
