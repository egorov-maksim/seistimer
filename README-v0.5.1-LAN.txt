SeisTimer v0.5.1 — LAN Discovery Test

1. Open SeisTimer.slnx in Visual Studio 2026; select the http profile.
2. Ctrl+F5; Main opens at http://localhost:8080 (unless port is occupied).
3. Click Server / LAN to see detected Ethernet/Wi-Fi IPv4 addresses and copy role links.
4. Open the ECR/Gunners links from another device on the same LAN.
5. Confirm event updates and test stopping the server.

Port selection: reuse saved port in seistimer-network.json; start at 8080 and try the next 19 ports if unavailable. If changed, viewer links must be updated.
Firewall: allow inbound TCP for the chosen port on a trusted Private network. Some networks block peer-to-peer access.
Security: no authentication on this test build; DO NOT expose it to an unrestricted vessel network or the internet.
No external cloud or CDN required.
