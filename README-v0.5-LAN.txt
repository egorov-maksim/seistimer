SeisTimer v0.5 LAN TEST

Changes: NOW records immediately without confirmation. HTTP Visual Studio launch profile enables LAN listening (SEISTIMER_LAN=1).

1. Use Visual Studio HTTP launch profile, Ctrl+F5.
2. On Windows: ipconfig, find IPv4 address of active Wi-Fi/Ethernet.
3. On another device on the SAME network open http://YOUR-IP:8080/ecr.html or /gunners.html.
4. If blocked, allow inbound TCP 8080 in Windows Defender Firewall on PRIVATE profile only, with remote scope limited to the local subnet if possible.
5. Verify http://YOUR-IP:8080/health from another device; response should have lan:true.
6. Test NOW from Main and automatic viewer updates. Stop server to test stale-data warning.

SECURITY: All pages and write API endpoints remain unauthenticated. Anyone with LAN access can alter operation data. Test only on an isolated, trusted test network; NOT an unrestricted vessel network. No TLS. Prototype is not safety-certified.

To preserve saved settings, copy SeisTimerData folder from old project to SeisTimer/SeisTimer/ before starting.
