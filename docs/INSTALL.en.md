[← Codex Desk](../README.en.md) · [Русский](INSTALL.md) · **English** · [Prompts](../README.en.md#assistant)

# Install or upgrade Codex Desk 1.1.1

Use your regular Windows account. Stay signed in to Codex Desktop.

## 1. Get both files

Save these two files from the **Assets** section of [release 1.1.1](https://github.com/Tylerye/codex-desk/releases/tag/v1.1.1) in the same folder.

- [CodexDesk-1.1.1-win-x64.zip](https://github.com/Tylerye/codex-desk/releases/download/v1.1.1/CodexDesk-1.1.1-win-x64.zip) contains the app and updated engine.
- [SHA256SUMS.txt](https://github.com/Tylerye/codex-desk/releases/download/v1.1.1/SHA256SUMS.txt) contains release checksums.

**Code → Download ZIP** gives you the source. First installs and upgrades from 1.1.0 or earlier require the full app ZIP. The patch is only for compatible versions of the built-in updater.

**New user?** [Verify the ZIP](#verify) and continue to step 3.

<a id="upgrade"></a>
### If you already have Desk

1. [Verify the ZIP](#verify) before stopping the old version. Finish dictation and disable **Запускать вместе с Codex** (Start with Codex) in the old copy if enabled.
2. Select **Выйти** (Exit) in the Desk tray menu. The close button usually hides 1.0.4 and 1.1.0. On 1.0.3 use the close button. If you enabled persistent Skydive access using the script, [revoke it from the old folder](#skydive).
3. Keep the old folder intact. Back up `%LOCALAPPDATA%\CodexDesk\desk-v2.json` locally if present. For 1.0.3 also preserve `desk-v1.json`. These files contain preferences only.
4. Extract to a **separate folder**. If `LocalHome.txt` or `UseExistingSwitcher.flag` existed beside the old EXE, copy them beside the new EXE **before launching**. Leave them absent if you never used them.
5. Launch the new `CodexDesk.exe`. Check the active profile and account list, then select **Обновить** (Refresh). Under the same Windows account on the same PC, existing profiles should appear. If the list is empty, exit and check the paths and files in step 4 before adding or removing anything.
6. Once verified, update shortcuts, re-enable startup if desired and [set up Skydive from the new folder](#skydive) if needed.

**Rollback.** Disable startup in the new copy, exit and revoke its persistent Skydive access if applicable. With both apps closed, restore the saved preferences and launch the old copy. Refresh limits and restore shortcuts and Skydive access as needed. Version 1.0.4 uses its own quota cache. Rolling back cannot restore deleted profiles.

### Requirements

- Windows 10 or 11 x64 with .NET Framework 4.8 and the system `winsqlite3.dll`.
- [Microsoft Visual C++ Redistributable x64](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist/) for the profile engine. Use Microsoft's download.
- For real profiles, sign in to Codex Desktop. Quota checks and sign-in need its bundled or a compatible standalone `codex.exe` CLI. No separate Switcher is required.
- The ZIP includes the .NET and Swift runtime files. Only [building from source](BUILD.md#english) requires development tools.

<a name="verify"></a>
## 2. Verify the ZIP

Open the download folder in File Explorer. Type `powershell` in the address bar and press Enter. Paste the entire block below. It only reads the files and compares the ZIP's SHA-256 to the matching entry in SHA256SUMS.txt.

```powershell
$zip = 'CodexDesk-1.1.1-win-x64.zip'
$actual = (Get-FileHash -LiteralPath $zip -Algorithm SHA256 -ErrorAction Stop).Hash
$pattern = '^[0-9a-fA-F]{64}\s+\*?' + [regex]::Escape($zip) + '$'
$lines = @(Get-Content -LiteralPath 'SHA256SUMS.txt' -ErrorAction Stop |
    Where-Object { $_ -cmatch $pattern })
if ($lines.Count -ne 1 -or $lines[0].Substring(0,64) -ne $actual) {
    throw 'SHA-256 verification failed'
}
'SHA-256 OK'
```

Continue only if you see `SHA-256 OK`. If verification fails, check that the downloads are from the same release and the browser didn't add `(1)` to either filename. Never run a mismatched download. [About Get-FileHash](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.utility/get-filehash)

Upgrading? [Return to the upgrade steps](#upgrade) before opening the new app.

## 3. Run Desk

Choose **Extract All** and select a new local folder you can write to. Open the nested `CodexDesk-1.1.1-win-x64` folder. Keep `Engine`, `Modules` and `Onest` next to `CodexDesk.exe`. If you move the app, move the whole folder.

To try demo mode, open PowerShell in the folder containing the EXE and run

```powershell
.\CodexDesk.exe --demo
```

Demo profiles are fictional. Exit the demo using **Выйти** in its tray menu and double-click `CodexDesk.exe` to start normally. Run the panel as a regular user.

<p align="center"><img src="images/welcome.png" width="390" alt="First launch with a sample address and the Connect account button"></p>

| Russian label | English | What to do |
| --- | --- | --- |
| Подключить аккаунт | Connect account | Check the displayed address, then connect the current sign-in |
| Проверить вход | Check sign-in | Sign in to Codex Desktop and retry |
| Аккаунты Codex → Добавить | Codex accounts → Add | Finish signing in through your browser |
| Сменить | Switch | Save your work first. Switching restarts Codex and interrupts its tasks |
| Удаление | Remove | Removes a saved local sign-in after confirmation. The active profile is protected |
| Закрепить | Keep on top | Keep the panel above other windows |
| Настройки → Диктовка | Settings → Dictation | Enable either shortcut, then click its key name to reassign it |
| Готов к запуску | Ready | The voice button is accessible. Tap Right Shift briefly to start |
| Ждет панель | Waiting for panel | Open the Skydive panel and tap your assigned shortcut |
| Запускать вместе с Codex | Start with Codex | Enable a per-user startup shortcut that waits for the desktop client |
| Проверить / Обновить | Check / Update | In Settings, expand **Запуск и обновления**, check for a release and confirm before restarting Desk |

## Troubleshooting

If limits fail to refresh, check connectivity, retry and read the hint on the affected profile. A failed poll alone does not establish that an account was blocked. If a switch is blocked, finish tasks, save your work and close programs launched from Codex. If needed, quit Codex with Ctrl+Q and retry without signing out.

For a different browser profile, choose **Аккаунты Codex → Добавить → Скопировать ссылку входа** (Copy sign-in link). Paste it into the desired browser profile on the same PC. Keep Desk open until you see **Профиль сохранен** (Profile saved). Use one fresh link per account and never share it.

You can enable dictation on the welcome screen. Drag the window by its background. Desk detects the bundled CLI in the registered Codex Desktop package.

If chat counters are empty, start a task in Codex and wait for a request. Chat rows depend on recent local events. If the profile engine fails to start, check the Engine folder and the Visual C++ x64 package. Avoid standalone DLL downloads. If the accounts differ, compare both addresses. Connect the current account or select its existing profile to keep the other profiles. Leave credential files untouched.

<a name="privacy"></a>
## Privacy, voice and updates

Profiles default to `%LOCALAPPDATA%\CodexDesk\Profiles`. A legacy setup with `UseExistingSwitcher.flag` shares the existing Switcher store, including local removals. Desk reads local chat metadata and counters. Quota checks contact the service through Codex. Never share credentials, session logs or real account screenshots.

Left Shift works in the active Codex window. Right Shift requires a visible Skydive panel. Desk starts without asking for administrator rights. If Settings → Диктовка shows **Нужен доступ** (Access required), choose **Разрешить доступ к Skydive** and approve only Skydive.Voice.exe. This lasts until Desk closes. Exiting Desk stops its helpers but does not stop recording in the target app.

By default, closing the window hides it in the tray. Choose **Выйти** (Exit) in the tray menu before replacing files or changing access. Moving from 1.0.3 requires the full ZIP. Both shortcuts, startup with Codex and automatic GitHub checks are off by default. When startup is enabled, exiting Desk leaves a small process waiting for a new Codex instance. Disable it in Settings to remove the startup shortcut. Update checks can run manually, on startup of Desk or Codex and once a day. A compatible patch requires confirmation and signature verification. If a full build is needed, follow the release instructions and preserve existing local files.

<a name="skydive"></a>
## Right Shift after a restart

Skip this step if Right Shift already works without repeated prompts. You can give Windows one-time permission to run a protected copy of Skydive.Voice with elevated rights. This on-demand task is scoped to the current user and stores no password. The helper exits with Desk.

1. [Verify the full ZIP](#verify), extract it to its final location and exit Desk.
2. Type powershell in that folder's address bar and press Enter. Run the command below and approve Windows PowerShell as the same user.

~~~powershell
.\Skydive-Access.ps1 -Mode Enable
~~~

3. Start Desk normally, enable Skydive dictation and tap Right Shift on the visible panel. Test again after restarting Desk. If your Windows policy blocks scripts, keep using manual access. Leave Windows protections in place.

**Revoke access** before moving or manually replacing the build. Exit Desk and run the following from the same directory in elevated x64 Windows PowerShell. This removes the task and protected copy. A new build requires fresh consent.

~~~powershell
.\Skydive-Access.ps1 -Mode Remove
~~~
