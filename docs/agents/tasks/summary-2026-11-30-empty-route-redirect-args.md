# Internal redirects without arguments

## Outcome

- Page state can dispatch a no-ID action through `_route_redirect` without indexing an empty argument array.
- An empty array clears the previous ID and parameters. Supplied arguments and the direct-call convention for null arguments retain their behavior.

## Verification

- The baseline public parser test threw an index exception when arguments were omitted. A supplied-argument control passed.
- `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~FwParserIsolationTests|FullyQualifiedName~FwReportScheduleSqliteTests'` passed 31 tests. The parser regression dispatches an existing controller action and checks the new route state and rendered ID.
