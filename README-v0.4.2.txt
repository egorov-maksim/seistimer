SeisTimer v0.4.2 — configuration selector and persistence test

Fixes:
- Removed Load into editor button.
- Selecting a saved profile automatically loads it into the editor.
- Warns before discarding unsaved edits when switching profiles.
- On opening Settings, the active saved profile is selected and loaded.
- After saving, the editor's saved baseline is refreshed.
- Applying a profile requires saving pending editor edits first.
- Prevents silently overwriting a missing saved profile ID.

TEST:
1. Run the project and open Settings.
2. Enter a unique Configuration name, change an ECR label, click Save As New.
3. Verify the new name is selected in Saved profiles.
4. Close and reopen Settings, select your profile, confirm label remains.
5. Click Apply to operation (reset operation first if there are recorded events).
6. Reset Operation; the active profile and its event labels must remain.
7. Restart the server from the same extracted folder, check Settings again.

Data is stored under SeisTimer/SeisTimer/SeisTimerData alongside the csproj,
when running from Visual Studio with the standard project working directory.
Keep this folder when upgrading, or copy it into the new project folder.

No .NET build was performed in the authoring environment. Test on localhost only.
