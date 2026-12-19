<div align="center">

# Discord Phoenix + Sunbird — Установщик

**Удобный Windows x64 установщик официального Discord Phoenix `2.0.101321` + Sunbird `v0.8.5` с готовым набором из 17 настроенных плагинов.**

[![Latest Release](https://img.shields.io/github/v/release/typakon4/phoenix-sunbird-installer?style=for-the-badge&color=5865F2)](https://github.com/typakon4/phoenix-sunbird-installer/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/typakon4/phoenix-sunbird-installer/total?style=for-the-badge&color=23A55A)](https://github.com/typakon4/phoenix-sunbird-installer/releases)
[![Build](https://img.shields.io/github/actions/workflow/status/typakon4/phoenix-sunbird-installer/ci.yml?style=for-the-badge&label=CI%20Build)](https://github.com/typakon4/phoenix-sunbird-installer/actions)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078D6?style=for-the-badge)](https://github.com/typakon4/phoenix-sunbird-installer/releases/latest)
[![License](https://img.shields.io/github/license/typakon4/phoenix-sunbird-installer?style=for-the-badge)](LICENSE)

[English](README.md) | **Русский**

<br/>

### [⬇ Скачать Phoenix-Sunbird-Setup-Online.exe (~160 КБ, рекомендуется)](https://github.com/typakon4/phoenix-sunbird-installer/releases/latest/download/Phoenix-Sunbird-Setup-Online.exe)
[Полный офлайн-файл: Phoenix-Sunbird-Setup.exe (~271 МБ)](https://github.com/typakon4/phoenix-sunbird-installer/releases/latest/download/Phoenix-Sunbird-Setup.exe)

<br/>

<img src="docs/screenshot-ru.png" alt="Интерфейс установщика Discord Phoenix + Sunbird" width="560" />

</div>

---

## Особенности

- **Лёгкий онлайн-установщик (рекомендуется, ~160 КБ)** — внутри **нет вшитых `.exe` и `.dll`**, поэтому антивирусы срабатывают гораздо реже. Качает файлы напрямую с **официального CDN Discord** (`stable.dl2.discordapp.net`) и **GitHub Releases** со строгой проверкой **SHA-256** (с откатом на неизменяемый `v0.8.5` `site.tar.gz` через встроенный `.tar.gz` ридер — без `tar.exe` на Windows 10).
- **Полный офлайн-установщик тоже остался** — `Phoenix-Sunbird-Setup.exe` содержит все 46 файлов и распаковывает их нативным `.NET GZipStream` (без зависимости от `tar.exe` / Zstandard на Windows 10).
- **Без прав администратора** — ставится в `%LOCALAPPDATA%\DiscordPhoenix` и `%LOCALAPPDATA%\Sunbird` с включённым автообновлением Sunbird и `patch_build_expiry=true` в памяти (`Discord.exe` остаётся подписанным, **Krisp** работает штатно).
- **Обычный Discord не трогается** — клиент устанавливается параллельно, папка `%LOCALAPPDATA%\Discord` и старые ярлыки остаются нетронутыми.
- **17 плагинов обновлены под Sunbird `v0.8.5`** (`fakenitro` и `message-logger` из официального `sunbird-tools/plugins v0.5.1`).
- **Тема Catppuccin Mocha — по желанию** — выключена по умолчанию, включается одной галкой в установщике.
- **Чистое удаление через Windows** — без `cmd.exe ping & del` и `WScript.Shell` (используются нативный COM `IShellLinkW` и `MoveFileEx`).
- **Безопасная переустановка** — при повторном запуске делает бэкап `plugins.json` в `sunbird/backups/` и не удаляет сторонние плагины пользователя.
- **Русский и английский интерфейс** — автоопределение по языку Windows и переключатель `EN / RU` в углу.

---

## Почему ругается антивирус / SmartScreen и как проверить файл

Защитник Windows и SmartScreen иногда помечают **неподписанные** установщики и **апстримные файлы Sunbird** (`sunbird.exe` / `phoenix.dll`) как ложное срабатывание (false positive) на Windows 10 и 11. Причины две:
1. **Нет платной цифровой подписи (Authenticode) и мало скачиваний** — облачный ML Defender / SmartScreen настороженно относится к новым неподписанным EXE.
2. **Принцип работы самого Sunbird** — `sunbird.exe` загружает `phoenix.dll` в процесс `Discord.exe` при запуске (подтверждено разработчиками в `sunbird-tools/sunbird`: issue `#584`, `#297`, `#322`).

**Что сделано в `v2.1.0`, чтобы свести срабатывания к минимуму:**
- Добавлен **`Phoenix-Sunbird-Setup-Online.exe` (~160 КБ)** без единого вшитого бинарника.
- Вместо стороннего зеркала используется **официальный CDN Discord (`stable.dl2.discordapp.net`)** для Phoenix `2.0.101321`.
- Убраны шаблонные триггеры эвристики: `WScript.Shell` заменён на `IShellLinkW`, `cmd.exe ping & del` заменён на `MoveFileEx`, добавлены полные метаданные PE-сборки.
- Релизы собираются прозрачно на **GitHub Actions** с `SHA256SUMS.txt` и криптографическим подтверждением сборки (**Build Provenance Attestation**).

**Не отключайте Защитник Windows глобально.** Лучше проверьте подлинность скачанного файла:

```powershell
# 1. Сверить SHA-256 с файлом SHA256SUMS.txt из релиза
certutil -hashfile Phoenix-Sunbird-Setup-Online.exe SHA256

# 2. Проверить криптографическую аттестацию сборки GitHub Actions (нужен GitHub CLI)
gh attestation verify Phoenix-Sunbird-Setup-Online.exe --owner typakon4
```

При желании можно просмотреть весь код (`Setup.cs`, `SelfTests.cs`, `Pack.cs`), собрать EXE локально через `BUILD.cmd` или отправить ложное срабатывание на перепроверку в [Microsoft Security Intelligence](https://www.microsoft.com/en-us/wdsi/filesubmission).

---

## Встроенные плагины (17 шт.)

Управлять плагинами после входа: **Настройки Discord → Sunbird Settings → Plugins**.

| Плагин | Источник | Описание |
| :--- | :--- | :--- |
| `always-expand-roles` | Sunbird `v0.8.5` WASM | Всегда раскрывает полный список ролей в профиле |
| `bigger-stream-preview` | Sunbird `v0.8.5` WASM | Увеличивает превью трансляций при наведении |
| `call-timer` | Sunbird `v0.8.5` WASM | Таймер длительности голосового звонка |
| `desktop-themes` | Sunbird `v0.8.5` WASM | Поддержка тем (опциональная галка **Catppuccin Mocha**) |
| `fakenitro` | `sunbird-tools/plugins` `v0.5.1` WASM | Бесплатные эмодзи, стикеры и повышенное качество стримов |
| `game-activity-toggle` | Sunbird `v0.8.5` WASM | Быстрая кнопка статуса игры |
| `member-count` | Sunbird `v0.8.5` WASM | Счётчик участников и онлайна на серверах |
| `message-logger` | `sunbird-tools/plugins` `v0.5.1` WASM | Удалённые и изменённые сообщения (**только в ОЗУ**, без записи на диск) |
| `more-quick-reactions` | Sunbird `v0.8.5` WASM | 5 быстрых реакций вместо 3 |
| `no-ads` | Sunbird `v0.8.5` WASM | Скрывает рекламу Nitro, магазин, квесты и кнопку подарков |
| `no-telemetry` | Sunbird `v0.8.5` WASM | Отключает телеметрию и метрики Discord |
| `show-timeout-duration` | Sunbird `v0.8.5` WASM | Показывает оставшееся время таймаута |
| `spotify-tweaks` | Sunbird `v0.8.5` WASM | Не ставит Spotify на паузу в голосе и сохраняет статус при простое |
| `translate` | Sunbird `v0.8.5` WASM | Ручной перевод выбранных сообщений на русский через Google |
| `view-icons` | Sunbird `v0.8.5` WASM | Открывает аватарки и баннеры в полном размере |
| `ServerInfo` | Сторонний JS (`44cea245`) | Подробная информация о сервере |
| `ShowHiddenThings` | Сторонний JS (`44cea245`) | Показывает скрытые детали сервера (например, паузу инвайтов) |

> Личные аккаунты, токены, cookies, `staff` и `developer_mode` не копируются и выключены.

---

## Установка, удаление и сборка

1. Скачайте **`Phoenix-Sunbird-Setup-Online.exe`** со [страницы релизов](https://github.com/typakon4/phoenix-sunbird-installer/releases/latest) (либо офлайн-версию `Phoenix-Sunbird-Setup.exe`).
2. Запустите файл, при желании отметьте **Catppuccin Mocha** или **Запускать вместе с Windows** и нажмите **«Установить»**.
3. Нажмите **«Запустить Phoenix»** и войдите в свой аккаунт.

**Удаление:** **Параметры Windows → Приложения → Установленные приложения → Discord Phoenix + Sunbird → Удалить**, либо кнопка **«Удалить установленный»** внутри установщика.

**Сборка из исходников** (встроенным компилятором Windows `.NET Framework 4.x`):

```cmd
BUILD.cmd online
BUILD.cmd all
```

**Автотесты в изолированной песочнице:**

```powershell
Start-Process .\Phoenix-Sunbird-Setup-Online.exe -ArgumentList '--self-test', 'report.txt' -Wait -PassThru
```

Подробности: [TESTS.md](TESTS.md) • Сторонние лицензии: [THIRD-PARTY-LICENSES.md](THIRD-PARTY-LICENSES.md).
