# Classic Markdown paste

- Fixed conversion of pasted formatted HTML fragments in the classic Markdown editor.
- The existing Turndown conversion receives the body of a clipboard HTML document or the original HTML fragment. Insertion, editor change notification, and preview settings continue through the existing paths.
- In Chromium, the full-document case passed and the standalone fragment failed before the fix. Both cases passed afterward, with all 11 tests in the usability browser group passing. The fixture used the rendered editor and repository assets with injected clipboard events.
- Browser testing used Chromium. Native system clipboard gestures and copied-app editor overrides were not exercised.
