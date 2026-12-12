# Отчёт проверки офлайн-установщика (v2.0.2)

## Проверено после финальной сборки

1. **Компиляция и упаковка (`BUILD.cmd`)**:
   - Компиляция `Setup.cs` + `SelfTests.cs` (`/warn:4`, Windows x64, .NET Framework 4.7.2, `app.ico` + `setup.manifest`): **0 предупреждений, код выхода 0**.
   - Компиляция `Pack.cs`: **0 предупреждений, код выхода 0**.
   - Упаковка 44 проверенных по SHA-256 артефактов (24 файла клиента Phoenix, перепакованных нативным GZip, `sunbird.exe`, `phoenix.dll`, `version.txt`, 17 плагинов) в единый PE-overlay `Phoenix-Sunbird-Setup.exe`: **282 261 007 байт (269.2 МБ), код выхода 0**. Без зависимости от системного `tar.exe` / Zstandard на Windows 10.
   - Заголовок и размер stub-деинсталлятора: **154 112 байт (150 КБ)**.

2. **Автотесты (`Phoenix-Sunbird-Setup.exe --self-test`, 10/10 PASS, код выхода 0)**:
   - `1. PASS bundle_toc_and_entries (44 artifacts, pure .NET GZip, no tar.exe)` — проверка футера `PXSBBND1`, SHA-256 оглавления, всех 44 ресурсов и защиты от path traversal.
   - `2. PASS fresh_offline_install_binaries` — полная офлайн-распаковка Phoenix `0.1.0.2498`, Sunbird `0.8.0` (`sunbird.exe`, `phoenix.dll`, `version.txt`) с проверкой версий и SHA-256 в изолированной песочнице.
   - `3. PASS uninstaller_stub_extracted (154112 bytes)` — извлечение компактного деинсталлятора (150 КБ вместо 273 МБ) с валидным PE-заголовком `MZ`.
   - `4. PASS plugins_and_settings_default_no_catppuccin` — все 17 плагинов установлены с проверкой SHA-256 и включены, применены настройки (`fakenitro`, `message-logger` RAM-only, `translate` RU/Google, `no-ads`, `no-telemetry`, `spotify-tweaks`, `more-quick-reactions=5`, `ShowHiddenThings`), `staff=false`, `remote_shell=false`, тема `Catppuccin Mocha` **НЕ включена** по умолчанию.
   - `5. PASS launcher_conf_and_shortcuts` — `launcher.conf` (`onboarded=true`, `auto_update=true`, `patch_build_expiry=true`, `auto_start=false`, `developer_mode=false`) и ярлыки на рабочем столе и в меню «Пуск».
   - `6. PASS reinstall_catppuccin_merge_and_backup` — повторная установка с галкой `Catppuccin Mocha` и `auto_start=true` включает тему, сохраняет пользовательские сторонние плагины, делает резервную копию прежнего `plugins.json` и не трогает обычный Discord.
   - `7. PASS corrupt_or_unpacked_exe_rejected` — повреждённый или неполный EXE отвергается до начала изменений.
   - `8. PASS cancellation_and_temp_cleanup` — отмена установки корректно очищает временные папки.
   - `9. PASS uninstall_keep_user_data` — удаление программных файлов и ярлыков с сохранением настроек/плагинов и без затрагивания обычного Discord.
   - `10. PASS uninstall_full_wipe_preserves_legacy_discord` — полное удаление данных Phoenix без затрагивания обычного Discord.

3. **Визуальная проверка UI (`--screenshot`)**:
   - Проверено реальное окно установщика: тёмная тема Discord, чёткая high-DPI иконка Phoenix (16–256px), выравнивание чекбоксов, отсутствие обрезанного текста, ссылка на список из 17 плагинов, скруглённый прогресс-бар и кнопки.

## Что не проверялось на этой машине

- Реальная установка с записью в реестр и живым входом в аккаунт на чистой Windows 10/11 VM (на машине не запускалась живая установка поверх профиля владельца, чтобы не затронуть действующий клиент).
