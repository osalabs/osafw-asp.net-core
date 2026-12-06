# Accessible pagination controls

- Named standard classic and Vue pagination controls and exposed the current page to assistive technology.
- Translate Previous Page, Next Page, and Page Size through the existing ParsePage language path. Mark the current numbered link with aria-current. Preserve pager links, events, and layout.
- Both classic templates and the real Vue component failed their Chromium accessible-name checks before the change and passed after it. The full Browser profile had 114 passes and one report-email fixture navigation timeout in code this change does not touch. A focused retry passed all three pagination cases and the report-email case.
- Local review checked the rendered link destinations, existing Vue callback bindings, and conditional current-page state. Verification used Chromium accessibility selectors. A physical screen reader and other browsers were not exercised.
