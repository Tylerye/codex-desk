[← Codex Desk](../README.en.md) · [Русский](INSTALL.md) · **English** · [AI install prompt](../README.en.md#assistant)

# First launch on Windows

You can try the panel without a real sign-in or microphone. To see your own chats, sign in to Codex Desktop first. The app currently uses Russian labels. The table below translates the main controls.

## 1. Choose the right files

Open **Assets** on [release v1.0.4](https://github.com/Tylerye/codex-desk/releases/tag/v1.0.4) and save both files in the same folder.

| File | Purpose |
| --- | --- |
| `CodexDesk-1.0.4-win-x64.zip` | Full Windows x64 app, 58.4 MiB |
| `SHA256SUMS.txt` | Checksums for this release |

**Code → Download ZIP** contains source code. Only the built-in updater uses `Desk-win-x64.patch.zip`.

**Upgrading from 1.0.3 or earlier requires the full ZIP.** Use the built-in updater only for compatible releases. To check for updates, open **Настройки → Запуск и обновления → Проверить**. If persistent Skydive access is configured, confirm one Windows prompt for Skydive.Voice.exe during a compatible update. Declining rolls back the update.

**For manual replacement**, first disable startup with Codex in the old version. Then [revoke any existing grant](#skydive). Finish dictation, choose **Выйти** in the tray menu (or close the window on 1.0.3), extract to a new folder and keep the old installation until you verify your profiles. If LocalHome.txt or UseExistingSwitcher.flag exists beside the old EXE, copy those files to the new folder before first launch. Check profiles and update shortcuts. Enable startup in the new copy if needed. Desk keeps the startup shortcut of an existing installation intact.

**Preference rollback.** On first launch 1.0.4 imports `desk-v1.json` into `desk-v2.json` under `%LOCALAPPDATA%\CodexDesk`. To roll back, disable startup in 1.0.4, choose **Выйти** and run the retained 1.0.3 copy. It reads the original file. Enable startup in the intended copy. To restore a backup, exit both versions and restore only the matching preference file. The shared login store is separate and does not roll back with these files.

### Requirements

- Windows 10 or 11 x64 with .NET Framework 4.8 and the system `winsqlite3.dll`.
- [Microsoft Visual C++ Redistributable x64](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist/) for the profile engine. Use Microsoft's download.
- For real profiles, sign in to Codex Desktop. Quota checks and sign-in need its bundled or a compatible standalone `codex.exe` CLI. No separate Switcher is required.
- The ZIP includes the .NET and Swift runtime files. Only [building from source](BUILD.md#english) requires development tools.

<a name="verify"></a>
## 2. Verify the ZIP

Open the download folder in File Explorer. Type `powershell` in the address bar and press Enter. Paste the entire block below. It only reads the files and compares the ZIP's SHA-256 to both the checksum file and the pinned value for this version.

```powershell
$zip = 'CodexDesk-1.0.4-win-x64.zip'
$expected = 'C4CE6E12D341720BA42BD81A013AE1047BDC0D7EEF4B7BD99B24B196D89935F4'
$actual = (Get-FileHash -LiteralPath $zip -Algorithm SHA256 -ErrorAction Stop).Hash
$lines = @(Get-Content -LiteralPath 'SHA256SUMS.txt' -ErrorAction Stop |
    Where-Object { $_ -match '^[0-9A-Fa-f]{64}\s+\*?CodexDesk-1\.0\.3-win-x64\.zip$' })
if ($lines.Count -ne 1 -or $actual -ne $expected -or $lines[0].Substring(0,64) -ne $actual) {
    throw 'Stop: SHA-256 check failed'
}
'SHA-256 OK'
```

Continue only if you see `SHA-256 OK`. If verification fails, check that the downloads are from the same release and the browser didn't add `(1)` to either filename. Never run a mismatched download. [About Get-FileHash](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.utility/get-filehash)

## 3. Run Desk

Choose **Extract All** and select a new local folder you can write to. Open the nested `CodexDesk-1.0.4-win-x64` folder. Keep `Engine`, `Modules` and `Onest` next to `CodexDesk.exe`. If you move the app, move the whole folder.

To try demo mode, open PowerShell in the folder containing the EXE and run

```powershell
.\CodexDesk.exe --demo
```

Demo profiles are fictional. Exit the demo using **Выйти** in its tray menu (or close the window on 1.0.3) and double-click `CodexDesk.exe` to start normally. Run the panel as a regular user.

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
| Ждет панель | Waiting for panel | Open Skydive. Try starting it manually before using Ctrl+Space |
| Запускать вместе с Codex | Start with Codex | Enable a per-user startup shortcut that waits for the desktop client |
| Проверить / Обновить | Check / Update | In Settings, expand **Запуск и обновления**, check for a release and confirm before restarting Desk |

## Troubleshooting

For a different browser profile, choose **Аккаунты Codex → Добавить → Скопировать ссылку входа** (Copy sign-in link). Paste it into the desired browser profile on the same PC. Keep Desk open until you see **Профиль сохранен** (Profile saved). Use one fresh link per account and never share it.

You can enable dictation on the welcome screen. Drag the window by its background. Desk detects the bundled CLI in the registered Codex Desktop package.

If chat counters are empty, start a task in Codex and wait for a request. Chat rows depend on recent local events. If the profile engine fails to start, check the Engine folder and the Visual C++ x64 package. Avoid standalone DLL downloads. If the accounts differ, compare both addresses. Connect the current account or select its existing profile to keep the other profiles. Leave credential files untouched.

<a name="privacy"></a>
## Privacy, voice and updates

Profiles default to `%LOCALAPPDATA%\CodexDesk\Profiles`. A legacy setup with `UseExistingSwitcher.flag` shares the existing Switcher store, including local removals. Desk reads local chat metadata and counters. Quota checks contact the service through Codex. Never share credentials, session logs or real account screenshots.

Left Shift works in the active Codex window. Right Shift requires a visible Skydive panel. Desk starts without asking for administrator rights. If Settings → Диктовка shows **Нужен доступ** (Access required), choose **Разрешить доступ к Skydive** and approve only Skydive.Voice.exe. This lasts until Desk closes. Exiting Desk stops its helpers but does not stop recording in the target app.

In 1.0.4, closing the window hides it in the tray by default. Choose **Выйти** (Exit) in the tray menu before replacing files or changing access. Moving from 1.0.3 requires the full ZIP. Both shortcuts, startup with Codex and automatic GitHub checks are off by default. When startup is enabled, exiting Desk leaves a small process waiting for a new Codex instance. Disable it in Settings to remove the startup shortcut. Update checks can run manually, on startup of Desk or Codex and once a day. A compatible patch requires confirmation and signature verification. If a full build is needed, follow the release instructions and preserve existing local files.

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
