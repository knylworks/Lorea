# Lorea

Lorea is a Windows 11 desktop dock, media panel and on-demand assistant. Hover at the bottom of either screen for the dock. Hover at the top and expand the notch for media and system controls. Right-click the dock for settings or to restore the Windows taskbar.

## Assistant

Press **Ctrl + Alt + Space** on the desired monitor, click the lightning icon in the expanded notch, or select **Lorea Assistant** from the dock menu. Escape closes the panel. A conflicting global shortcut can prevent hotkey registration.

- **Run locally** executes recognized text commands. Try “open Discord”, “open calculator”, “open downloads”, “show desktop”, “volume down”, “next track” or “toggle mute”. App matching uses pinned and running apps. Launch the panel by hotkey over a browser to try “next tab”, “zoom in” or “scroll down a little”. Scroll uses the original pointer position.
- **Microphone** starts one English dictation request with Windows speech recognition. Review the transcript before running it. On systems without the English recognizer, Windows voice typing is offered and may use online speech processing.
- **Preview screen** captures the full selected display after hiding the panel. Review everything visible, including notifications. **Send to Codex** shares the image and text with OpenAI through the signed-in Codex CLI. Account usage limits apply. Reset clears the preview and cancels pending local work. It cannot recall a submitted image.
- **Show hints** places numbered markers over visible controls. Click the answer for its full text, or use the speaker to read it aloud. Recapture for another step.
- **Review click** asks before sending one left click to the first marker. Lorea checks window identity, a small pixel region, modifiers and age. These checks can reject moving targets and cannot guarantee correctness. Always check the target yourself. Avoid sensitive actions. Preview the next screen to continue a multi-step task.

The assistant does not continuously watch the screen or listen in the background. It uses separate, reviewed frames. The CLI runs in a temporary directory with ephemeral sessions, read-only sandbox and shell tools disabled. Temporary image and response files are removed on normal completion. A crash or forced shutdown may leave files under the system temp directory in a Lorea- prefixed folder.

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

## Attribution

Freefall.cs adapts English instant-command parsing, scroll amounts, Windows browser shortcuts and the Guide prompt and command format from [Freefall](https://github.com/walidboulanouar/freefall/tree/67d375713405aab12cea4bc5eadab121d822af71), specifically src/freefall/instant.py and src/freefall/brain/prompt.py. The C# port uses Lorea's own Windows UI, capture, action review and Codex integration. The upstream live audio, agent server and native Rust client are outside this build. See [the MIT notice](Freefall-LICENSE.txt). Lorea is independent of OpenAI and the Freefall project.
