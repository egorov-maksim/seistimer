SeisTimer v0.5.5 - viewport fit + optional Windows Companion

Server: Open SeisTimer.slnx and run exactly as before. No server communication changes.
The Main header and bottom Reset remain visible; scroll the event list independently.
Compact and Mini also use the viewport-height layout. Display mode remains saved in browser.

Optional Windows Companion (Windows only):
1. Start SeisTimer server normally.
2. In Visual Studio open SeisTimerCompanion/SeisTimerCompanion.csproj separately.
3. Restore NuGet packages (Microsoft.Web.WebView2), build, and run.
4. Default address is http://localhost:8080/ ; edit address and press Open if necessary.
5. Click Pin / Pinned in the companion toolbar to toggle Windows Always on Top.
6. Companion saves its own window position, size, and pinned state under LocalAppData/SeisTimer.
7. Companion does not start another server. It is an optional WebView2 client.

NOTE: WebView2 NuGet restore may need internet access once on the development PC.
The companion is a separate project to avoid affecting the existing server solution.
The companion is not intended for operational use until compiled and tested.
