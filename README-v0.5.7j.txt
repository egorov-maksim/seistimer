SeisTimer v0.5.7j — Windows tray and companion launch

1. Build the SeisTimer solution in Visual Studio 2026 on Windows. Start the SeisTimer server project.
2. Server runs without a console window. Look for the TS notification icon in the Windows system tray (possibly under the ^ overflow).
3. Left-click TS to open the Main page in your default browser. Right-click for server port, LAN info, Main/ECR/Gunners links and Exit. No network polling was added.
4. Main page has a pin button immediately left of Settings. Click to launch Windows Companion on the SAME computer, anchored near the browser's top-left. Companion retains its own Always on Top toggle and window preferences. First launch may require the .NET SDK to build the companion project if not already built.
5. External Soft Start popup was removed; the direct start still sends the external-clearance acknowledgement to the server. Only use after authorization.

NOTE: The server project now targets net10.0-windows with Windows Forms for the tray icon. Windows-only.
The tray app is part of the server process; Exit stops the server.
The /api/companion/open endpoint rejects non-loopback requests, so LAN clients cannot start Windows processes on the server.
No .NET compilation was available in the build environment. Test in Visual Studio before operational use.
