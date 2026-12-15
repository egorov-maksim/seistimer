SeisTimer v0.5.7l — Companion and Configuration dialog

Companion: WebView2 fills the entire window below the native Windows title bar. There is no URL/Open/Pinned toolbar. The page pin sends a message to the Windows host to open the Main URL in the default browser and close the Companion. Companion stays on top and single-instance behavior is retained.

Configuration: Apply is in the bottom-right immediately to the left of Cancel. Apply saves and reads back the profile before activating it if the operation is idle. If operation is underway, it saves but does not interrupt the current line. Cancel discards unsaved edits after confirmation; it does not apply changes. Save As New remains for new profiles.

IMPORTANT: In Visual Studio, stop SeisTimer and any running Companion processes, then use Build > Rebuild Solution (both SeisTimer and SeisTimerCompanion projects). An old compiled Companion .exe may still show the obsolete toolbar even if the source is updated. If necessary, delete SeisTimerCompanion/bin and obj and rebuild.

.NET compilation cannot be run in this environment; JavaScript syntax checked with Node.js.
