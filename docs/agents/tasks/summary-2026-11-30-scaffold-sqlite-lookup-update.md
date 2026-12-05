# SQLite lookup scaffold updates

- Generated replayable SQLite lookup registration scripts for new and existing virtual lookups.
- Lookup scaffolding already registered metadata in the current database. It now generates a SQLite insert that skips a duplicate code and terminates SQLite inserts and updates so the dated script can hold successive registrations. SQL Server output and the live save path retain their prior behavior.
- The regression exercises standard lookup generation for one existing and one new lookup in a disposable SQLite source. It applies the actual generated SQL with the framework runner to a second disposable SQLite database, checks labels with punctuation, and confirms a subsequent replay leaves a downstream edit to the inserted lookup intact. The original replay failed near `IF`.
- The scoped Fast generator/update checks passed 32 tests and the final SQLite-enabled Fast suite passed all 1,137 tests. Default and SQLite-enabled app builds passed with zero warnings and errors. The real `database-init` and `scaffold controller DemoDicts --type lookup` CLI paths passed for new, existing, and new registrations in a disposable copy.
- No live SQL Server or MySQL database was used. Existing generated scripts are outside this change.
