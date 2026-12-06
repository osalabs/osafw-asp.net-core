# Scaffold demo template source preservation

- Prevented controller scaffolding from copying over, into, or above its selected demo template source.
- Developer Tools and the CLI share the normalized path check before template deletion, copying, or rewriting. Existing disjoint destinations still support replacement. A combined `scaffold crud` run can write the model before reaching this controller check.
- The original generator accepted an ordinary same-directory destination in a disposable copy. After the change, tests rejected equal, parent, and child destinations and confirmed the source controller, configuration, sentinel, and menu remained intact. Normal Dynamic generation and forced Vue replacement passed against separate destinations.
- All 48 focused generator and CLI tests passed. The full Fast profile passed 1,140 tests and the default app rebuild completed cleanly. The fixtures used isolated template copies and a test menu store. Verification covered ordinary lexical directory paths.
