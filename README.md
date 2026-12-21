# Lorea

Lorea is a Windows 11 desktop dock, media panel and on-demand assistant. Hover at the bottom of either screen for the dock. Hover at the top and expand the notch for media and system controls. Right-click the dock for settings or to restore the Windows taskbar.

## Quick start

Focus the app you want help with. Press **Ctrl + Alt + Z**, type your task or dictate it with the microphone, then select **Live**. Review the app window and select **Start sharing**. Use **Stop** or press **Ctrl + Alt + Z** again to end the session. A local preview is created before sharing begins.

Live shares successive snapshots of the selected window, the task and prior action labels with OpenAI via the signed-in Codex CLI. This includes parts of that window hidden behind other windows. It does not stream audio. Avoid private content. Each planning step can consume account usage and take several seconds. Up to eight actions plus a final check are allowed per session. A stop cancels further work and cannot undo a completed action or recall submitted data.

The Windows accessibility interface handles tabs and scrolling automatically. Other supported selections and invocations need **Approve once**. Check the actual control label and marker before approving. Live stops if a target cannot be identified. Some custom apps, protected content, games and cross-process controls do not expose suitable controls. Live cannot type arbitrary text, drag or switch windows. Use **Preview screen** for guidance in those cases.

## Assistant

Press **Ctrl + Alt + Z** on the desired monitor, click the lightning icon in the expanded notch, or select **Lorea Assistant** from the dock menu. Escape closes the panel. A conflicting global shortcut can prevent hotkey registration.

- **Run locally** executes recognized text commands. Try “open Discord”, “open calculator”, “open downloads”, “show desktop”, “volume down”, “next track” or “toggle mute”. App matching uses pinned and running apps. Launch the panel by hotkey over a browser to try “next tab”, “zoom in” or “scroll down a little”. Scroll uses the original pointer position.
- **Hands-free** listens locally while the panel is open until stopped. Begin with “Computer” and say “next track”, “previous track”, “play pause”, “volume up”, “volume down”, “toggle mute”, “show desktop”, “task view”, “open settings”, “open downloads”, “open calculator”, “open notepad”, “open task manager” or “open apps”. These run immediately. Say “Computer, stop listening” or “Computer, close assistant” to finish. Use the microphone button for free-form dictation.
- **Microphone** starts one English dictation request with Windows speech recognition. Review the transcript before running it. On systems without the English recognizer, Windows voice typing is offered and may use online speech processing.
- **Preview screen** captures the full selected display after hiding the panel. Review everything visible, including notifications. **Send to Codex** shares the image and text with OpenAI through the signed-in Codex CLI. Account usage limits apply. Reset clears the preview and cancels pending local work. It cannot recall a submitted image.
- **Show hints** places numbered markers over visible controls. Click the answer for its full text, or use the speaker to read it aloud. Recapture for another step.
- **Review click** asks before sending one left click to the first marker. Lorea checks window identity, a small pixel region, modifiers and age. These checks can reject moving targets and cannot guarantee correctness. Always check the target yourself. Avoid sensitive actions. Preview the next screen to continue a multi-step task.

Listening and sharing start only when you activate their controls. Live checks the selected window again after each action. Preview screen submits only a single reviewed display image. The CLI runs in a temporary directory with ephemeral sessions, read-only sandbox and shell tools disabled. Temporary image and response files are removed on normal completion. A crash or forced shutdown may leave files under the system temp directory in a Lorea- prefixed folder.

## Build and run

Use x64 Windows 11 with .NET Framework 4.8, Windows speech components, Windows metadata and PowerShell. Run these commands in the checkout.

~~~powershell
.\Build.ps1
.\Lorea.exe
~~~

For online guidance install and sign in to Codex CLI. Put codex.exe on PATH, open the installed Codex desktop app, or put its absolute CLI path in a local Lorea.codex-path file beside Lorea.exe. The local dock and command actions run independently.

To run the UI checks, launch Lorea.exe /test. It opens the UI briefly and writes local previews and a report containing app names. Keep those files private. The optional GuideTest uses a generated image and a short prompt with the signed-in Codex account.

~~~powershell
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /out:GuideTest.exe Freefall.cs GuideTest.cs
.\GuideTest.exe
~~~

To run the Live integration test, use the following commands. This opens a separate sample window, verifies the approval gate and sends the generated fixture images to Codex to select a tab and check the result.

~~~powershell
.\Build.ps1 -TestLive
.\LiveTest.exe
~~~

## Attribution

Freefall.cs adapts English instant-command parsing, scroll amounts, Windows browser shortcuts and the Guide prompt and command format from [Freefall](https://github.com/walidboulanouar/freefall/tree/67d375713405aab12cea4bc5eadab121d822af71), specifically src/freefall/instant.py and src/freefall/brain/prompt.py. The C# port uses Lorea's own Windows UI, capture, action review and Codex integration. The upstream live audio, agent server and native Rust client are outside this build. See [the MIT notice](Freefall-LICENSE.txt). Lorea is independent of OpenAI and the Freefall project.
