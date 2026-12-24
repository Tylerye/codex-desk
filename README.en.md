[Русский](README.md) · **English** · [Setup](docs/INSTALL.en.md) · [Upgrade](#upgrade) · [Screenshots](#gallery) · [Prompts](#assistant)

[![Codex Desk 1.1.1 · Windows x64](docs/images/cover-en.png)](https://github.com/Tylerye/codex-desk/releases/tag/v1.1.1)

**[Download 1.1.1 for Windows x64](https://github.com/Tylerye/codex-desk/releases/download/v1.1.1/CodexDesk-1.1.1-win-x64.zip)** &nbsp; · &nbsp; [SHA256SUMS.txt](https://github.com/Tylerye/codex-desk/releases/download/v1.1.1/SHA256SUMS.txt) &nbsp; · &nbsp; [Verify ZIP](docs/INSTALL.en.md#verify) &nbsp; · &nbsp; [Release notes](https://github.com/Tylerye/codex-desk/releases/tag/v1.1.1)

Codex Desk is an independent companion for Codex Desktop. Pin the panel to see remaining limits and reset times, or select a chat to check token usage. The interface is in Russian. The [setup guide](docs/INSTALL.en.md) translates the controls.

<a id="upgrade"></a>
## Getting started with 1.1.1

Desk now checks the active account’s limits using the same sign-in as Codex Desktop. If a card says **Войди заново**, sign in again through Codex Desktop and confirm the profile in Desk. A timeout alone does not require a new sign-in.

**Already using 1.1.0 or earlier?** Get the full ZIP above. The new profile engine requires a complete download. Stay signed in to Codex.

1. [Verify the ZIP](docs/INSTALL.en.md#verify). Finish dictation, disable startup in the old copy and select **Выйти** (Exit) from the tray.
2. [Preserve settings and paths](docs/INSTALL.en.md#upgrade). Extract to a different folder. Follow the transfer steps if you enabled persistent Skydive access.
3. Run the new `CodexDesk.exe`, check the profile list and refresh limits before updating shortcuts. Keep the old folder for rollback.

**First install?** [Verify and extract the ZIP](docs/INSTALL.en.md#verify), sign in to Codex Desktop and open `CodexDesk.exe`. Check the address and choose **Подключить аккаунт** (Connect account). To explore with sample data, run `.\CodexDesk.exe --demo` from the app folder.

<a id="gallery"></a>
## Check your remaining limits

In 1.1.1, limits sit above the token counters. Choose **Все аккаунты** (All accounts) to compare plans. For example, **1.6 of 2 (80%)** means the two Plus profiles have an average of 80% left. The time below the bar is the next reset.

<p align="center"><a href="docs/images/home.png"><img src="docs/images/home.png" width="36%" alt="Projects, limits and token usage"></a> &nbsp; <a href="docs/images/totals.png"><img src="docs/images/totals.png" width="44%" alt="Average remaining by plan"></a></p>

Enable low-limit notifications to get a heads-up even in the tray. Choose 5%, 10% or 20%. Profile suggestions and notifications are separate settings.

<p align="center"><a href="docs/images/advice.png"><img src="docs/images/advice.png" width="42%" alt="Suggestion at 4% left"></a> &nbsp; <a href="docs/images/suggestions.png"><img src="docs/images/suggestions.png" width="41%" alt="Thresholds and notifications"></a></p>

## List and grid views

Group profiles by plan and sort by remaining capacity, next reset or address. Read the grid down the left column, then down the right. Plan names and short labels distinguish workspaces sharing an address.

<p align="center"><a href="docs/images/accounts.png"><img src="docs/images/accounts.png" width="90%" alt="Grid grouped by plan"></a></p>

<p align="center"><a href="docs/images/list.png"><img src="docs/images/list.png" width="47%" alt="Grouped list"></a> &nbsp; <a href="docs/images/sorting.png"><img src="docs/images/sorting.png" width="47%" alt="Sorting options"></a></p>

**Add a profile** while staying signed in. Choose **Добавить** (Add), complete browser sign-in and wait for **Профиль сохранен** (Profile saved). Your active account stays selected. **Switching restarts Codex and interrupts tasks.** Save your work first.

<p align="center"><a href="docs/images/add.png"><img src="docs/images/add.png" width="44%" alt="Add via browser"></a> &nbsp; <a href="docs/images/switch.png"><img src="docs/images/switch.png" width="44%" alt="Confirm a switch"></a></p>

<a id="themes"></a>
## Themes and shortcuts

Use **Оформление → Мои темы** (Appearance → My themes) to save colors, fonts and icons in five local slots. Demo themes last until you exit.

<p align="center"><a href="docs/images/compact.png"><img src="docs/images/compact.png" width="29%" alt="Dark theme"></a> &nbsp; <a href="docs/images/light.png"><img src="docs/images/light.png" width="29%" alt="Light theme"></a> &nbsp; <a href="docs/images/black.png"><img src="docs/images/black.png" width="29%" alt="Monochrome theme"></a></p>

<p align="center"><a href="docs/images/settings.png"><img src="docs/images/settings.png" width="29%" alt="Saved themes"></a> &nbsp; <a href="docs/images/color.png"><img src="docs/images/color.png" width="29%" alt="Color picker"></a> &nbsp; <a href="docs/images/icons.png"><img src="docs/images/icons.png" width="29%" alt="Icons"></a></p>

Dictation starts disabled. Enable the module you need, then tap Left Shift in the active Codex window or Right Shift with the [Skydive](docs/INSTALL.en.md#skydive) panel visible. Both shortcuts are configurable. Choose a polling interval of 1, 2, 3 or 5 minutes under **Запуск и обновления** (Startup and updates).

<p align="center"><a href="docs/images/keys.png"><img src="docs/images/keys.png" width="41%" alt="Assign a shortcut"></a> &nbsp; <a href="docs/images/startup.png"><img src="docs/images/startup.png" width="36%" alt="Startup settings"></a></p>

<a id="assistant"></a>
## Copyable prompts

Expand one option and copy the text into an assistant with access to your PC.

<details>
<summary><strong>First install</strong></summary>

```text
Help me install Codex Desk 1.1.1 for Windows x64.
https://github.com/Tylerye/codex-desk/releases/tag/v1.1.1
Download only CodexDesk-1.1.1-win-x64.zip and SHA256SUMS.txt from Assets. Require exactly one matching line for this filename and verify SHA-256. Stop on any missing file or mismatch.
If Desk is already installed, stop and offer the upgrade instructions.
Extract the entire ZIP into a new local folder.
Run only CodexDesk.exe --smoke as a regular user. Report version, path, exit code and manual checks. Do not close Codex, inspect sign-in files, switch accounts, change permissions or startup, or delete anything.
```

</details>

<details>
<summary><strong>Upgrade an existing copy</strong></summary>

```text
Upgrade my existing Codex Desk installation to 1.1.1 for Windows x64.
https://github.com/Tylerye/codex-desk/releases/tag/v1.1.1
Download only CodexDesk-1.1.1-win-x64.zip and SHA256SUMS.txt from Assets. Require exactly one matching line for this filename and verify SHA-256. Stop on any missing file or mismatch.
Identify the existing folder and version. Ask if ambiguous. Wait for me to finish dictation, disable startup and exit Desk via the tray. If persistent Skydive access is configured, explain the steps in docs/INSTALL.en.md and wait for my decision. Preserve the old folder and back up desk-v2.json locally if present.
Extract the entire ZIP into a new local folder. Before launch, copy LocalHome.txt and UseExistingSwitcher.flag from the old folder only if present.
Run only CodexDesk.exe --smoke as a regular user. Report version, path, exit code and manual checks. Do not close Codex, inspect sign-in files, switch accounts, change permissions or startup, or delete anything.
```

</details>

## Data and support

Screenshots use fictional profiles. Desk stores sign-ins locally and requests limits through Codex. Hide addresses and chat titles before sharing screenshots. Keep sign-in links and profile files private.

[Telegram](https://t.me/Tylerye) · [Issues](https://github.com/Tylerye/codex-desk/issues) · [Guide (RU)](docs/START.md) · [Security](SECURITY.md) · [Build](docs/BUILD.md) · [Apache 2.0](LICENSE) · [NOTICE](NOTICE) · [Third-party](THIRD_PARTY.md)
