# TestProof Studio Microsoft Store listing

## Description

TestProof Studio helps Windows QA and UAT teams turn test steps and screenshots into evidence packs. Import an Excel workbook, map its columns, and execute the test steps in order. Capture an active window, screen region or display and add notes, callouts, arrows, blur or redaction before exporting evidence.

Write verdicts, notes and evidence links into an exported copy of the workbook. Create PDF or editable Word reports and a ZIP evidence bundle with SHA-256 image hashes. The app saves sessions on your PC so you can resume testing without a cloud account.

The included sample workbook lets you try the workflow. Trial mode supports execution and export for the first 10 test steps per workbook. An offline license key unlocks additional steps.

## Features

- Import Excel test workbooks with configurable column mapping.
- Capture screenshots with a global hotkey and assign them to test steps.
- Annotate screenshots with arrows, callouts, highlights, blur and redaction.
- Record pass, fail and blocked verdicts and recover saved sessions.
- Export XLSX, PDF, DOCX and ZIP evidence packs.

## Search terms

UAT, QA evidence, screenshot annotation, test evidence, Excel test cases, test execution, evidence report

## Notes for certification

1. Start TestProof Studio and select **Sample** in the top toolbar to load the included workbook.
2. Select a test step. Open a separate window with sample content and press **Ctrl+Shift+S** to capture that window. You can also use the region capture button in Studio.
3. Select a screenshot in the evidence panel, use the annotation toolbar, and choose a test verdict.
4. Select **Export** and choose a folder for the generated workbook, reports and evidence ZIP.

The bundled sample fits within the trial. The app runs offline and requires no sign-in to exercise this workflow. The package uses the `runFullTrust` capability for its WPF desktop process and Windows capture and global hotkey APIs.

## Partner Center fields

- Suggested category is Productivity. Confirm pricing, availability and age ratings in Partner Center.
- Publish the app privacy policy at a public HTTPS URL and use that URL in the submission. The web project includes the source at `website/src/pages/privacy.astro`.
- Use the package identity assigned by Partner Center and a Microsoft Store screenshot from the tested build.
