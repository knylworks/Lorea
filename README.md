# Lorea

Lorea is a Windows 11 desktop dock, media panel and on-demand assistant. Hover at the bottom of either screen for the dock. Hover at the top and expand the notch for media and system controls. Right-click the dock for settings or to restore the Windows taskbar.

## Quick start

Focus the app you want to control and press **Ctrl + Alt + Z**. Click the blue orb or press **F3** with the assistant focused to start continuous Windows English speech recognition. The microphone stays active between commands. No wake word is required. Say **stop listening** to finish or use the shortcut again to close Lorea. For a single dictation, use **F2** or the microphone button. You can also type in **Ask Lorea**.

- Say **show numbers** to label up to 20 visible controls. Say **point to three** to preview a target or **select three** to choose it. Existing labels refresh about once per second. Repeat **show numbers** to include new controls.
- The blue cursor moves independently of your mouse. Partial phrases can preview targets. Only final recognized commands can trigger actions.
- Try **next tab**, **open calculator**, **volume down** or **next track**. These commands can run immediately. Other control actions may ask you to click **Approve once**.
- To enter text, type a command such as “type Blue sky into Title”. Review the field and text first. Lorea only accepts empty writable fields and skips password fields.
- Right-click the pill to choose a window or enable **Guide only** for pointing at controls. Say **cancel** to interrupt a pending action. Stopping cannot undo an action already completed.

## Free-form requests

Ask a question or describe a goal in your own words. For example, try “I'd like to get back to the home page, can you take me there?” in an app with a Home tab. Click an answer to read it in full. Lorea remembers the previous answer for a follow-up in the same window. Reset clears it.

Exact shortcuts still run immediately. For other requests, Lorea asks the local Ollama service on 127.0.0.1 port 11434 using the installed llama3.2:3b model. Start Ollama and install that model before use. The first request can take over a minute. Press Escape to cancel.

The model gets the request, limited previous context, app names and up to 50 visible control labels from the selected window. It receives no audio or screenshots. Review each proposed model action before clicking **Approve once**. The model can suggest the wrong control. Lorea can rescan after an approved control action for up to six steps. Shortcuts end the plan. Only exact text from your request can go into an eligible empty field.

For a local integration test, set $env:LOREA_TEST_OLLAMA='1' before running the offline fixture below. It checks a proposed tab change, a question and a follow-up. The fixture uses the local model and may include names from your dock.

## Limits

Real-time mode uses Windows speech and accessibility controls locally. It does not stream audio or screenshots to a model. It works with one selected window at a time. It cannot browse for live answers, read arbitrary screen content, run generated scripts or operate every app. Games, protected windows and some custom interfaces may expose few or no controls. Recognition accuracy and response time depend on your microphone, speech configuration and the app.

## Build and run

Use x64 Windows 11 with .NET Framework 4.8, Windows speech components, Windows metadata and PowerShell. Run these commands in the checkout.

~~~powershell
.\Build.ps1
.\Lorea.exe
~~~

For the offline sample app and simulated speech checks, run both commands below. Keep the offline argument. Running LiveTest without it or running GuideTest uses the legacy online Codex integration.

~~~powershell
.\Build.ps1 -TestLive
.\LiveTest.exe offline
~~~

Lorea.exe /test opens the interface briefly and writes local previews and a report containing app names. Keep those files private.

## Attribution

Freefall.cs adapts English instant-command parsing, scroll amounts, Windows browser shortcuts and the Guide prompt and command format from [Freefall](https://github.com/walidboulanouar/freefall/tree/67d375713405aab12cea4bc5eadab121d822af71), specifically src/freefall/instant.py and src/freefall/brain/prompt.py. The C# port uses Lorea's own Windows UI, capture, action review and Codex integration. The upstream live audio, agent server and native Rust client are outside this build. See [the MIT notice](Freefall-LICENSE.txt). Lorea is independent of OpenAI and the Freefall project.
