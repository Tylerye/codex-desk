[← Codex Desk](../README.md) · [English](#english)

# Разработка Codex Desk

## Сборка из исходников

На Windows x64 нужны PowerShell 7.4+, .NET 10 SDK x64, Swift 6.3.3, инструменты сборки MSVC x64 и Windows SDK. Открой Developer PowerShell x64, проверь доступность команд `swiftc`, `clang`, `link.exe` и `pwsh`. Используй пути без кириллицы для компилятора, исходников и временной папки. Скрипт вызывает Clang и swiftc напрямую, без Swift Package Manager. Из корня репозитория запусти

```powershell
pwsh -NoProfile -File scripts/build.ps1
pwsh -NoProfile -File scripts/check.ps1
pwsh -NoProfile -File scripts/package.ps1
```

Скрипт собирает Swift-хост из `native`, адаптер на .NET 10, интерфейс WPF, оба модуля диктовки и переносимую папку `out/CodexDesk-win-x64`. Для новой сборки укажи свободный путь через `-Output`, затем передай тот же каталог как `-Path` проверкам и упаковке. Активная установка никогда не перезаписывается сборщиком. Исполняемые файлы и рабочие данные не входят в репозиторий.

Сборка и приемка обновления проверяют хеши и запускают автономную проверку `SwitcherHost.exe --desk-protocol`. Для сборки с исправлением опроса активного аккаунта нужен `desk-host-110.3`. Старые хосты несовместимы. Используй только доверенные файлы. Для автономной сборки с уже проверенным комплектом Swift передай в build.ps1 параметр `-NativeDirectory` с каталогом SwitcherHost.exe, его DLL и лицензий. Для нестандартного SDK используй `-DotnetRoot`. Отдельный установленный SDK на пользовательском компьютере не требуется.

Проверка сохранности входа при конкурентной записи входит в `scripts/check-native.ps1`. Передай `-Bin` с папкой core.obj от compile-host.ps1 и `-Runtime` с папкой Engine/Native новой сборки. Тест использует вымышленные профили во временной папке.

Для повторной локальной сборки с проверенным ZIP 1.0.4, 1.0.3, 1.0.2, 1.0.1 или 1.0.0 параметр `-RuntimeArchive` берет из него среды выполнения после проверки SHA-256. Панель, мост и Swift-хост собираются заново. Нужны компиляторы Swift и C++ и Windows SDK. Этот путь проверен на PowerShell 7.7 с комплектным Roslyn. При изменении Swift или адаптации под другой runtime нужна полная сборка.

## Проверки и границы поддержки

Тесты работают на имитации управления профилями и изолированном пустом профиле для проверки запуска Swift. Ключ `-SkipUI` исключает оконный прогон в среде без рабочего стола. Проверки не переключают реальные аккаунты. В приложении предусмотрены режимы `--demo`, `--preview`, `--test`, `--ui-test`, `--pipe-test`. Режим превью пишет картинки вымышленных данных в новый пустой каталог, из которого его вызвали. `--screen-test` проверяет невидимое демоокно на подключенных дисплеях. Проверка `--voice-test` запускает два изолированных процесса без доступа к клавиатуре и микрофону, `--voice-status` показывает подключение модулей работающего экземпляра. Для проверки чтения на реальной установке отдельно есть `--read-check`, он выводит только счетчики.

Целевая платформа — Windows 10/11 x64. macOS, Linux, Windows ARM64 и 32-битные Windows не проверены. Перед коммитом проверь индекс через `pwsh -File scripts/check-source.ps1 -Index`. Для релиза отдельно проверь добавление и смену входа на тестовом профиле, доступность нужных версий Desktop и совместимость драйвера экранов. Формат локальных счетчиков Codex может измениться при обновлении.

Для проверки отката и несовместимого хоста запусти `pwsh -File scripts/check-upgrade.ps1 -Path <папка-сборки> -PreviousZip <полный-ZIP-1.0.4>`. Скрипт проверяет SHA-256 архива, использует временные настройки и оставляет каталог проверки для разбора. Штатный `scripts/check.ps1` проверяет опросы с имитатором CLI, локальную замену файлов и откат без подписи и повышения прав.

Это независимая утилита. Оригинальный код Codex Desk доступен по Apache-2.0. Сохраняй [LICENSE](../LICENSE), [NOTICE](../NOTICE) и [уведомления сторонних авторов](../THIRD_PARTY.md) при распространении. Проект не связан с OpenAI. Лицензия исходного кода не предоставляет прав на чужие товарные знаки. Перед выпуском проверь распакованный архив командой `pwsh -NoProfile -File scripts/check.ps1 -Path <папка>` на машине без Swift в PATH.

<a name="english"></a>
## Build and test on Windows

[English overview](../README.en.md) · [Install a release](INSTALL.en.md)

A full source build needs Windows x64, PowerShell 7.4 or later, .NET 10 SDK x64, Swift 6.3.3, MSVC x64 build tools and the Windows SDK. Use Developer PowerShell x64 with swiftc, clang, link.exe and pwsh in PATH. Use ASCII paths for the compiler, sources and temp directory. From the repository root run

~~~powershell
pwsh -NoProfile -File scripts/build.ps1
pwsh -NoProfile -File scripts/check.ps1
pwsh -NoProfile -File scripts/package.ps1
~~~

The build uses a fresh output folder. Pass -Output to build.ps1 and the same directory as -Path to check.ps1 and package.ps1 for subsequent builds. To use a prebuilt native runtime, pass -NativeDirectory with SwitcherHost.exe, its DLLs and licenses. Use -DotnetRoot for a custom SDK. For this specific release, -RuntimeArchive accepts the verified full 1.0.4, 1.0.3, 1.0.2, 1.0.1 or 1.0.0 ZIP. That path rebuilds the C# components and the Swift host. Only runtime files are reused. Swift, MSVC and the Windows SDK are required. It requires PowerShell 7.4 or later with a compatible Roslyn. Changes to Swift require a full build.

Use --demo for sample profiles, --preview in a new empty folder for screenshots, and --smoke for a short offline startup test. The --voice-test fixture does not install keyboard handlers or access a microphone. The -SkipUI switch excludes window tests on headless systems. Real sign-in and voice behavior require separate manual testing.

Run scripts/check-source.ps1 -Index before committing. A public release needs a review of the package, third-party notices, trademarks and all screenshots. Never package a live installation or a signing key.

## Skydive

**Для самостоятельной сборки.** В готовом ZIP уже есть [упрощенная настройка](INSTALL.md#skydive). Если после перезапуска Desk снова нужен доступ, можно один раз разрешить запуск защищенной копии Skydive.Voice для своей учетной записи Windows. При обычной установке эта задача не создается. На компьютере с несколькими пользователями каждый настраивает доступ отдельно. Требуется учетная запись с правом повышения до администратора.

Закрой Desk. В обычном PowerShell из корня исходников укажи каталог установленной программы и каталог своей проверенной сборки. Не вычисляй эталонные хеши по неизвестной установке. Выполни проверку и сверь параметры до подтверждения Windows.

~~~powershell
$desk = Read-Host 'Installed Desk directory'
$build = Read-Host 'Verified build directory'
$sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$script = (Resolve-Path .\scripts\skydive-access.ps1).Path
$deskHash = (Get-FileHash -LiteralPath "$build\CodexDesk.exe").Hash
$voiceHash = (Get-FileHash -LiteralPath "$build\Modules\Skydive.Voice.exe").Hash
$ps = "$env:windir\System32\WindowsPowerShell\v1.0\powershell.exe"
& $ps -NoProfile -File $script -Mode Check -DeskRoot $desk -DeskHash $deskHash -VoiceHash $voiceHash
if ($LASTEXITCODE) { throw 'Check failed' }
~~~

После проверки запусти установку из того же окна. Подтверди запрос Windows PowerShell под тем же пользователем.

~~~powershell
$options = @('-NoProfile','-File',('"'+$script+'"'),'-Mode','Install','-DeskRoot',('"'+$desk+'"'),'-DeskHash',$deskHash,'-VoiceHash',$voiceHash,'-ExpectedSid',$sid)
$setup = Start-Process -FilePath $ps -ArgumentList $options -WindowStyle Hidden -Verb RunAs -Wait -PassThru
if ($setup.ExitCode) { throw 'Installation failed' }
~~~

Задача «Codex Desk Skydive» с идентификатором пользователя запускается по запросу. Расписания и сохраненного пароля нет. Папка в Program Files содержит модуль и файл desk.pin с путем и SHA-256 Desk. При отключении диктовки Skydive или закрытии Desk модуль завершается. Проверь правый Shift на открытой панели до и после перезапуска Desk.

**Отзыв доступа.** Закрой Desk. В Windows PowerShell x64 с правами администратора из корня исходников выполни команду ниже. Она удаляет задачу и ее файлы. Перед ручной заменой или переносом сборки отзови доступ. Если хеши или путь изменились, Desk перейдет в обычный режим.

~~~powershell
.\scripts\skydive-access.ps1 -Mode Remove
~~~

**English.** For the release ZIP follow the [shorter setup guide](INSTALL.en.md#skydive). These steps cover a local source build. This optional local setup grants persistent permission for one protected Skydive helper. Close Desk, run the first block from the source root with a trusted build, then run the second in the same shell and approve Windows PowerShell once. Only the helper runs elevated. The on-demand task has no triggers or stored password. Restart Desk and test Right Shift with the Skydive panel open. To revoke access or before manually replacing or moving the build, close Desk and run the last command in elevated x64 Windows PowerShell as the same user. Changed paths or hashes cause Desk to fall back to regular access.
