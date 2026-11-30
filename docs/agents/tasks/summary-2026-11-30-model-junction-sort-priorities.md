# Order checked junction choices by priority

- Priority-enabled junction fields show checked entries first, in integer priority order. The sorter accepts both database-row links and framework dictionary links, preserves their order on ties, and keeps unprioritized sorting.
- The focused Fast junction cases reproduced the list route ignoring stored priorities and the dictionary path failing on mixed checked and unchecked values (run `f22363686f8d4ef99f6009dbe269acfa`, 1/3). All three passed after the change (run `9dae90e344144d678b12edbf5827b5ee`).
- The Fast selection for `FwModel` and `FwControllersModelTests` passed all 25 tests (run `bfba8474417e460885661c58f981c0ba`). The list route used an in-memory database fixture with actual `DBRow` values.
