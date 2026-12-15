SeisTimer v0.4.1 — configuration persistence test

Fixes:
- Saved profile updates can now rename an existing profile.
- Profile and operation files are kept in SeisTimer/SeisTimer/SeisTimerData.
- Existing files from v0.4 are copied into SeisTimerData on first run.
- Reset Operation retains all active timing settings, event definitions and profile selection.
- Settings opens with the active profile selected, when one is applied.
- HTTP errors now include the status code for easier diagnosis.

TEST:
1. Open SeisTimer.slnx in Visual Studio 2026 and Ctrl+F5.
2. Settings: change Pre-watch duration and one ECR label, Save As New.
3. Select saved profile and Apply to operation (requires no completed events).
4. Confirm Main timeline and footer reflect changes.
5. Record a NOW event, then Reset Operation. Verify settings and labels remain.
6. Stop/restart server and check saved profile and active settings remain.

NOTE: This version is for localhost testing. LAN access is NOT yet secured.
Do not use as the sole operational or safety-critical timing system.
