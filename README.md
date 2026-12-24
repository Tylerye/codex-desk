**Русский** · [English](README.en.md) · [Установка](docs/INSTALL.md) · [Обновление](#upgrade) · [Скриншоты](#gallery) · [Промпты](#assistant)

[![Codex Desk 1.1.1 · Windows x64](docs/images/cover-ru.png)](https://github.com/Tylerye/codex-desk/releases/tag/v1.1.1)

**[Скачать 1.1.1 для Windows x64](https://github.com/Tylerye/codex-desk/releases/download/v1.1.1/CodexDesk-1.1.1-win-x64.zip)** &nbsp; · &nbsp; [SHA256SUMS.txt](https://github.com/Tylerye/codex-desk/releases/download/v1.1.1/SHA256SUMS.txt) &nbsp; · &nbsp; [Проверить ZIP](docs/INSTALL.md#verify) &nbsp; · &nbsp; [Выпуск](https://github.com/Tylerye/codex-desk/releases/tag/v1.1.1)

Codex Desk — независимая панель для Codex Desktop. Закрепи ее поверх окон, чтобы видеть запас лимитов и время до сброса. Выбери чат, чтобы посмотреть расход токенов. Интерфейс на русском языке.

<a id="upgrade"></a>
## Как перейти на 1.1.1

Теперь Desk проверяет лимиты текущего аккаунта через тот же вход, что и Codex Desktop. Если на карточке написано **Войди заново**, авторизуйся через Codex Desktop и подтверди профиль в Desk. При пометке **Нет ответа** сначала повтори проверку.

**Уже есть 1.1.0 или более ранняя версия?** Скачай полный ZIP по ссылке выше. В 1.1.1 обновился движок профилей, поэтому маленький патч не подойдет. Оставайся в аккаунте Codex.

1. [Проверь архив](docs/INSTALL.md#verify). Закончи диктовку, отключи автозапуск в старом Desk и выбери «Выйти» в меню трея.
2. [Сохрани настройки и пути](docs/INSTALL.md#upgrade). Распакуй архив в отдельную папку. Если включал постоянный доступ Skydive, следуй инструкции по переносу.
3. Открой новый `CodexDesk.exe`, проверь список профилей и обнови лимиты. Только после проверки переключи ярлыки. Старую папку оставь для отката.

**Первый запуск?** [Проверь и распакуй ZIP](docs/INSTALL.md#verify), войди в Codex Desktop и открой `CodexDesk.exe`. Сверь адрес и нажми «Подключить аккаунт». Посмотреть панель без входа можно командой `.\CodexDesk.exe --demo` из папки приложения.

<a id="gallery"></a>
## Где посмотреть остаток

В 1.1.1 лимиты текущего аккаунта видны над токенами. На вкладке «Все аккаунты» можно сравнить тарифы. Например, **1,6 из 2 (80%)** означает, что у двух профилей Plus в среднем осталось 80% лимита. Под шкалой указано время до ближайшего сброса.

<p align="center"><a href="docs/images/home.png"><img src="docs/images/home.png" width="36%" alt="Проекты, лимиты и расход токенов"></a> &nbsp; <a href="docs/images/totals.png"><img src="docs/images/totals.png" width="44%" alt="Средний остаток по тарифам"></a></p>

Если включить уведомления о низком остатке, Desk предупредит даже в трее. Порог можно выставить на 5%, 10% или 20%. Предложение сменить профиль и уведомления настраиваются отдельно.

<p align="center"><a href="docs/images/advice.png"><img src="docs/images/advice.png" width="42%" alt="Предложение при остатке 4%"></a> &nbsp; <a href="docs/images/suggestions.png"><img src="docs/images/suggestions.png" width="41%" alt="Пороги и уведомления"></a></p>

## Аккаунты списком или сеткой

Включи «По тарифам» и выбери сортировку по остатку, ближайшему сбросу или адресу. В сетке порядок идет сверху вниз по левой колонке, затем по правой. Для разных рабочих пространств с одной почтой смотри на тариф и короткую метку.

<p align="center"><a href="docs/images/accounts.png"><img src="docs/images/accounts.png" width="90%" alt="Сетка по тарифам"></a></p>

<p align="center"><a href="docs/images/list.png"><img src="docs/images/list.png" width="47%" alt="Список по тарифам"></a> &nbsp; <a href="docs/images/sorting.png"><img src="docs/images/sorting.png" width="47%" alt="Варианты сортировки"></a></p>

**Добавить профиль** можно без выхода из Codex. Нажми «Добавить», заверши вход в браузере и дождись «Профиль сохранен». Активный аккаунт останется прежним. **Смена профиля перезапускает Codex и прерывает задачи.** Сначала сохрани работу.

<p align="center"><a href="docs/images/add.png"><img src="docs/images/add.png" width="44%" alt="Добавление через браузер"></a> &nbsp; <a href="docs/images/switch.png"><img src="docs/images/switch.png" width="44%" alt="Подтверждение смены"></a></p>

<a id="themes"></a>
## Свои темы и клавиши

В «Оформление → Мои темы» нажми плюс, чтобы сохранить цвета, шрифт и значки. На этом ПК можно хранить до пяти тем. В демо они сохраняются до выхода.

<p align="center"><a href="docs/images/compact.png"><img src="docs/images/compact.png" width="29%" alt="Темная тема"></a> &nbsp; <a href="docs/images/light.png"><img src="docs/images/light.png" width="29%" alt="Светлая тема"></a> &nbsp; <a href="docs/images/black.png"><img src="docs/images/black.png" width="29%" alt="Монохромная тема"></a></p>

<p align="center"><a href="docs/images/settings.png"><img src="docs/images/settings.png" width="29%" alt="Сохраненные темы"></a> &nbsp; <a href="docs/images/color.png"><img src="docs/images/color.png" width="29%" alt="Выбор цвета"></a> &nbsp; <a href="docs/images/icons.png"><img src="docs/images/icons.png" width="29%" alt="Значки"></a></p>

Диктовка изначально выключена. Включи нужный модуль и коротко нажми левый Shift в активном Codex или правый Shift при открытой панели [Skydive](docs/INSTALL.md#skydive). Клавиши можно заменить. В «Запуск и обновления» выбирается интервал проверки лимитов — 1, 2, 3 или 5 минут.

<p align="center"><a href="docs/images/keys.png"><img src="docs/images/keys.png" width="41%" alt="Назначение клавиш"></a> &nbsp; <a href="docs/images/startup.png"><img src="docs/images/startup.png" width="36%" alt="Параметры запуска"></a></p>

<a id="assistant"></a>
## Промпты для помощника

Раскрой нужный вариант и скопируй текст в помощника с доступом к твоему ПК.

<details>
<summary><strong>Установить впервые</strong></summary>

```text
Помоги впервые установить Codex Desk 1.1.1 для Windows x64.
https://github.com/Tylerye/codex-desk/releases/tag/v1.1.1
Скачай из Assets только CodexDesk-1.1.1-win-x64.zip и SHA256SUMS.txt. Сверь SHA-256 по точному имени файла. Если файла нет, строк несколько или хеш отличается, остановись.
Если Desk уже установлен, остановись и предложи инструкцию обновления.
Распакуй целиком в новую локальную папку.
Запусти только CodexDesk.exe --smoke без повышения прав. Сообщи версию, путь, код выхода и что проверить вручную. Не закрывай Codex, не открывай файлы входа, не переключай аккаунты, не меняй права или автозапуск и ничего не удаляй.
```

</details>

<details>
<summary><strong>Обновить установленный Desk</strong></summary>

```text
Обнови установленный Codex Desk до версии 1.1.1 для Windows x64.
https://github.com/Tylerye/codex-desk/releases/tag/v1.1.1
Скачай из Assets только CodexDesk-1.1.1-win-x64.zip и SHA256SUMS.txt. Сверь SHA-256 по точному имени файла. Если файла нет, строк несколько или хеш отличается, остановись.
Найди старую папку и версию. При нескольких копиях уточни нужную. Дождись, пока я закончу диктовку, отключу автозапуск и выйду из Desk через трей. Если есть постоянный доступ Skydive, объясни перенос по docs/INSTALL.md и дождись моего решения. Сохрани старую папку и локальную копию desk-v2.json, если есть.
Распакуй целиком в новую локальную папку. До запуска скопируй из старой папки LocalHome.txt и UseExistingSwitcher.flag, только если они есть.
Запусти только CodexDesk.exe --smoke без повышения прав. Сообщи версию, путь, код выхода и что проверить вручную. Не закрывай Codex, не открывай файлы входа, не переключай аккаунты, не меняй права или автозапуск и ничего не удаляй.
```

</details>

## Данные и помощь

На снимках вымышленные профили. Desk хранит входы локально и запрашивает лимиты через Codex. Перед отправкой снимка скрой почту и названия чатов. Никому не передавай файлы профилей и ссылки входа.

[Telegram](https://t.me/Tylerye) · [Issues](https://github.com/Tylerye/codex-desk/issues) · [Руководство](docs/START.md) · [Безопасность](SECURITY.md) · [Сборка](docs/BUILD.md) · [Apache 2.0](LICENSE) · [NOTICE](NOTICE) · [Third-party](THIRD_PARTY.md)
