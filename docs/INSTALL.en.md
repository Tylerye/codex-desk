[← Codex Desk](../README.en.md) · [Русский](INSTALL.md) · **English** · [AI install prompt](../README.en.md#assistant)

# First launch on Windows

You can try the panel without a real sign-in or microphone. To see your own chats, sign in to Codex Desktop first. The app currently uses Russian labels. The table below translates the main controls.

## 1. Choose the right files

Open **Assets** on [release v1.0.0](https://github.com/Tylerye/codex-desk/releases/tag/v1.0.0) and save both files in the same folder.

| File | Purpose |
| --- | --- |
| `CodexDesk-1.0.0-win-x64.zip` | Full Windows x64 app, 58.3 MiB |
| `SHA256SUMS.txt` | Checksums for this release |

If the files aren't there yet, wait for the release. **Code → Download ZIP** contains source code. The built-in updater uses `Desk-win-x64.patch.zip`.

**Already using Desk?** Open the gear menu and click **Проверить** (Check). Don't extract over a working installation. Local files such as `LocalHome.txt` and `UseExistingSwitcher.flag` may connect that installation to existing data.

### Requirements

- Windows 10 or 11 x64 with .NET Framework 4.8 and the system `winsqlite3.dll`.
- [Microsoft Visual C++ Redistributable x64](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist/) for the profile engine. Use Microsoft's download.
- For real profiles, sign in to Codex Desktop. Quota checks and sign-in need its bundled or a compatible standalone `codex.exe` CLI. No separate Switcher is required.
- The ZIP includes the .NET and Swift runtime files. Only [building from source](BUILD.md#english) requires development tools.

<a name="verify"></a>
## 2. Verify the ZIP

Open the download folder in File Explorer. Type `powershell` in the address bar and press Enter. Paste the entire block below. It only reads the files and compares the ZIP's SHA-256 to both the checksum file and the pinned value for this version.

```powershell
$zip = 'CodexDesk-1.0.0-win-x64.zip'
$expected = 'FBEDDAC4C3156626518A507C6612B0045F505408CCD113C4D8AF4622F96B95B7'
$actual = (Get-FileHash -LiteralPath $zip -Algorithm SHA256 -ErrorAction Stop).Hash
$lines = @(Get-Content -LiteralPath 'SHA256SUMS.txt' -ErrorAction Stop |
    Where-Object { $_ -match '^[0-9A-Fa-f]{64}\s+\*?CodexDesk-1\.0\.0-win-x64\.zip$' })
if ($lines.Count -ne 1 -or $actual -ne $expected -or $lines[0].Substring(0,64) -ne $actual) {
    throw 'Stop: SHA-256 check failed'
}
'SHA-256 OK'
```

Continue only if you see `SHA-256 OK`. If verification fails, check that the downloads are from the same release and the browser didn't add `(1)` to either filename. Never run a mismatched download. [About Get-FileHash](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.utility/get-filehash)

## 3. Run Desk

Choose **Extract All** and select a new local folder you can write to. Open the nested `CodexDesk-1.0.0-win-x64` folder. Keep `Engine`, `Modules` and `Onest` next to `CodexDesk.exe`. If you move the app, move the whole folder.

To try demo mode, open PowerShell in the folder containing the EXE and run

```powershell
.\CodexDesk.exe --demo
```

Demo profiles are fictional. Close the demo and double-click `CodexDesk.exe` to start normally. Run the panel as a regular user.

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

If chat counters are empty, start a task in Codex and wait for a request. Chat rows depend on recent local events. If the profile engine fails to start, check the Engine folder and the Visual C++ x64 package. Avoid standalone DLL downloads. For a sign-in mismatch, verify the account in Codex and close other profile managers. Leave credential files untouched.

<a name="privacy"></a>
## Privacy, voice and updates

Profiles default to `%LOCALAPPDATA%\CodexDesk\Profiles`. A legacy setup with `UseExistingSwitcher.flag` shares the existing Switcher store, including local removals. Desk reads local chat metadata and counters. Quota checks contact the service through Codex. Never share credentials, session logs or real account screenshots.

Left Shift works in the active Codex window. Right Shift requires a visible Skydive panel. Desk starts without asking for administrator rights. If Settings → Диктовка shows **Нужен доступ** (Access required), choose **Разрешить доступ к Skydive** and approve only Skydive.Voice.exe. This lasts until Desk closes. Closing Desk stops its helpers but does not stop recording in the target app.

Both shortcuts, startup with Codex and daily GitHub checks are off by default. When startup is enabled, closing Desk leaves a small process waiting for a new Codex instance. Disable it in Settings to remove the startup shortcut. Update checks can run manually or once a day. A compatible patch requires confirmation and signature verification. If a full build is needed, follow the release instructions and preserve existing local files.
