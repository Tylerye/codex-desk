<p align="center">
  <a href="README.md">Русский</a> · <strong>English</strong> &nbsp; | &nbsp; <a href="docs/INSTALL.en.md">Install</a> · <a href="#gallery">Screenshots</a> · <a href="#themes">Themes</a> · <a href="#assistant">Setup prompt</a>
</p>

[![Codex Desk 1.0.4 · chats, limits and dictation in one Windows panel](docs/images/cover-en.png)](https://github.com/Tylerye/codex-desk/releases/tag/v1.0.4)

<p align="center">
  <a href="https://github.com/Tylerye/codex-desk/releases/download/v1.0.4/CodexDesk-1.0.4-win-x64.zip"><strong>Download for Windows x64</strong></a> &nbsp; · &nbsp; 58.4 MiB &nbsp; · &nbsp; <a href="https://github.com/Tylerye/codex-desk/releases/tag/v1.0.4">Stable release 1.0.4</a>
</p>

**Codex Desk** shows what Codex Desktop is working on, how much allowance you have left and when it resets. Pin the panel above your editor, move it to a second monitor or hide it in the tray. Dictation stays available. The interface is in Russian.

> **Upgrading from 1.0.3 or earlier?** The engine changed in 1.0.4. Download the full ZIP and follow the [upgrade instructions](docs/INSTALL.en.md). Keep the old folder until you verify your profiles.

## What’s new in 1.0.4

- **System tray.** Click the icon to restore the window. Right-click for settings, quota refresh and dictation controls.
- **All accounts.** Compare five-hour and weekly allowances by plan on the main screen.
- **Task totals.** See the tokens used across a task, including follow-up instructions during the same turn.
- **Suggestions.** Go straight to confirmation and compare the current and suggested profiles.
- **Appearance.** Try the new Север theme and preview custom gradients as you adjust them.
- **Startup and updates.** Start directly in the tray and check for updates manually or automatically. This release also includes stability improvements and bug fixes.

<a name="gallery"></a>
## Chats and limits

<p align="center">
  <a href="docs/images/home.png"><img src="docs/images/home.png" width="47%" alt="Chats grouped by project"></a>
  <a href="docs/images/totals.png"><img src="docs/images/totals.png" width="47%" alt="Remaining allowance by plan"></a>
</p>

In the first screenshot, **78%** of the last call’s input tokens came from cache. **72%** and **54%** are the remaining five-hour and weekly allowances for the active account. Selecting another chat changes the request counters. The account limits stay the same.

In **Все аккаунты** (All accounts), 100% represents one profile’s full allowance. For example, 181% across four Plus profiles is equivalent to 1.81 full allowances out of four. Desk shows the nearest reset and excludes stale readings. Each profile retains its own allowance.

**За задачу** (Task total) counts input, including cached tokens, and model output. It cannot tell you how much of your subscription was charged. Incomplete or conflicting counters hide the total.

## Profiles and sign-in

[![Personal and business profiles with the same address](docs/images/accounts.png)](docs/images/accounts.png)

To use a different browser profile, choose **Аккаунты Codex → Добавить → Скопировать ссылку входа** (Codex accounts → Add → Copy sign-in link). Paste it into the intended browser profile on this PC and wait for confirmation. Use a fresh link each time and keep it private.

<p align="center">
  <a href="docs/images/add.png"><img src="docs/images/add.png" width="48%" alt="Sign in with another browser"></a>
  <a href="docs/images/switch.png"><img src="docs/images/switch.png" width="48%" alt="Switch workspaces"></a>
</p>

Personal and business workspaces can share one address. Compare the plan and short workspace label. **Save your work before confirming.** Desk restarts Codex and interrupts active tasks.

### When to suggest another profile

<p align="center">
  <a href="docs/images/advice.png"><img src="docs/images/advice.png" width="46%" alt="Switch suggestion at 4% remaining"></a>
  <a href="docs/images/suggestions.png"><img src="docs/images/suggestions.png" width="46%" alt="Suggestion thresholds"></a>
</p>

Enable **Подсказки на главной → Предлагать аккаунт** and choose 5%, 10% or 20%. The example has 4% left in the five-hour window, so Desk suggests another profile. Switching always requires confirmation. Suggestions are off by default. Desk does not send quota notifications. Windows may show a tip the first time you hide the panel.

<a name="themes"></a>
## Five looks for the same panel

<p align="center">
  <a href="docs/images/ruby.png"><img src="docs/images/ruby.png" width="19%" alt="Рубин"></a>
  <a href="docs/images/amber.png"><img src="docs/images/amber.png" width="19%" alt="Янтарь"></a>
  <a href="docs/images/jade.png"><img src="docs/images/jade.png" width="19%" alt="Нефрит"></a>
  <a href="docs/images/north.png"><img src="docs/images/north.png" width="19%" alt="Север"></a>
  <a href="docs/images/linear-dark.png"><img src="docs/images/linear-dark.png" width="19%" alt="Linear"></a>
</p>

<p align="center">Рубин &nbsp; · &nbsp; Янтарь &nbsp; · &nbsp; Нефрит &nbsp; · &nbsp; Север &nbsp; · &nbsp; Linear</p>

Click a screenshot for a closer look. Under [**Оформление** (Appearance)](docs/images/settings.png), switch to light mode, choose a font or enter custom HEX colors. The preview updates instantly. Press **Esc** to cancel. You can also customize the [window and taskbar icons](docs/images/icons.png).

<p align="center">
  <a href="docs/images/linear.png"><img src="docs/images/linear.png" width="31%" alt="Linear settings"></a>
  <a href="docs/images/light.png"><img src="docs/images/light.png" width="31%" alt="Light mode"></a>
  <a href="docs/images/startup.png"><img src="docs/images/startup.png" width="31%" alt="Tray and update settings"></a>
</p>

## Dictation and tray

Enable the modules you need in Settings. **Left Shift** toggles dictation in the active Codex window. **Right Shift** controls voice in an open Skydive panel. Both shortcuts are configurable. [Skydive permissions](docs/INSTALL.en.md#skydive).

By default, closing or minimizing hides the window in the tray. Choose **Выйти** (Exit) from the tray menu to quit. With startup enabled, a helper waits for the next Codex launch. Startup, dictation and automatic update checks are off by default.

## Installation

1. Use Windows 10 or 11 x64. Profiles require Codex Desktop and the [Visual C++ Redistributable x64](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist/).
2. Download the [full ZIP](https://github.com/Tylerye/codex-desk/releases/download/v1.0.4/CodexDesk-1.0.4-win-x64.zip) and [SHA256SUMS.txt](https://github.com/Tylerye/codex-desk/releases/download/v1.0.4/SHA256SUMS.txt). [Verify SHA-256](docs/INSTALL.en.md#verify) and extract the entire folder.
3. Sign in to Codex Desktop. Run `CodexDesk.exe` without elevation and verify the address before connecting.

All screenshots use fictional profiles. To try the panel without signing in or enabling the microphone, run this in the app folder.

```powershell
.\CodexDesk.exe --demo
```

<a name="assistant"></a>
<details>
<summary><strong>Copyable setup prompt for an AI assistant</strong></summary>

```text
Help me install Codex Desk 1.0.4 on Windows x64.
Source: https://github.com/Tylerye/codex-desk
Read README.en.md and llms.txt. Give one example of when the
panel is useful and explain its limitations.

If you cannot access my PC, walk me through the steps.
Otherwise, check compatibility and look for an existing installation.
From release v1.0.4, download only CodexDesk-1.0.4-win-x64.zip
and SHA256SUMS.txt. Check the ZIP's SHA-256 against the list and the line below.
C4CE6E12D341720BA42BD81A013AE1047BDC0D7EEF4B7BD99B24B196D89935F4
If the release is missing, the hashes differ or Desk is already
installed, stop and explain my options. Never overwrite files.

Extract the whole ZIP into a new local folder without admin rights.
Run only CodexDesk.exe --demo. Leave sign-in data, profiles, startup,
Windows security and dictation settings alone. Report the path,
version and verification result. Tell me how to connect my account myself.
```

</details>

## Privacy and feedback

Desk reads the local Codex chat index and counters. It requests limits from Codex at startup and once a minute. The selected app handles dictation. Keep sign-in files on your computer. Hide addresses and chat titles before sharing screenshots.

Questions? Message me on [Telegram](https://t.me/Tylerye) or [open an issue](https://github.com/Tylerye/codex-desk/issues/new). Report security concerns privately. Never send sign-in links, tokens or logs.

[Settings (RU)](docs/START.md) · [Security](SECURITY.md) · [Updates](docs/UPDATES.md) · [Building](docs/BUILD.md)

---

**[Tylerye](https://github.com/Tylerye)** · [Apache-2.0](LICENSE) · [NOTICE](NOTICE) · [Third-party components](THIRD_PARTY.md)

This independent project is not affiliated with OpenAI. The code license does not grant rights to third-party trademarks.
