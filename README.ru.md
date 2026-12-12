<div align="center">

# Discord Phoenix + Sunbird — Офлайн-установщик

**Удобный полностью офлайн Windows x64 установщик Discord Phoenix + Sunbird с готовым набором из 17 настроенных плагинов.**

[![Latest Release](https://img.shields.io/github/v/release/typakon4/phoenix-sunbird-installer?style=for-the-badge&color=5865F2)](https://github.com/typakon4/phoenix-sunbird-installer/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/typakon4/phoenix-sunbird-installer/total?style=for-the-badge&color=23A55A)](https://github.com/typakon4/phoenix-sunbird-installer/releases)
[![Build](https://img.shields.io/github/actions/workflow/status/typakon4/phoenix-sunbird-installer/ci.yml?style=for-the-badge&label=CI%20Build)](https://github.com/typakon4/phoenix-sunbird-installer/actions)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078D6?style=for-the-badge)](https://github.com/typakon4/phoenix-sunbird-installer/releases/latest)
[![License](https://img.shields.io/github/license/typakon4/phoenix-sunbird-installer?style=for-the-badge)](LICENSE)

[English](README.md) | **Русский**

<br/>

### [⬇ Скачать Phoenix-Sunbird-Setup.exe (последний релиз)](https://github.com/typakon4/phoenix-sunbird-installer/releases/latest/download/Phoenix-Sunbird-Setup.exe)

<br/>

<img src="docs/screenshot-ru.png" alt="Интерфейс установщика Discord Phoenix + Sunbird" width="560" />

</div>

---

## Особенности

- **Полностью офлайн в одном EXE (Windows 10 и 11)** — внутри уже лежат `Phoenix 0.1.0.2498`, `Sunbird 0.8.0` и все `17 плагинов`, распаковка идёт нативным .NET `GZipStream` с проверкой **SHA-256** каждого файла (не зависит от `tar.exe` / Zstandard на Windows 10, интернет не нужен).
- **Без прав администратора** — ставится стандартно в `%LOCALAPPDATA%\DiscordPhoenix` и `%LOCALAPPDATA%\Sunbird` с включённым автообновлением Sunbird и `patch_build_expiry=true` (работает в памяти, не ломает цифровую подпись `Discord.exe` и Krisp, убирает 14-дневную блокировку билда).
- **Обычный Discord не трогается** — клиент устанавливается параллельно, папка `%LOCALAPPDATA%\Discord` и старые ярлыки остаются нетронутыми.
- **17 плагинов готовы из коробки** — всё уже включено и аккуратно настроено (FakeNitro, перевод на русский через Google, MessageLogger только в ОЗУ без сохранения на диск, NoAds, NoTelemetry, Spotify Tweaks и др.).
- **Тема Catppuccin Mocha — по желанию** — выключена по умолчанию, включается одной галкой в установщике.
- **Нормальное удаление через Windows** — добавляется в **«Приложения и возможности»** с компактным деинсталлятором (`158 КБ`), где можно выбрать: сохранить настройки или удалить целиком.
- **Безопасная переустановка** — при повторном запуске делает бэкап `plugins.json` в `sunbird/backups/` и не удаляет сторонние плагины пользователя.
- **Русский и английский интерфейс** — язык определяется автоматически по Windows, плюс есть кнопка переключения `EN / RU` в правом верхнем углу.

---

## Встроенные плагины (17 шт.)

Управлять плагинами после входа: **Настройки Discord → Sunbird Settings → Plugins**.

| Плагин | Тип | Описание |
| :--- | :--- | :--- |
| `always-expand-roles` | Официальный WASM | Всегда раскрывает полный список ролей в профиле |
| `bigger-stream-preview` | Официальный WASM | Увеличивает превью трансляций при наведении |
| `call-timer` | Официальный WASM | Таймер длительности голосового звонка |
| `desktop-themes` | Официальный WASM | Поддержка тем (опциональная галка **Catppuccin Mocha**) |
| `fakenitro` | Официальный WASM | Бесплатные эмодзи, стикеры и повышенное качество стримов |
| `game-activity-toggle` | Официальный WASM | Быстрая кнопка статуса игры |
| `member-count` | Официальный WASM | Счётчик участников и онлайна на серверах |
| `message-logger` | Официальный WASM | Удалённые и изменённые сообщения (**только в ОЗУ**, без записи на диск) |
| `more-quick-reactions` | Официальный WASM | 5 быстрых реакций вместо 3 |
| `no-ads` | Официальный WASM | Скрывает рекламу Nitro, магазин, квесты и кнопку подарков |
| `no-telemetry` | Официальный WASM | Отключает телеметрию и метрики Discord |
| `show-timeout-duration` | Официальный WASM | Показывает оставшееся время таймаута |
| `spotify-tweaks` | Официальный WASM | Не ставит Spotify на паузу в голосе и сохраняет статус при простое |
| `translate` | Официальный WASM | Ручной перевод выбранных сообщений на русский через Google |
| `view-icons` | Официальный WASM | Открывает аватарки и баннеры в полном размере |
| `ServerInfo` | Сторонний JS | Подробная информация о сервере |
| `ShowHiddenThings` | Сторонний JS | Показывает скрытые детали сервера (например, паузу инвайтов) |

> Личные аккаунты, токены, cookies, `staff` и `developer_mode` не копируются и выключены.

---

## Установка и удаление

1. Скачайте **`Phoenix-Sunbird-Setup.exe`** со [страницы релизов](https://github.com/typakon4/phoenix-sunbird-installer/releases/latest).
2. Запустите файл, при желании отметьте **Catppuccin Mocha** или **Запускать вместе с Windows** и нажмите **«Установить»**.
3. Нажмите **«Запустить Phoenix»** и войдите в свой аккаунт.

**Удаление:** откройте **Параметры Windows → Приложения → Установленные приложения → Discord Phoenix + Sunbird → Удалить**, либо нажмите **«Удалить установленный»** внутри самого установщика.

---

## Сборка из исходников и автотесты

Никаких внешних SDK не требуется — собирается встроенным компилятором Windows (`.NET Framework 4.x`):

```cmd
BUILD.cmd
```

Запуск 10 автотестов в изолированной временной песочнице (реальный Discord и реестр не затрагиваются):

```powershell
Start-Process .\Phoenix-Sunbird-Setup.exe -ArgumentList '--self-test', 'report.txt' -Wait -PassThru
```

Подробный отчёт: [TESTS.md](TESTS.md) • Сторонние лицензии: [THIRD-PARTY-LICENSES.md](THIRD-PARTY-LICENSES.md).
