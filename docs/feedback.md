# In-app feedback

Enable the feedback composer on authenticated application pages to let members describe a defect or request a change. **Feedback** appears above the account menu in the Classic and Vue sidebars. It captures the visible browser viewport, including the current state of supported form controls. Users can draw, circle, label, redact, undo, or remove the image. The capture reconstructs the page from its DOM, so some CSS, embedded content, and cross-origin images may be absent. [html2canvas rendering limitations](https://html2canvas.hertzen.com/documentation)

The microphone starts when the browser grants access and stops when a user asks AI, submits, cancels, or reaches two minutes. **Stop & transcribe** puts the transcript in the editable description. **Ask AI** adds a follow-up question or confirms the request is ready. A user can type at any time. **Submit feedback** prepares a short task brief and sends the report. If preparation fails, the receiver still gets the user's words. The success toast indicates the receiver acknowledged the report.

## Configuration

Add these keys to the deployment's `appSettings` section or set the corresponding `appSettings__` environment variables.

| Key | Purpose |
| --- | --- |
| `APP_FEEDBACK_ENABLED` | Enables Feedback for signed-in members. Defaults to false. |
| `APP_FEEDBACK_URL` | Server-side receiver URL. Use HTTPS with no embedded credentials, query string, or fragment. HTTP loopback is accepted in framework development mode for local testing. |
| `APP_FEEDBACK_PROJECT` | Project identifier passed to the receiver. |
| `APP_FEEDBACK_CONTEXT` | Optional application terminology and developer context for follow-up questions and drafting. Keep it free of credentials. |
| `APP_FEEDBACK_TRANSCRIPTION_MODEL` | Optional OpenAI transcription model. Defaults to `gpt-4o-mini-transcribe`. |

Set `AppFeedback__BearerToken` through the deployment's secret configuration when the receiver requires a bearer token. This is a top-level configuration section outside `appSettings`. The composer reuses the encrypted Site Settings `OPENAI_API_KEY` and `ASSISTANT_MODEL` for drafting and discussion. Enable microphone permission for the application's secure origin. Restore the pinned browser capture asset with the project's normal LibMan build.

Audio goes to OpenAI for transcription. OpenAI receives written or transcribed feedback, the application name, page title and path, and any configured application context when it drafts a report or answers a question. Screenshot pixels go only to the configured feedback receiver. The capture hides password, one-time-code and payment-autofill fields. Add `data-feedback-private` to app-specific sensitive elements. Users can redact additional areas or remove the screenshot before sending. Cancel discards the draft and stops the mic. Any content already processed by OpenAI remains subject to the application's OpenAI data handling terms.

## Receiver contract

The app POSTs `multipart/form-data` from the server. The `feedback` part contains JSON. An optional `screenshot` part contains `image/png` as `feedback.png`, with annotations and redactions composited into the pixels.

| JSON field | Value |
| --- | --- |
| `submission_id` | UUID matching the `Idempotency-Key` request header. |
| `project` | Server-configured project identifier. |
| `reporter_id` | Signed-in user's numeric ID in the source application. |
| `page_path`, `page_title` | Page context. The path excludes the query string and fragment. |
| `title`, `description` | Task brief or the original user text when AI drafting is unavailable. |
| `conversation` | Ordered `{ role, text }` turns with `user` or `assistant` roles. |

The WorkDone Pro receiver should create or find the task for this project and assign it according to its project configuration. Return a 2xx status when the report is accepted. Handle duplicate keys within the project as successful replays so a timeout followed by a retry cannot create a second task. The app retains an unchanged failed draft and its submission ID until it is sent, edited, or canceled. Treat all text and uploaded bytes as untrusted and process the PNG with the receiver's normal attachment validation. This contract can be tested with a local receiver while WorkDone Pro support is being implemented.
