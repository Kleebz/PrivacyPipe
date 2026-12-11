# 032 verification

- `scripts/build-dashboard.sh`: type check and production build passed.
- `scripts/test-dashboard.sh`: 4/4 headless Chromium UI tests passed against isolated mocked local API, including exact sensitive binding, expiry and confirmed purge.
- `dotnet build PrivacyPipe.slnx -c Release --no-restore -m:2 -nodeReuse:false`: passed, no warnings/errors.
- `scripts/test-persistence.sh`: 34/34 (1 migration, 26 infrastructure, 4 real loopback API, 3 restart). API tests cover authentication, service denial, owner scope, pause/settings, sanitized audit, encrypted export, missing manifest and wrong confirmation/version rejection, confirmed disposable profile purge with independent manifest and unaffected other profile.
- Formatting passed. No real profiles, archives, notifications or external contacts used. Production power-loss durability and operational deployment unverified.
