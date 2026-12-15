SeisTimer v0.4 — Offline LAN prototype

Open SeisTimer.slnx with Visual Studio 2026, run with Ctrl+F5.
Main: http://localhost:8080
ECR: http://localhost:8080/ecr.html
Gunners: http://localhost:8080/gunners.html

New: Config Manager with event labels, SOL/SS offsets, roles, timing, alert interval,
Save As New, Save Changes, Load into editor, Apply, Delete, Import/Export JSON.
Profiles persist in seistimer-profiles.json next to the server's content root.
Current operation persists in seistimer-state.json.

Save As New stores a template; Apply to operation requires no recorded events.
If events have already been recorded, reset operation before applying a profile.
Reset preserves the active configuration but clears actual event timestamps.

SOL: one HH:mm text box. 1400 -> 14:00. PC clock bottom-right HH:mm.
The warning interval is stored but does not yet trigger an audible alarm.

IMPORTANT: This is a test prototype, not validated for safety-critical operations.
LAN mode (SEISTIMER_LAN=1) has no authentication: do NOT expose on an untrusted
network or operational vessel LAN until access control and security are added.
.NET compilation/runtime verification not available in the build environment.
