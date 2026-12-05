# Accessible classic radio groups

- Associated classic Dynamic radio and Yes/No choices with their field labels.
- The standard templates wrap each set of choices in a group named with the configured field label. Option names, native keyboard navigation, checked values, and posted field names use the existing controls.
- Both Chromium cases failed the accessible group name check on the base revision. Both passed after the change and verified Arrow Right selects the next option. All 11 usability browser tests passed.
- Local review checked the stock groups and existing inline-choice classes. Other browsers and copied-app CSS overrides were not exercised.
