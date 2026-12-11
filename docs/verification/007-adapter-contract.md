# 007 — Adapter contract verification

- `dotnet restore PrivacyPipe.slnx` generated the two new lock files; `dotnet restore PrivacyPipe.slnx --locked-mode` passed.
- `dotnet build PrivacyPipe.slnx -c Release --no-restore`: initial compile found a shadowed version type; qualified System.Version and reran, 0 warnings/errors.
- `dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter 'TestCategory!=Integration'`: 27/27 units passed; four new tests cover candidate/no-record/blocked/missing results, redaction, unsupported plan, exact version/second registration, non-fictional rejection, cancellation and bounded contract validation.
- `unshare --user --map-root-user --net bash -c 'set -e; ip link set lo up; dotnet test tests/PrivacyPipe.Brokers.Tests/PrivacyPipe.Brokers.Tests.csproj -c Release --no-build --no-restore'`: all 4 passed with no external route; VSTest temporary-artifacts fallback diagnostic, exit 0.
- `dotnet format PrivacyPipe.slnx --verify-no-changes --no-restore`, `git diff --check`: passed. No database/schema changes; integration regression passed in 006 and will run again in 009. No network or outbound actions available.
