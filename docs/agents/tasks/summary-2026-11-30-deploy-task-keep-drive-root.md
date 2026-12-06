# Preserve absolute root paths in deployment task setup

- `Get-FullSetupPath` preserves drive and UNC share roots for the scheduled task working directory. Ordinary directory paths still have trailing separators trimmed.
- A temporary PowerShell probe parsed the setup script and invoked only the `Get-FullSetupPath` function. Three of six drive and UNC path examples failed before the fix. All six passed afterward in Windows PowerShell `5.1.26100.9818` and PowerShell `7.6.9`.
- The probe used path strings with no filesystem lookup for the UNC examples. Scheduler and deployment execution were outside the verification scope.
