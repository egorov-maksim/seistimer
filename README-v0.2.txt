SeisTimer v0.2 test build

Open SeisTimer.slnx in Visual Studio 2026, run Ctrl+F5, then open http://localhost:8080.

SOL is now a 24-hour HH:mm time input. Before operation starts, an earlier clock time is scheduled for tomorrow. During an active operation, changing SOL retains the operation date. The countdown clamps at zero, showing OVERDUE when applicable.

Soft Start stays anchored to its actual start time; ECR and Full Volume remain independent.

This is a prototype and has not been compiled or operationally validated here. Keep LAN mode disabled until access controls are implemented.
