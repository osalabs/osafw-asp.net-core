# In-app feedback

## Outcome

Signed-in members can open Feedback beside the account menu in Classic and Vue when the application enables it. The composer captures the current viewport and supports pen, circle, text, redaction, undo, and screenshot removal. The microphone starts with browser permission. Users can edit the transcript, type instead, or ask AI a follow-up question before submitting.

The app reuses the existing OpenAI Site Settings for transcription, discussion, and task drafting. The configured receiver gets the original conversation, task brief or original user text, and optional annotated PNG. An unchanged retry reuses its prepared report and idempotency key. The receiver owns project assignment and duplicate suppression. The opt-in settings and proposed WorkDone Pro contract are in [the feedback guide](../../feedback.md).

## Verification and review

- Default and SQLite-enabled application builds completed in isolated output directories with zero warnings or errors. `pwsh -NoProfile -File scripts/test.ps1` passed 1,143 tests. The retained route tests cover disabled and anonymous users, GET, missing and mismatched body tokens, a noncanonical route alias, and valid access with an unconfigured receiver.
- Chromium exercised the Classic Demo Dynamic edit form using a disposable SQLite app. Confirmed the cropped viewport and private-element mask, pen, circle, text, undo and redaction, cleanup on Cancel, transcript editing, AI follow-up, and an unsuccessful delivery followed by an identical retry. The receiver verified the annotated PNG and the absence of audio or separately serialized screenshot labels.
- Chromium also exercised the mobile Vue page with microphone permission denied. The dialog fit the available viewport, and a text-only report with a generated draft reached the receiver after screenshot removal.
- Independent review identified a metadata leak for visually redacted screenshot labels. The submitted JSON and OpenAI prompts now omit screenshot labels, which remain in the composited image. Browser and receiver checks verified the repair. The review also checked the route limit, teardown, and retry behavior.
- Local verification used a loopback receiver, synthetic microphone input and mocked successful AI responses. The real AI routes exercised the missing-configuration fallback. Live OpenAI behavior and acceptance by WorkDone Pro remain unverified.
