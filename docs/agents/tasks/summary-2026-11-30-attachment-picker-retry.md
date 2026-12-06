# Attachment picker upload retry

## Outcome and scope

The attachment picker restores its upload label and hides its spinner after every completed upload attempt. JSON application errors and HTTP/network failures display feedback and leave the picker open; clearing the native file input permits selecting the same file again. Uploading status begins only after the existing file validation passes.

The existing multipart form, endpoint, XSS field, cookie behavior, selection event payload, and successful modal dismissal remain intact. No server, attachment persistence, drag/drop, or public API changes were made. This is public-framework maintenance, with no breaking upgrade or copied-application handover change.

## Verification

- Baseline: the rendered picker and real jQuery Form plugin reproduced the stuck status after JSON rejection and missing feedback after HTTP 503/network abort. The successful-upload and existing-selection control passed separately before the runtime edit.
- Passed: `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~AttachmentPickerBrowserTests'`; build/restore succeeded with zero warnings/errors, 4 tests executed and passed, none unavailable. Final results: `artifacts/test-runs/519123e714774c5b8d94900c866a8904/Browser/results.trx` (ignored).
- Coverage: each failure leaves the picker open without selection, restores status, clears the input, and permits the same file to succeed on a second attempt. Intercepted browser requests retain POST, the original endpoint, multipart content/file bytes, the session-rendered XSS field, `mode=select`, and the browser cookie. Controls preserve immediate upload success, existing-upload selection payload/dismissal, and idle status for an empty file selection.
- Prerequisites: restored frontend libraries supplied through process-local `FW_BROWSER_ASSETS_ROOT`; repository-pinned Playwright 1.64.0 Chromium headless shell revision 1248 installed under ignored `artifacts/assistant_attachment-picker-retry/browsers` and selected through process-local `PLAYWRIGHT_BROWSERS_PATH`. No shared browser cache was changed.
- Passed: scoped strict UTF-8 without BOM/CRLF and Git whitespace checks for the runtime, browser fixture, summary, and index. Final task diff and task-owned untracked files inspected.
- Review: deliberate local second pass using `code_reviewer.md` and the consumer-contract overlay; no blocking findings. The runtime change is localized recovery behavior with unchanged request and selection interfaces. The primary retains final integration/review ownership.

## Limits and retained artifacts

The fixture renders the production picker and uses its real change/submit/AJAX path, intercepting requests at a disposable test origin and aborting other requests to that origin. It substitutes modal dismissal and error presentation observers; no live authenticated application server or configured database was exercised. Native OS chooser UI, other browsers, actual server persistence, and drag/drop remain outside this packet. Task-owned browser runtime and test results remain ignored for reproducibility; no commit, push, PR, or publication was performed.
