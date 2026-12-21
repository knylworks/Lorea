# Lorea

Lorea is a Windows 11 desktop dock, media panel and on-demand assistant. Hover at the bottom of either screen for the dock. Hover at the top and expand the notch for media and system controls. Right-click the dock for settings or to restore the Windows taskbar.

## Quick start

Focus an app and press **Ctrl + Alt + Z**. A blue orb appears at the top of the monitor. Click **Ask Lorea** to type, or click the orb or microphone to dictate. Review the text and press Enter. Close the assistant with the shortcut again or the X.

- **Local commands** include “open Discord”, “open calculator”, “volume down”, “next track”, “minimize window” and “next tab”. App matching uses running and pinned apps.
- **Live tasks** start with a local capture of the selected app window. The pill names the app before sharing. Press **Start** to share successive images, your request, prior action labels and, when indicated, the last turn with OpenAI through your signed-in Codex CLI. Each step can take several seconds and counts toward account usage. Hidden parts of that window can appear in captures. Avoid sensitive content.
- **The blue cursor** moves independently of your mouse. It points to the action target and allows your clicks to pass through. Accessible tabs and scrolling run automatically. Other supported selections and invocations need approval. For typing, put the exact text in your request. Review the field and text before approving. Only empty writable fields are eligible. Lorea does not submit the text.
- **Take over** by moving the mouse while Lorea works. Click the status or microphone to redirect the task. Press Escape twice or Ctrl + Alt + Z to close. A stop cannot undo a completed action or recall a submitted image.

## Right-click the pill

Choose a window to work with another app. Choose **Guide only** for a single image and a pointer without actions. Click a multi-step answer to advance through hints. Right-click for the full answer, speech playback or reset. Reset clears the previous turn.

**Hands-free commands** use Windows English speech recognition while enabled. Begin with “Computer” and say “next track”, “previous track”, “play pause”, “volume up”, “volume down”, “toggle mute”, “show desktop”, “task view”, “open settings”, “open downloads”, “open calculator”, “open notepad”, “open task manager” or “open apps”. These run immediately. Say “Computer, stop listening” or “Computer, close assistant” to finish. The microphone button starts one free-form dictation. Systems without an English recognizer may fall back to Windows voice typing, which may use online processing.

## Limits

Live handles one selected window at a time and up to eight actions per task. It uses Windows accessibility controls. Some browsers, games, custom renderers and protected windows cannot be controlled. Use Guide only for visual instructions. The assistant does not provide unrestricted cursor control or continuous video streaming. The CLI runs with shell tools disabled in a temporary directory. Temporary files are removed on normal completion. A forced shutdown can leave files under the system temporary folder.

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

Run the generated local fixture with LiveTest.exe offline to test the cursor-independent actions, approval guards and cancellation without contacting a model. For a separate online Live integration test, use the following commands. This opens a separate sample window, verifies the approval gate and sends the generated fixture images to Codex to select a tab and check the result.

~~~powershell
.\Build.ps1 -TestLive
.\LiveTest.exe offline
.\LiveTest.exe
~~~

## Attribution

Freefall.cs adapts English instant-command parsing, scroll amounts, Windows browser shortcuts and the Guide prompt and command format from [Freefall](https://github.com/walidboulanouar/freefall/tree/67d375713405aab12cea4bc5eadab121d822af71), specifically src/freefall/instant.py and src/freefall/brain/prompt.py. The C# port uses Lorea's own Windows UI, capture, action review and Codex integration. The upstream live audio, agent server and native Rust client are outside this build. See [the MIT notice](Freefall-LICENSE.txt). Lorea is independent of OpenAI and the Freefall project.
