SeisTimer v0.1 — local prototype

1. Open SeisTimer.slnx in Visual Studio 2026 Community.
2. Set SeisTimer as startup project; Ctrl+F5.
3. Visit http://localhost:8080/
4. ECR: http://localhost:8080/ecr.html
5. Gunners: http://localhost:8080/gunners.html

Main screen: set SOL, use NOW to confirm events, settings for durations.
All three browser pages poll the same local server every 2 seconds.
Actual event confirmations and settings are saved in seistimer-state.json
in the server working directory. Reset operation clears them.

LAN TESTING (ONLY ON TRUSTED, AUTHORIZED NETWORKS):
Set environment variable SEISTIMER_LAN=1 before starting the app.
Then browse http://<server-lan-ip>:8080/ecr.html etc.
Windows Firewall must permit inbound TCP port 8080.
IMPORTANT: There is NO authentication in v0.1. Anyone who can reach
/main (the root URL) can modify events. DO NOT expose to untrusted LAN
or internet. Add authentication and access restrictions before operational use.

The app is a prototype, not a certified safety-critical timing system.
All resources are local, no cloud service or internet required.
