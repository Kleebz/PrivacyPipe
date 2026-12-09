# 001 — Foundation verification

Historical verification from before the PrivacyPipe rename; commands and project names are retained as originally executed.

Commands run from the root using the pinned SDK (`PATH="$PWD/.dotnet:$PATH"`, telemetry opted out):

| Command/check | Actual result |
|---|---|
| `dotnet --version` | 10.0.405 |
| `dotnet restore DeleteMe.slnx` | Generated both lock files |
| `dotnet restore DeleteMe.slnx --locked-mode` | Passed |
| `dotnet build DeleteMe.slnx -c Release --no-restore` | Passed; 0 warnings, 0 errors |
| `dotnet test DeleteMe.slnx -c Release --no-build --no-restore` | Passed; 2/2, no skips |
| `dotnet format DeleteMe.slnx --verify-no-changes --no-restore` | Passed |
| Clean source-only snapshot, fresh NuGet caches; same locked restore/build/test/format commands | All passed; 2/2 tests. Fresh source verified; no checkout needed for the new repository. |
| In snapshot, change expected product name to `IntentionallyWrong`; `dotnet test DeleteMe.slnx -c Release --no-restore` | Expected assertion failure; exit 1, 1 failed/1 passed. Restored expectation and reran: 2/2 passed. |
| `dotnet list DeleteMe.slnx package --vulnerable --include-transitive` | No vulnerable packages reported by configured sources |
| `unshare --user --map-root-user --net bash -c 'set -e; ip link set lo up; dotnet build DeleteMe.slnx -c Release --no-restore --no-incremental; dotnet test DeleteMe.slnx -c Release --no-build --no-restore; dotnet format DeleteMe.slnx --verify-no-changes --no-restore'` | Passed with no external network routes (2/2 tests). Initial attempt without loopback was cancelled because VSTest requires local IPC. Retry exited 0 with a VSTest temporary-artifacts diagnostic. |
| `git check-ignore` on sample secret, data, SDK and build paths | Ignored; lock files eligible for tracking |
| Review new files and candidate source/documents for scope, side effects and common credential/PII patterns | No findings; no personal data or real secrets added. Pattern scan is not a guarantee. |

No regression suite existed before 001. Other OS/CI runners are unverified; no external app services or AI are needed. Local Git initialized with empty history and no remote.

Reviewed and approved by the operator when authorizing the continuation into item 002.
