SeisTimer v0.4.3 TEST

Changes:
- Applying a saved profile when no events are recorded no longer asks for confirmation.
- When events are recorded, Apply to operation asks explicitly whether to reset the current operation and apply the selected profile.
- A new server endpoint performs reset and profile application together, preserving SOL and saved profiles.
- Cancel leaves the current operation unchanged.

IMPORTANT: Reset and Apply clears actual event timestamps, Pre-watch/SS start timestamps and correction history for the current operation. Export/backup your operation data before resetting if needed.

To retain existing saved profiles and operation data when extracting into a new folder, copy the SeisTimerData folder from the previous project into the new SeisTimer/SeisTimer project directory before running.

Prototype for testing only. Main is not authenticated. Do not deploy to an unrestricted vessel LAN or rely on it as the sole operational timer.
