SeisTimer v0.5.7i — External Pre-watch acknowledgement for Soft Start-only entry

From a clean, reset operation with no SOL and no recorded events:
- Press Start Soft Start NOW.
- If the active configuration has an MMO/PAM interlock, a confirmation explicitly requires the operator to attest that the required pre-watch and clearance happened outside SeisTimer.
- After confirmation, the server atomically records actual SS Start and the external acknowledgement timestamp; it does NOT fabricate pre-watch/clearance event timestamps.
- If Pre-watch was already recorded in SeisTimer, the ordinary minimum-time and clearance interlock remains enforced.
- A direct SS-only operation omits earlier SOL-based events until SOL is entered.
- Reset clears the external acknowledgement; Undo Reset restores the saved operation.

IMPORTANT: This is prototype software, not an independent verification of MMO/PAM authorization. Use approved vessel procedures and do not rely on SeisTimer as the sole safety-critical control.

Build/runtime test in Visual Studio is required. JS syntax checked; .NET SDK unavailable in the build environment.
