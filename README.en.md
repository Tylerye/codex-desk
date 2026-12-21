<p align="center">
  <a href="README.md">Русский</a> &nbsp;·&nbsp; <strong>English</strong> &nbsp;&nbsp;|&nbsp;&nbsp; <a href="docs/INSTALL.en.md">Install</a> &nbsp;·&nbsp; <a href="#assistant">AI install prompt</a> &nbsp;·&nbsp; <a href="#gallery">Screenshots</a>
</p>

![Codex Desk — chats, usage limits and dictation in one Windows panel](docs/images/cover-en.png)

<p align="center">
  <a href="https://github.com/Tylerye/codex-desk/releases/tag/v1.0.3"><strong>Download for Windows x64</strong></a> &nbsp; · &nbsp; v1.0.3 &nbsp; · &nbsp; ZIP, 58.3 MiB &nbsp; · &nbsp; <a href="LICENSE">Apache-2.0</a>
</p>

**Codex Desk** is an independent companion for Codex Desktop. Pin it above your editor or put it on a second monitor. You can see which chats are running, how many input tokens the last request used and when your account limits reset.

In the screenshot, **78%** of the input tokens came from cache. The bars underneath show **72%** of the five-hour allowance and **54%** of the weekly allowance remaining. Select another chat to see its last request. The allowances apply to the entire account.

<a name="assistant"></a>
## Install with an AI assistant

Copy the whole block into **Codex, Claude, Grok, Gemini** or another assistant. A desktop agent with permission to work on your PC can set up Desk in demo mode. A chat-only assistant can guide you through it. [Project notes for assistants](llms.txt)

```text
Help me install Codex Desk 1.0.3 on Windows x64.
Source: https://github.com/Tylerye/codex-desk
Read README.en.md and llms.txt. Give one example of when the
panel is useful and explain its limitations.

If you cannot access my PC, walk me through the steps.
Otherwise, check compatibility and look for an existing installation.
From release v1.0.3, download only CodexDesk-1.0.3-win-x64.zip
and SHA256SUMS.txt. Check the ZIP's SHA-256 against the list and the line below.
1D3E74123806CAA7A581647CCD3EC2E70DBACDB0C489B1A4C4A0C0D47FA1B37B
If the release is missing, the hashes differ or Desk is already
installed, stop and explain my options. Never overwrite files.

Extract the whole ZIP into a new local folder without admin rights.
Run only CodexDesk.exe --demo. Leave sign-in data, profiles, startup,
Windows security and dictation settings alone. Report the path,
version and verification result. Tell me how to connect my account myself.
```

## Install manually

1. Use Windows 10 or 11 x64. You'll need Codex Desktop and the [Visual C++ Redistributable x64](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist/) to manage profiles. **The app UI is in Russian.** The [English guide](docs/INSTALL.en.md) translates the controls.
2. From [release 1.0.3](https://github.com/Tylerye/codex-desk/releases/tag/v1.0.3), download `CodexDesk-1.0.3-win-x64.zip` and `SHA256SUMS.txt`. If the release isn't available yet, wait for it. The source archive and update patch won't work for a first install.
3. [Verify the SHA-256 hash](docs/INSTALL.en.md#verify), extract the entire folder and run `CodexDesk.exe` as a regular user. To try Desk without signing in, open PowerShell in the app folder and run `.\CodexDesk.exe --demo`.
4. Sign in to Codex Desktop. Start Desk normally, check the address and click **Подключить аккаунт** (Connect account).

[First launch, updates and troubleshooting](docs/INSTALL.en.md)

<a name="gallery"></a>
## Accounts and limits

Compare remaining allowances, reset times and the age of each reading. Desk checks quotas at launch and every three minutes. Click **Обновить** (Refresh) to check again. The footer shows the total number of accounts. **Еще 1 ↓** means one more profile is below the visible list.

[![Account list with five-hour and weekly allowances](docs/images/accounts.png)](docs/images/accounts.png)

> **Save your work before switching accounts.** Once you confirm, Desk restarts Codex and interrupts running tasks. New accounts sign in through your browser.

For a different browser profile, choose **Аккаунты Codex → Добавить → Скопировать ссылку входа** (Copy sign-in link). Paste it into the desired browser profile on the same PC. Keep Desk open until you see **Профиль сохранен** (Profile saved). Use one fresh link per account and never share it.

## Low quota suggestions

In Settings, expand **Подсказки на главной** and turn on **Предлагать аккаунт** to show a suggestion on the home screen at 5%, 10% or 20% remaining. Choose the largest or smallest reserve above the threshold.

For example, a profile with 80% left for five hours and 12% for the week scores 12%. Desk skips stale readings. For Pro profiles with only a weekly window, it uses that window alone. Percentages are relative to each plan.

<p>
  <a href="docs/images/advice.png"><img src="docs/images/advice.png" width="48%" alt="With 4% remaining, Desk suggests another profile for comparison"></a>
  <a href="docs/images/suggestions.png"><img src="docs/images/suggestions.png" width="48%" alt="Threshold and reserve settings"></a>
</p>

**Сравнить** (Compare) highlights a profile in the list. Switching requires confirmation. Suggestions are off by default and never send desktop notifications.

## Chats and dictation

<p>
  <a href="docs/images/settings.png"><img src="docs/images/settings.png" width="48%" alt="Appearance, dictation shortcuts, startup and update options"></a>
  <a href="docs/images/linear.png"><img src="docs/images/linear.png" width="48%" alt="Linear · #20212A + #4C568A"></a>
</p>

Ruby on the left, Linear on the right. Click any section heading to expand or collapse it. Desk remembers which sections are open. Changing the theme updates both icons. [View the chat list](docs/images/home.png)

- **Projects.** Expand a project and select a chat. The first three chats are visible immediately. Click «Еще» (More) for the rest. After 15 minutes without activity a row disappears from Desk. The chat stays in Codex.
- **Left Shift** starts or stops dictation in the active Codex window. **Right Shift** controls voice on the visible Skydive panel. Enable each module separately and choose your own shortcuts.
- **Appearance.** Click the logo to customize the [window and taskbar icons](docs/images/icons.png). Settings also let you pick a theme, font and colors.

All screenshots use fictional accounts in demo mode. Demo mode doesn't start the voice modules.

## What stays on your PC

Desk keeps saved profiles on this computer and reads chat metadata and counters from local Codex files. Keep profile files out of Git and cloud storage. They contain live credentials. Once connected, Desk checks quotas through Codex at launch and every three minutes. The selected voice app handles audio. Desk starts without asking for administrator rights. If Settings → Диктовка shows **Нужен доступ** (Access required), choose **Разрешить доступ к Skydive** and approve only Skydive.Voice.exe. This lasts until Desk closes. Both helpers exit with Desk. If startup with Codex is enabled, a single background process waits for the next Codex launch.

The refreshed ZIP includes [optional one-time Skydive setup](docs/INSTALL.en.md#skydive) for systems that prompt again after each Desk restart.

Startup with Codex, both voice modules and daily update checks are off by default. Use the built-in updater under Settings. If persistent Skydive access is configured for this installation, approve one Windows prompt for Skydive.Voice.exe under the same account. Declining rolls back the update. Users without that grant get no elevation prompt.

[Privacy and updates](docs/INSTALL.en.md#privacy) · [Build and test](docs/BUILD.md#english)

## Feedback

Found a bug or have an idea? Message [@Tylerye on Telegram](https://t.me/Tylerye) or [open an issue](https://github.com/Tylerye/codex-desk/issues/new). For bugs, include your Windows and Desk versions, steps to reproduce and what happened. Have a fix? [Open a pull request](https://github.com/Tylerye/codex-desk/compare).

Hide email addresses and chat titles in screenshots. Never share sign-in files, tokens or full logs. Report security issues privately.

---

**[Tylerye](https://github.com/Tylerye)** · [Apache-2.0](LICENSE) · [Attribution](NOTICE) · [Third-party notices](THIRD_PARTY.md)

This independent project is not affiliated with OpenAI. The code license does not grant rights to third-party trademarks.
