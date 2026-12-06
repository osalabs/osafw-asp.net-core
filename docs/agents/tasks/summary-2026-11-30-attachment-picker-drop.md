# Classic attachment picker file drop

## Outcome and accepted scope

The Classic attachment selection modal accepts one dropped file anywhere in its content and feeds it into the existing native `file1` change handler. The upload control advertises this option. One namespaced delegated binding belongs to the existing modal root, so category content replacement retains the behavior and repeated setup does not accumulate drop handlers. Text drops and file drops on other forms are ignored; multiple files are rejected with feedback; drops while the current rendered picker shows an upload in progress do not replace the pending file or submit again.

This is the Classic modal portion of the attachment drop request, not Vue attachment selection or a new upload implementation. The primary explicitly limited the pending guard to the current rendered picker's existing status, preserving category reload behavior rather than adding another upload state owner. Category reload during an in-flight upload remains outside the new coverage.

The multipart form, endpoint, XSS/session field, selected category, cookie behavior, selection event, keyboard file chooser, and existing-upload selection are preserved. `select/onload.js` is unchanged, keeping the separate upload-retry improvement independent. Actual consumers remain `common/att.html` and the Markdown editor's `modal_att_open` callback. No server/storage/schema contract, breaking upgrade, or copied-application handover change was introduced.

## Verification

- Baseline: the keyboard/native chooser and existing-selection control passed before implementation. The single-file dragover was not accepted and a multiple-file drop had no modal handler; the focused browser checks failed at those missing behaviors before the runtime edit.
- Passed: `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~AttachmentPickerDropBrowserTests'`; build/restore succeeded with zero warnings/errors, 3 tests executed and passed, none unavailable. Final ignored results: `artifacts/test-runs/e0d31e087fc34552b7a2bbf019cd3ccb/Browser/results.trx`.
- The fixture renders the actual modal and content templates, opens through `modal_att_open`, loads the unchanged onload script through the category request path, and uses the real jQuery Form plugin. Browser-native `DataTransfer`/`DragEvent` objects reach the delegated drop handler and normal multipart upload.
- Positive coverage: successful selection after one dropped file; changed category retained after content reload; repeated binding; POST endpoint, multipart boundary/file bytes, XSS field, mode, selected category, and cookie; keyboard Enter opens the single-file chooser and its file uploads; existing-upload selection still emits the expected payload and dismisses the modal.
- Negative coverage: unrelated text drag/drop, a file dropped on another form, multiple files, and a further single-file drop while an intercepted upload is pending. These do not cause another upload or replace the pending input.
- Prerequisites: restored frontend libraries supplied through process-local `FW_BROWSER_ASSETS_ROOT`; the repository-pinned Playwright 1.64.0 Chromium headless shell revision 1248 reused read-only through process-local `PLAYWRIGHT_BROWSERS_PATH`. No browser installation/cache mutation was needed for this task.
- Passed: strict UTF-8 without BOM/CRLF and explicit Git whitespace checks for all five task files, final diff/untracked-file inspection, and `git diff --exit-code -- osafw-app/App_Data/template/admin/att/select/onload.js`.
- Local second pass consulted `code_reviewer.md`, consumer-contract and security-boundary overlays; no blocking findings. Final independent review/integration remains with the primary.

## Limits and retained artifacts

Requests are fulfilled or aborted at a disposable fixture origin; no live authenticated server, configured database, or real upload destination was used. Error presentation and Bootstrap dismissal are observed through fixture adapters. Browser events use in-memory test files; OS desktop drag gestures and other browsers remain unverified. Existing category-reload-during-upload behavior and upload-failure recovery are outside this additive drop packet. The task-owned ignored test output remains available; the reused browser runtime belongs to the separate retry task. No commit, push, PR, or external write was performed.
