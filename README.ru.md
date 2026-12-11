<div align="center">

  <a href="https://beso1227.github.io/Deltempo/">
    <img src="docs/social-preview.png" alt="Deltempo — точный очиститель Windows и оптимизатор памяти" width="100%" />
  </a>

  <br />

  # Deltempo: очиститель Windows с открытым исходным кодом, деинсталлятор приложений и оптимизатор памяти

  <p align="center">
    <strong>README:</strong>
    <a href="README.md">🇬🇧 English</a> ·
    <a href="README.es.md">🇪🇸 Español</a> ·
    <a href="README.zh-CN.md">🇨🇳 简体中文</a> ·
    <a href="README.hi.md">🇮🇳 हिन्दी</a> ·
    <a href="README.fr.md">🇫🇷 Français</a> ·
    <a href="README.pt-BR.md">🇧🇷 Português</a> ·
    <a href="README.ar.md">🇸🇦 العربية</a> ·
    <b>🇷🇺 Русский</b> ·
    <a href="README.ja.md">🇯🇵 日本語</a>
  </p>

  <p><strong>Бесплатный очиститель диска и оптимизатор ОЗУ с открытым исходным кодом для Windows 10 &amp; 11. Освобождайте 10–40+ ГБ: временные файлы, мусор из AppData и кэши шейдеров GPU — плюс глубокий деинсталлятор приложений и поиск дубликатов файлов. Нулевая телеметрия, без рекламы, без установщика.</strong></p>

  <p>
    <a href="https://github.com/Beso1227/Deltempo/releases/latest/download/Deltempo.exe"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/badges/download-windows.svg"><img alt="Скачать последнюю версию Deltempo для Windows" src="docs/assets/badges/download-windows.svg" height="48" /></picture></a>
    <a href="https://beso1227.github.io/Deltempo/"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/badges/official-website.svg"><img alt="Посетить официальный сайт Deltempo" src="docs/assets/badges/official-website.svg" height="48" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo/releases/latest/download/deltempo_cli.exe"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/badges/cli-installer.svg"><img alt="Скачать консольный CLI Deltempo без интерфейса" src="docs/assets/badges/cli-installer.svg" height="48" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/badges/star-repo.svg"><img alt="Поставить звезду Deltempo на GitHub" src="docs/assets/badges/star-repo.svg" height="48" /></picture></a>
  </p>

  <p>
    <a href="https://beso1227.github.io/Deltempo/downloads/"><picture>
      <source media="(prefers-color-scheme: dark)" srcset="https://beso1227.github.io/Deltempo/downloads-chart-dark.svg">
      <img alt="Загрузки Deltempo: накопительный итог после каждого релиза GitHub" src="https://beso1227.github.io/Deltempo/downloads-chart-light.svg" width="100%">
    </picture></a>
    <br>
    <a href="https://github.com/Beso1227/Deltempo/releases"><img alt="Total downloads (live)" src="https://img.shields.io/github/downloads/Beso1227/Deltempo/total?style=for-the-badge&amp;label=DOWNLOADS&amp;color=8B5CF6&amp;labelColor=16212B" height="28" /></a>
    <a href="https://beso1227.github.io/Deltempo/downloads/">Интерактивный график загрузок в реальном времени &rarr;</a>
  </p>

  <p>
    <a href="https://github.com/Beso1227/Deltempo/releases/latest"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/v/release/Beso1227/Deltempo?style=for-the-badge&label=RELEASE&color=00F2B0&labelColor=16212B"><img alt="Последний релиз" src="https://img.shields.io/github/v/release/Beso1227/Deltempo?style=for-the-badge&label=RELEASE&color=00F2B0" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo/actions/workflows/ci.yml"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/actions/workflow/status/Beso1227/Deltempo/ci.yml?style=for-the-badge&label=CI&logo=github&labelColor=16212B"><img alt="Статус сборки CI" src="https://img.shields.io/github/actions/workflow/status/Beso1227/Deltempo/ci.yml?style=for-the-badge&label=CI&logo=github" height="28" /></picture></a>
    <a href="docs/TESTING.md"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/tests-1872_passed-00F2B0?style=for-the-badge&label=QUALITY&labelColor=16212B"><img alt="Тесты: 1872 успешных, 0 ошибок" src="https://img.shields.io/badge/tests-1872_passed-00F2B0?style=for-the-badge&label=QUALITY" height="28" /></picture></a>
    <a href="LICENSE"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/license/Beso1227/Deltempo?style=for-the-badge&label=LICENSE&color=00F2B0&logo=github&labelColor=16212B"><img alt="Лицензия: MIT" src="https://img.shields.io/github/license/Beso1227/Deltempo?style=for-the-badge&label=LICENSE&color=00F2B0&logo=github" height="28" /></picture></a>
  </p>

  <p>
    <a href="https://dotnet.microsoft.com/"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/.NET-10-512BD4?style=for-the-badge&label=RUNTIME&logo=dotnet&logoColor=white&labelColor=16212B"><img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?style=for-the-badge&label=RUNTIME&logo=dotnet&logoColor=white" height="28" /></picture></a>
    <a href="https://learn.microsoft.com/dotnet/csharp/"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/C%23-14-239120?style=for-the-badge&label=LANGUAGE&logo=csharp&logoColor=white&labelColor=16212B"><img alt="C# 14" src="https://img.shields.io/badge/C%23-14-239120?style=for-the-badge&label=LANGUAGE&logo=csharp&logoColor=white" height="28" /></picture></a>
    <a href="#at-a-glance"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/windows_10_%2F_11_x64-0078D4?style=for-the-badge&label=PLATFORM&logo=windows&labelColor=16212B"><img alt="Поддержка платформы" src="https://img.shields.io/badge/windows_10_%2F_11_x64-0078D4?style=for-the-badge&label=PLATFORM&logo=windows" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo/releases/latest"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/portable_single--file-F59E0B?style=for-the-badge&label=BINARY&labelColor=16212B"><img alt="Переносимый однофайловый" src="https://img.shields.io/badge/portable_single--file-F59E0B?style=for-the-badge&label=BINARY" height="28" /></picture></a>
  </p>

  <p>
    <a href="#privacy"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/zero_telemetry-00F2B0?style=for-the-badge&label=PRIVACY&labelColor=16212B"><img alt="Нулевая телеметрия, 100% офлайн" src="https://img.shields.io/badge/zero_telemetry-00F2B0?style=for-the-badge&label=PRIVACY" height="28" /></picture></a>
    <a href="docs/THREAT_MODEL.md"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/STRIDE_hardened-8B5CF6?style=for-the-badge&label=SECURITY&labelColor=16212B"><img alt="Защищено по STRIDE" src="https://img.shields.io/badge/STRIDE_hardened-8B5CF6?style=for-the-badge&label=SECURITY" height="28" /></picture></a>
    <a href="docs/ARCHITECTURE.md#safety-pipeline"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/two--phase_verified-8B5CF6?style=for-the-badge&label=SAFETY&labelColor=16212B"><img alt="Двухфазная проверка безопасности" src="https://img.shields.io/badge/two--phase_verified-8B5CF6?style=for-the-badge&label=SAFETY" height="28" /></picture></a>
    <a href="docs/ARCHITECTURE.md"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/NT_kernel_native-0DD3BA?style=for-the-badge&label=MEMORY&labelColor=16212B"><img alt="Нативный движок памяти на ядре NT" src="https://img.shields.io/badge/NT_kernel_native-0DD3BA?style=for-the-badge&label=MEMORY" height="28" /></picture></a>
  </p>

  <p>
    <a href="#quick-start"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/one--line_install-00F2B0?style=for-the-badge&label=SETUP&labelColor=16212B"><img alt="Установка одной строкой" src="https://img.shields.io/badge/one--line_install-00F2B0?style=for-the-badge&label=SETUP" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/stars/Beso1227/Deltempo?style=for-the-badge&label=STARS&color=F59E0B&logo=github&labelColor=16212B"><img alt="Звёзды GitHub" src="https://img.shields.io/github/stars/Beso1227/Deltempo?style=for-the-badge&label=STARS&color=F59E0B&logo=github" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo/pulls"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/PRs_welcome-00F2B0?style=for-the-badge&label=CONTRIBUTING&labelColor=16212B"><img alt="PR'ы приветствуются" src="https://img.shields.io/badge/PRs_welcome-00F2B0?style=for-the-badge&label=CONTRIBUTING" height="28" /></picture></a>
  </p>

  <p>
    <sub>
      <a href="docs/ARCHITECTURE.md">Архитектура</a> &middot;
      <a href="docs/THREAT_MODEL.md">Модель угроз</a> &middot;
      <a href="docs/TESTING.md">Руководство по тестированию</a> &middot;
      <a href="docs/BENCHMARKS.md">Бенчмарки</a> &middot;
      <a href="docs/RELEASES.md">Процесс релизов</a> &middot;
      <a href="SECURITY.md">Политика безопасности</a> &middot;
      <a href="#quick-start">Быстрый старт</a>
    </sub>
  </p>

  <br />

  <video src="docs/deltempo.mp4" poster="docs/deltempo.webp" controls preload="metadata" width="100%"></video>

</div>

---

  <a id="at-a-glance"></a>

## Общий обзор

| Свойство | Значение |
| :--- | :--- |
| **Официальный сайт** | [beso1227.github.io/Deltempo](https://beso1227.github.io/Deltempo/) |
| **Платформа** | Windows 10 и 11 (64-битная / x64) |
| **Версия** | v4.1.0 (стабильный релиз) |
| **Лицензия** | Открытый исходный код ([MIT](LICENSE)) |
| **Интерфейсы** | Современный настольный GUI (WPF Fluent) и консольный CLI без интерфейса |
| **Распространение** | Переносимый однофайловый исполняемый файл (самодостаточный, установщик не требуется) |
| **Покрытие тестами** | 1872 автоматических тестов (100% успешных, 0 ошибок, 0 пропущено), состязательный фаззинг файловой системы |
| **Доступность CLI** | Команда `deltempo` устанавливается автоматически при первом запуске GUI — ручная настройка не требуется |
| **Телеметрия** | Нулевая телеметрия. Операции сканирования, очистки, работы с памятью и деинсталляции выполняются полностью офлайн |
| **Движок безопасности** | Двухфазное планирование (`SCAN → PLAN → PROTECT → REVALIDATE → CLEAN`) с 5 уровнями риска и транзакционным журналированием |
| **Обдуманные отказы** | Пути, которые выглядят как кэш, но на деле незаменимы, никогда не предлагаются в качестве целей — исходные кэши MSI, установки .NET SDK для пользователя, корневые каталоги производителей драйверов, `registry\src` Cargo, восстановление сессий Audacity. См. [§2.1](#21-what-deltempo-refuses-to-delete). |
| **Отчёт о занимаемом месте в AppData** | Отчёт только для чтения о том, сколько места действительно занято в AppData, от большего к меньшему — в приложении и через `deltempo appdata-report`. Он лишь сообщает: на обеих поверхностях нет ни одного пути удаления. |
| **Деинсталлятор приложений** | Массовый тихий деинсталлятор, движок BCU, очистка остатков в AppData и реестре, принудительная очистка неработающих приложений |
| **Точки восстановления** | Необязательные точки восстановления Windows перед деинсталляцией (управляет пользователь, по умолчанию отключено) |
| **Анализ служб** | Объясняет: *«Сломается ли что-то, если я это отключу?»* — с помощью 3 уровней вердиктов, офлайн-эвристик и мультимодельного ИИ |
| **Диспетчер процессов** | Список процессов в реальном времени с извлечением иконок приложений высокого разрешения и анализом потребления памяти |
| **Интеграция WinUtil** | Запуск [Chris Titus Tech WinUtil](https://christitus.com/win) (CTT) в один клик, от Chris Titus |
| **Движок памяти** | Нативные вызовы ядра Windows NT (`NtSetSystemInformation`, `EmptyWorkingSet`) |
| **Центр настроек** | Центр управления с 4 вкладками (*Обновления*, *Основные*, *Память*, *Хранилище и безопасность*) |
| **Страж трея** | Нативная иконка Win32 для высокого DPI (`LoadCrispTrayIcon`) с телеметрией ОЗУ в реальном времени и ускорением в один клик |
| **Темы и доступность** | Профессиональный светлый режим Porcelain Slate для комфорта глаз, тёмный режим Obsidian и полная поддержка RTL-компоновки для арабского языка |
| **Обновления** | Криптографически проверенные (SHA-256) каналы стабильных и бета-релизов с атомарным развёртыванием |


**Deltempo is the first Windows cleaning app built for the AI era** — with built-in AI analysis **and** full control by coding agents via MCP. AI agents inspect and propose; Deltempo's deterministic safety engine decides what can happen. Every destructive agent action goes through a dry-run plan and an explicit confirmation code, and every number Deltempo reports is measured — or explicitly marked unavailable.

One prompt connects any coding agent (Claude, Cursor, Copilot, and friends): Settings → **AI Agents (MCP)** → **Copy agent prompt**, paste it to your agent, and it finds the CLI, writes its own MCP config, and introduces itself with a health report. No separate server to install: `deltempo mcp` is a mode of the same portable CLI binary.

---

## Что такое Deltempo?

**Deltempo** — современный высокопроизводительный набор средств обслуживания Windows с открытым исходным кодом, созданный для безопасного освобождения дискового пространства, глубокой деинсталляции упрямого ПО, мониторинга влияния автозагрузки на запуск системы и оптимизации системной памяти. Он очищает временные кэши приложений, осиротевшие остатки установщиков, артефакты сборки и устаревшие системные журналы, не затрагивая личные документы, учётные данные браузера и критические компоненты операционной системы.

Традиционные утилиты очистки часто работают как непрозрачные «чёрные ящики», встраивают adware или оставляют после себя глубокие следы в реестре. Deltempo построен на **архитектуре «безопасность прежде всего»**: пути-кандидаты классифицируются по явным уровням риска, моделируются перед удалением, ограничиваются разрешёнными корнями каталогов и повторно проверяются непосредственно перед удалением для защиты от гонок файловой системы.

Помимо очистки диска, Deltempo включает низкоуровневые инструменты управления памятью ядра Windows NT для очистки списков страниц ожидания и обрезки неактивных рабочих наборов с помощью официальных системных вызовов Win32 и NT.

---

## ⚔️ Как Deltempo сравнивается с конкурентами

Большинство утилит очистки и оптимизации Windows либо встраивают коммерческий adware, либо требуют навязчивых фоновых служб, либо прячут ключевые функции за платной подпиской, либо опираются на устаревшие кодовые базы.

Deltempo полностью открыт, не содержит телеметрии и не требует установки; он предоставляет комплексный набор, сочетающий точную очистку, глубокую деинсталляцию ПО, управление памятью на уровне ядра и анализ служб автозагрузки.

| Возможность / Функция | **Deltempo** | **CCleaner** | **BleachBit** | **Bulk Crap Uninstaller** | **Windows Storage Sense** |
| :--- | :---: | :---: | :---: | :---: | :---: |
| **Лицензия и кодовая база** | **MIT, открытый исходный код (C# 14 / .NET 10)** | Проприетарная / коммерческая | GPLv3, открытый исходный код (Python/GTK) | Apache 2.0, открытый исходный код (.NET) | Проприетарная (Microsoft) |
| **Телеметрия и конфиденциальность** | **Нулевая телеметрия (100% офлайн)** | ⚠️ Трекеры и сбор данных | ✅ Нулевая телеметрия | Минимальная телеметрия | Диагностическая телеметрия Windows |
| **Встроенный adware / допродажи** | **Нет / никогда** | ⚠️ Исторически встроенный adware и допродажи | Нет | Нет | Нет |
| **Движок памяти** | **Нативное ядро NT (`NtSetSystemInformation`)** | ⚠️ Базовый (только в платном Pro) | ❌ Нет | ❌ Нет | ❌ Нет |
| **Глубокий деинсталлятор приложений** | **Тихая массовая деинсталляция + полное удаление остатков** | ⚠️ Базовый (глубокий — в платном Pro) | ❌ Нет | ✅ Комплексный | ❌ Только базовое «Программы и компоненты» |
| **Необязательные точки восстановления** | **Необязательно (на выбор пользователя, по умолчанию отключено)** | ⚠️ Автоматически / платная функция | ❌ Нет | Необязательно | Ручное системное переключение |
| **Анализ служб автозагрузки** | **Да («Сломается ли что-то?» — 3 уровня вердиктов)** | ❌ Простой список переключателей вкл/выкл | ❌ Нет | Подробный список в реестре | Базовые метрики диспетчера задач |
| **Очистка остатков** | **AppData, ProgramData, реестр и ярлыки** | ⚠️ Только в платном Pro | ❌ Нет | ✅ Ручной поиск в реестре | ❌ Нет |
| **Кэши разработчика и шейдеров** | **NuGet, npm, pip, Cargo, Gradle, шейдеры GPU** | ❌ Только браузеры и Windows | ⚠️ Частично | ❌ Нет | ❌ Нет |
| **Поиск больших файлов** | **Классифицировано ИИ (>50 МБ, по уровню риска)** | ❌ Базовый поиск файлов | ❌ Нет | ❌ Нет | Базовая разбивка по дискам |
| **Ремонт системных файлов** | **Встроенные SFC, DISM и CHKDSK** | ❌ Отдельная платная утилита | ❌ Нет | ❌ Нет | Ручной запуск командной строки |
| **Интеграция с WinUtil (Chris Titus)** | **Запуск с повышенными правами в один клик** (сторонний проект Криса Титуса) | ❌ Нет | ❌ Нет | ❌ Нет | ❌ Нет |
| **Современный интерфейс и комфорт для глаз** | **Obsidian Dark и Porcelain Slate Light (WPF)** | Устаревший / перегруженный | Устаревший интерфейс GTK2/3 | Устаревший интерфейс WinForms | Встроенные параметры Windows |
| **Полный паритет с CLI** | **Да (CLI `deltempo` с `--json` и dry-run)** | ⚠️ Ограниченный набор ключей | Базовый CLI | Базовый CLI | ❌ Нет |
| **Распространение** | **Переносимый однофайловый (68 МБ, без установщика)** | Требуется установщик и службы | Установщик или портативный zip | Требуется установщик и среда выполнения | Встроен в ОС |

---

## 🌟 Подробный разбор основных функций

### ✨ What's new in 4.1.0 — built for the AI era

- **Disk Map** — see every byte: pick any folder and size every file by its bytes (Treemap, Sunburst, Circles, and an isometric Disk City where height means staleness). Drill with breadcrumbs, filter with a query grammar (`size>500mb ext:mp4 used>1y`), watch live changes, and export CSV/SVG/PNG.
- **History that explains itself** — every scan is saved. Trends show what grew and shrank, folder budgets project breach dates, and the **Missing GB receipt** balances used space line-by-line with an explicit Unaccounted gap — never a made-up number.
- **Verified moves** — **Offload** copies to another drive, verifies every byte by SHA-256 read back from the destination, writes a manifest, and only then recycles the original. The opt-in **Undo Vault** keeps verified copies before batch recycling so a run can be restored byte-for-byte even after the Recycle Bin is emptied.
- **Duplicate hunting, two engines** — exact duplicates by staged SHA-256, plus **perceptual near-duplicates** (dHash) for resized/re-encoded images. Report-only by design.
- **Explainable Reclaim Score** — ranks reclaim opportunities by size, age, regenerability, duplicates, download marks, and backups elsewhere; unmeasured signals lower confidence instead of scoring zero. It sorts and explains — safety tiers still gate deletion.
- **Steam, solved honestly** — real `libraryfolders.vdf` parsing, measured install size next to Steam's own figure, and only the **shader cache** ever presented as reclaimable.
- **Misplaced-credential finder** — keys and `.env` files outside their homes, matched by name/location only. Contents are never read, and there is deliberately no delete button — only a confirmed rename into `.ssh`.
- **Verified-speed scanning** — single-pass enumeration, 20k-file fixture in ~1.2s end-to-end, plus an opt-in NTFS **$MFT turbo** walk (admin + NTFS, honest refusal otherwise).
- **Crash reporting that respects you** — a professional dialog with the redacted incident bundle: **Copy diagnostics**, **Copy log file**, **Open folder**, and **Report on GitHub** with a prefilled issue. Nothing uploads automatically; `deltempo diagnostics list|show|open` mirrors it in the terminal.
- **RAM, refined** — user trim-exclusion list (Settings → Memory) on top of the protected-process refusals, and **middle-click the tray icon** to purge standby memory instantly.
- **AutoClean with rails** — preview-only first run, per-run/weekly byte caps, an ask-first threshold, and a recorded run history. Unattended cleaning that can prove what it did.

### 1. 🧹 Точный очиститель хранилища с 26+ областями

Deltempo работает с временными данными в системном, разработческом и игровом окружении, не затрагивая пользовательские документы, активные токены аутентификации и личные настройки:

* **Системные области**: Пользовательский Temp (`%TEMP%`), Windows Temp (`C:\Windows\Temp`), Prefetch, кэши загрузок Windows Update (`SoftwareDistribution\Download`), остатки обновления Windows (`$WINDOWS.~BT`), кэши Delivery Optimization, Windows Error Reporting (`WER`), дампы памяти, а также кэши шрифтов и миниатюр.
* **Шейдеры GPU и игр**: Кэши NVIDIA App / GeForce Experience OTA и AMD Radeon Software, кэши шейдеров DirectX (`D3DSCache`), конвейеры Vulkan (`GLCache`), предварительное кэширование шейдеров Steam и веб-кэши лаунчера Epic Games.
* **Экосистема разработки**: Локальный кэш NuGet v3, кэш npm, кэш pip, кэш target-каталогов Cargo, кэши Gradle, временные снапшоты эмулятора Android Studio и кэши расширений VS Code.
* **Современные браузеры и коммуникации**: Профили Chromium (Chrome, Edge, Brave, Opera, Vivaldi, Arc) и Gecko (Firefox) — временные каталоги кэша, при этом **сеансы входа строго сохраняются**; медиа-кэши Discord, Slack и Spotify.
* **Защитный щит (>24 ч)**: Необязательный защитный механизм, исключающий любой файл, созданный или изменённый за последние 24 часа, чтобы не конфликтовать с активными фоновыми установщиками и запущенными редакторами.
* **Защита TOCTOU**: Проверяет границы файла, атрибуты и канонические пути непосредственно перед удалением, чтобы исключить гонки.
* **Обнаружение осиротевших приложений Store**: Каталоги AppData, чей пакет MSIX больше не установлен, определяются по двоичным данным репозитория `AppModel` — по разобранному имени семейства пакета, сопоставляемому по идентификатору издателя, — а не по эвристикам на основе имени каталога. Находки отмечаются как `LowRisk` и никогда не выбираются заранее для удаления.

<a id="21-what-deltempo-refuses-to-delete"></a>

### 2.1 Что Deltempo отказывается удалять

Очиститель, который знает только то, что безопасно удалять, опасен, потому что «временное» и «одноразовое» зачастую — одна и та же ложь. Несколько путей, которые поверхностно выглядят точь-в-точь как черновые каталоги сборки или загрузки, на деле являются несущими конструкциями, и Deltempo отказывается от них по самому устройству: эти пути отсутствуют в резолверах областей и независимо запрещены политикой `ProtectionPolicy`, поэтому ни одна настройка, ни один флаг и ни один параметр CLI не может их предложить:

| Отклонённый путь | Почему удаление разрушительно |
| :--- | :--- |
| `%ProgramData%\Package Cache`<br>`%WinDir%\Installer\$PatchCache$` | Исходные кэши MSI, необходимые `msiexec` для **восстановления** (**repair**) и **удаления** (**uninstall**) установленных продуктов. Их удаление навсегда делает невозможными Modify/Repair и деинсталляцию через «Программы и компоненты» на всей системе. |
| `%LOCALAPPDATA%\Microsoft\dotnet` | **Корень установки** .NET SDK и среды выполнения для пользователя (хосты `dotnet.exe`, `sdk\`, `packs\`, `shared\`), а не кэш. Удалять можно только временный черновик сборки `%TEMP%\.net`. |
| `C:\NVIDIA`, `C:\AMD`, `C:\Intel`, `C:\Realtek` | Сами корневые каталоги производителей, в которые установщик драйвера распаковывает содержимое. Запуск очистки в середине установки удалил бы данные, которые установщик ещё не израсходовал и не может получить повторно. Очистка нацелена только на конкретные подкаталоги подготовки. |
| `~\.cargo\registry\src` | **Распакованный** исходный код пакетов, с которым работает `cargo build --offline`. Его соседний каталог `registry\cache` очищается, а `src` — нет, потому что очистка одного без другого является операцией «всё или ничего», которую данная модель «по одной цели за раз» не позволяет безопасно выразить. |
| `%LOCALAPPDATA%\Audacity\SessionData` | Данные для **восстановления** несохранённых сессий, а не черновик. Их удаление уничтожает незавершённые записи, которые никогда не были сохранены. |
| `%ProgramData%\Microsoft\Windows Defender\Definition Updates\Backup` | Резервные копии определений Defender для **отката**. Их удаление лишает вас возможности вернуться к предыдущей версии определений после неудачного обновления. |
| `%LOCALAPPDATA%\Electronic Arts\EA Desktop\UserConfig` | Настройки приложения EA Desktop, а не кэш. |

Эти пути отклоняются дважды: они исключены из резолверов областей, *и* независимо запрещены политикой `ProtectionPolicy`. Поэтому регрессия резолвера, пользовательский набор правил или устаревшая запись в настройках не смогут вернуть их обратно.

Этот список зафиксирован в коде и покрыт тестами `CleanerServiceTests` — для каждого исключения есть тест, утверждающий, что путь отсутствует, *и* парное утверждение, доказывающее, что настоящий черновик из того же списка по-прежнему на месте, поэтому исправление не может превратиться в слишком широкое удаление.

---

### 2. 📦 Глубокий деинсталлятор приложений и очистка остатков

Забудьте об упрямом bloatware, наполовину удалённом ПО и неудобных мастерах деинсталляции:

* **Единый список приложений**: Сканирует как 64-битные, так и 32-битные ветви реестра (`HKLM`, `HKCU`), а также современные пакеты Windows Store (AppX/UWP). Показывает реальный размер установки, проверку издателя, версию и даты установки.
* **Необязательная точка восстановления системы**: В отличие от других утилит, которые принудительно создают медленную (2 минуты) точку восстановления или пропускают её полностью, Deltempo предоставляет полный контроль пользователю. Отдельный переключатель решает, создавать ли точку восстановления перед деинсталляцией (**по умолчанию отключено**).
* **Тихое массовое удаление нескольких приложений**: Выберите несколько приложений и запустите несопровождаемую деинсталляцию без десятков однообразных диалогов установщика.
* **Глубокая очистка остатков**: После завершения деинсталлятора приложения сканер Deltempo находит осиротевшие остатки:
  * Ветви реестра: `HKCU\Software\<Vendor>`, `HKLM\Software\<Vendor>`, `HKLM\Software\WOW6432Node\<Vendor>`.
  * Каталоги файловой системы: `%LocalAppData%\<App>`, `%AppData%\<App>`, `%ProgramData%\<App>`, `%ProgramFiles%\<App>`.
  * Записи автозагрузки и осиротевшие ярлыки меню «Пуск».
* **Принудительная очистка повреждённого ПО**: Если деинсталлятор сломан, отсутствует или выдаёт ошибки, Deltempo принудительно очищает все связанные каталоги файловой системы и корректно снимает регистрацию его ключей реестра.

---

### 3. ⚡ Нативный оптимизатор памяти на ядре Windows NT

В отличие от потребительских «чистильщиков ОЗУ», которые просто выгружают память в файл подкачки и замедляют работу компьютера, Deltempo использует нативные, документированные системные вызовы ядра Windows NT:

* **Сброс списка ожидания**: Вызывает `NtSetSystemInformation` с `SystemMemoryListInformation` (класс `80`), чтобы вернуть неиспользуемые закэшированные страницы из списка ожидания в пул доступной памяти для ресурсоёмких задач (игры, компиляция, рендеринг).
* **Обрезка неактивных рабочих наборов**: Использует `EmptyWorkingSet` с токенами доступа процесса с повышенными правами (`SeProfileSingleProcessPrivilege` и `SeDebugPrivilege`), чтобы освободить заброшенные рабочие наборы неактивных фоновых процессов.
* **Щит критических процессов**: Основные компоненты Windows (`csrss.exe`, `dwm.exe`, `explorer.exe`, `lsass.exe`, `services.exe`, `smss.exe`, `svchost.exe` и Windows Defender) автоматически защищаются и никогда не обрезаются.
* **Фоновое автоускорение**: Может отслеживать нагрузку на память в фоновом режиме и автоматически запускать очистку, когда использование физического ОЗУ превышает заданный пользователем порог (например, 85%).

---

### 4. 🧠 Диспетчер автозагрузки и анализ служб

Хватит гадать, какие программы замедляют загрузку вашего компьютера:

* **«Сломается ли что-то, если я это отключу?»**: Каждое приложение автозагрузки и фоновая служба анализируются с помощью интеллектуального значка с 3 уровнями вердикта:
  * 🟢 **SafeToDisable**: Удобные лаунчеры, обновляторы игр и коммуникационные приложения, которым не нужно запускаться вместе с Windows.
  * 🟡 **CautionNeeded**: Панели управления звуком, утилиты тачпада или ПО периферии, у которых горячие клавиши или меню трея могут не работать, пока их не открыть вручную.
  * 🔴 **EssentialKeep**: Антивирусные комплекты, агенты облачной синхронизации и резервного копирования или критически важные драйверы устройств.
* **Двойной конвейер анализа**:
  * **Офлайн-эвристики**: Мгновенная детерминированная классификация на основе цифровых подписей, проверенных данных издателей, путей к бинарным файлам и известных баз процессов.
  * **Необязательный ИИ от нескольких провайдеров**: Подробные оперативные сводки по запросу с поддержкой OpenAI, Anthropic Claude, Google Gemini, Groq, OpenRouter, Mistral, Cerebras, DeepSeek, GitHub Models, Hugging Face, Together AI и локальных офлайн-моделей (Ollama).
* **Настройки реестра, полностью обратимые**: Отключённые элементы безопасно хранятся в ключах реестра `Run_Deltempo_Disabled`. Любой элемент можно включить обратно одним щелчком.

---

### 5. 🔍 Инспектор больших файлов с классификацией ИИ

Узнайте, что действительно занимает место на диске:

* **Сканирование нескольких дисков**: Быстро сканируйте `C:\` или любой другой фиксированный диск в поисках файлов, превышающих настраиваемые пороги размера (>50 МБ, >100 МБ, >500 МБ, >1 ГБ).
* **Автоматическая разметка категорий**: Разумно группирует находки в архивы (`.zip`, `.rar`, `.7z`), образы дисков (`.iso`, `.vhd`), диски виртуальных машин (`.vmdk`, `.vhdx`), установщики (`.msi`, `.exe`), видео- и аудиофайлы, а также устаревшие файлы журналов.
* **Оценка риска безопасности**: Каждый большой файл оценивается с точки зрения безопасности, прежде чем вы к нему притронетесь, что предотвращает случайное удаление дисков гипервизора или важных игровых установок.

---

### 6. 🛠️ Восстановление системы Windows и интеграция CTT WinUtil

Диагностика и исправление повреждений операционной системы Windows прямо из интерфейса:

* **SFC (System File Checker)**: Выполняет `sfc /scannow` с повышенными правами для восстановления повреждённых системных файлов.
* **Обслуживание DISM**: Проверяет, сканирует и восстанавливает состояние хранилища компонентов Windows (`/Cleanup-Image /RestoreHealth`).
* **Базовый сброс WinSxS**: Очищает устаревшие версии хранилища компонентов, позволяя вернуть гигабайты после крупных обновлений Windows.
* **CHKDSK и сброс сети**: Планируйте проверку тома диска при следующей загрузке либо сбрасывайте кэш DNS и стеки Winsock одним щелчком.
 * **Chris Titus Tech WinUtil (CTT)**: Запуск в один клик открывает WinUtil в сеансе PowerShell с повышенными правами — для деблоатинга, отключения телеметрии и автоматической настройки winget. WinUtil — это **сторонняя утилита от [Chris Titus](https://christitus.com)**: она не входит в состав Deltempo и не охватывается аудитом Deltempo. См. [Уведомления о сторонних компонентах](THIRD-PARTY-NOTICES.md).

---

### 7. 📊 Диспетчер процессов в реальном времени

* **Нативное извлечение иконок в высоком DPI**: Живое извлечение чётких 32-битных иконок исполняемых файлов с помощью нативных функций Win32 `SHGetFileInfo` и `ExtractIconEx`.
* **Телеметрия памяти и PID**: Объём памяти процессов в реальном времени, идентификатор процесса, сведения об издателе и путь к файлу.
* **Безопасное завершение**: Защищённые процедуры завершения предотвращают случайную остановку критических системных процессов Windows.

---

### 8. 📊 Отчёт о занимаемом месте в AppData и обнаружение осиротевших приложений Store

`%LOCALAPPDATA%` и `%APPDATA%` — крупнейшие и наименее понятные потребители дискового пространства на типичной машине Windows, и именно здесь чаще всего живут самые разрушительные ошибки. По умолчанию Deltempo работает с ними только в режиме чтения.

* **Отчёт о месте, доступный только для чтения**: Разбивка от большего к меньшему того, что действительно занимает AppData, доступная по кнопке **AppData Report** в приложении и из `deltempo appdata-report` в CLI. Она измеряет, сортирует и отображает. Ни `--clean`, ни `--yes`, ни какого-либо пути удаления не существует ни на одной из поверхностей — намеренно, а не случайно.
* **Безопасность точек повторного разбора (reparse points)**: Устаревшие junctions совместимости AppData (`Application Data`, `Local Settings`) указывают обратно на `Local`. Проход через них повторно читает то же дерево и завышает итог, поэтому они пропускаются. Замерено на реальном профиле: эта поправка изменила показание с 59.5 GB на настоящие 32.6 GB по 123 папкам.
* **Осиротевшие приложения Microsoft Store**: `StoreAppOrphanResolver` читает репозиторий пакетов AppModel (ветви `HKCU` и `HKLM`) как двоичные данные и сопоставляет каждую папку в `LOCALAPPDATA\Packages` с её пакетом MSIX. Имя папки (`Name_PublisherId`) сверяется с ключом репозитория (`Name_Version_Arch_ResourceId_PublisherId`) разбиением по последнему подчёркиванию и сопоставлением по идентификатору издателя и префиксу имени. Если не открылась ни одна ветвь, резолвер ничего не возвращает вместо догадок. Осиротевшие записи отображаются как `LowRisk`, невыбранными, а `ProtectionPolicy` остаётся единственным источником истины об отказах.

> **Правильным ответом может быть «ничего».** На машине, где приложения из Store не удалялись, отчёт возвращает ноль осиротевших записей. Именно это и является ожидаемым поведением: функция оценивается по отсутствию ложных срабатываний, а не по объёму находок.

### 9. 🎨 Профессиональные темы для комфорта глаз и поддержка RTL на нескольких языках

Создано с дотошным вниманием к пользовательскому опыту:

* **Светлый режим для комфорта глаз**: Спокойная тема в стиле фарфора и сланца (`#F1F5F9`) в духе Fluent/macOS, полностью устраняющая напряжение глаз, заменяющая ярко-белые экраны и использующая контрастные акценты Ocean Azure (`#0284C7`).
* **Тёмный режим Obsidian**: Сдержанная тёмная тема «глубокого космоса» с яркими электрическими бирюзовыми акцентами, умеренным эффектом стекла (glassmorphism) и карточками с двойной рамкой.
* **Многоязычность (в процессе)**: Выбор языка для **английского, арабского, испанского, французского и немецкого**. Рабочая область Cleaner локализована, арабский получает нативную RTL-компоновку; модальные окна и остальные рабочие области пока не переведены.
* **Защита RTL-компоновки и чисел**: Арабский режим включает настоящее направление справа налево (RTL), строго сохраняя при этом формат слева направо для метрик, путей и индикаторов прогресса (`0.0 MB`, `32%`, `C:\...`), чтобы числа и статистика хранилища никогда не переставлялись и не искажались.

---

### 10. 🔔 Идеальный страж системного трея

* **Настоящая иконка Win32 для высокого DPI (`LoadCrispTrayIcon`)**: Использует прямое создание иконок Win32 GDI (`CreateIconIndirect`) с 32-битной ARGB-прозрачностью, обеспечивая кристально чёткую отрисовку на экранах с масштабированием 100%, 125%, 150%, 175% и 200%+ без размытия.
* **Живая телеметрия при наведении**: Показывает использование памяти в реальном времени во всплывающей подсказке трея: `RAM: 42% (13.4 GB / 31.9 GB)`.
* **Быстрые контекстные действия**: Щелчок правой кнопкой запускает **ускорение памяти в один клик** или **быструю умную очистку** без открытия главного окна.
* **Устойчивость к сбоям Explorer**: Слушает широковещательное сообщение Windows `TaskbarCreated` и автоматически восстанавливает иконку после перезапуска `explorer.exe`.

---

## 💻 Справочник CLI и автоматизация без интерфейса

Deltempo включает высокопроизводительный, CLI с поддержкой скриптов (`deltempo_cli.exe` или команда `deltempo`), предназначенный для задач по расписанию, системных администраторов и сред без интерфейса.

```powershell
# Показать цели очистки без удаления файлов (пробный прогон)
deltempo clean --dry-run

# Запустить безопасную очистку и отправить удалённые файлы в корзину Windows
deltempo clean --safe --recycle-bin

# Сбросить страницы ожидания из ОЗУ и обрезать рабочие наборы процессов
deltempo boost

# Глубокая деинсталляция приложения без создания точки восстановления
deltempo uninstall "Google Chrome" --silent --force

# Необязательное создание точки восстановления при деинсталляции
deltempo uninstall "Epic Games Launcher" --restore-point

# Вывести телеметрию системы и состояние памяти в структурированном JSON
deltempo status --json

# Посмотреть, что именно занимает AppData, от большего к меньшему (только чтение; удалить нельзя)
deltempo appdata-report --top 15
```

### Краткая справка по командам CLI

| Команда | Назначение | Основные ключи и параметры |
| :--- | :--- | :--- |
| `deltempo scan [filter]` | Сканировать цели в поисках одноразовых данных | `--json`, `--silent` |
| `deltempo clean [filter]` | Очистить одноразовые кэши | `--dry-run`, `--recycle-bin`, `--safe`, `--all`, `--json`, `--yes` |
| `deltempo smart-clean` | Быстрая очистка проверенных безопасных кэшей | `--dry-run`, `--json`, `--yes` |
| `deltempo deep-clean` | Автономная полная очистка (ОЗУ, DISM, области) | `--dry-run`, `--json`, `--yes` |
| `deltempo restore-points` | Просмотреть и удалить точки восстановления системы | `--clean`, `--all` (требует повышения прав) |
| `deltempo appdata-report` | Отчёт только для чтения о месте, занимаемом AppData, от большего к меньшему | `--json`, `--top <n>` — **ключей удаления не существует** |
| `deltempo duplicates [path]` | Поиск дубликатов на уровне байтов (трёхэтапное хеширование) | `--delete`, `--strategy` |
| `deltempo large [path]` | Сканировать диски в поисках файлов, занимающих место | `--min <size>`, `--type <cat>`, `--safe`, `--top <n>`, `--sort <size\|date>` |
| `deltempo large inspect <file>` | Проверить уровень риска файла и вердикт безопасности | `--json` |
| `deltempo large clean` | Отправить одноразовые большие файлы в корзину | `--dry-run`, `--yes`, `--safe-only` |
| `deltempo large delete <file>` | Отправить в корзину один конкретный файл | `--yes` |
| `deltempo force-delete <path>` | Принудительно удалить заблокированный или упрямый файл/каталог | `--terminate-lockers`, `--recycle`, `--dry-run`, `--retry <n>`, `--force-override` |
| `deltempo force-delete scan <path>` | Проверить стойкость к удалению, владельцев блокировок и уровень безопасности | `--json` |
| `deltempo force-delete pending` | Показать файлы, поставленные в очередь на удаление при следующей перезагрузке | `--json` |
| `deltempo boost` | Оптимизировать системную память через ядро NT | `--all`, `--standby`, `--cache`, `--workingsets`, `--json` |
| `deltempo procs` | Показать тяжёлые фоновые процессы свыше 20 МБ | `--json` |
| `deltempo procs trim <pid\|name>` | Обрезать рабочий набор одного процесса | `--json` |
| `deltempo procs kill <pid\|name>` | Завершить один вышедший из-под контроля фоновый процесс | `--json` |
| `deltempo uninstall <app>` | Глубокая деинсталляция и очистка остатков | `--dry-run`, `--force`, `--silent`, `--restore-point`, `--json` |
| `deltempo startup [list]` | Просмотреть приложения автозагрузки и их влияние на загрузку | `--high`, `--json` |
| `deltempo startup disable <app>` | Обратимо отключить программу автозагрузки | N/A |
| `deltempo startup enable <app>` | Восстановить отключённую программу автозагрузки | N/A |
| `deltempo repair [subcommand]` | Проверка целостности Windows и восстановление компонентов системы | `all`, `sfc`, `dism`, `winsxs`, `chkdsk`, `scanhealth`, `update`, `network` |
| `deltempo schedule` | Управление еженедельным обслуживанием через Планировщик задач | install / remove / status |
| `deltempo shell` | Управление интеграцией в контекстное меню Проводника | install / remove / status |
| `deltempo status` | Показать телеметрию системы и сведения о памяти | `--json` |
| `deltempo report [--deep]` | One-call measured PC health dossier | `--json` |
| `deltempo diagnostics [list\|show <id>\|open]` | Local crash incidents and bundles | `--json` |
| `deltempo mcp` | Local MCP server for coding agents (stdio) | — |
| `deltempo ask "..."` | Plain-words query; cleanup intent becomes a plan | `--root <path>`, `--json` |
| `deltempo test` | Самопроверка движка (API памяти, обнаруженные области) | N/A |
| `deltempo help` | Вывести полный справочник команд | N/A |
| `deltempo update [check]` | Проверить официальные релизы или применить обновление | `check`, `--dry-run` |
| `deltempo register` | Установить / проверить саму команду `deltempo` | `--status`, `--remove` |
| `deltempo unregister` | Удалить все артефакты, созданные `register` | N/A |
| `deltempo kill` | Закрыть запущенные фоновые экземпляры Deltempo | N/A |

**Глобальные параметры** применяются ко всем командам очистки: `--smart` / `--safe-only`, `--recycle-bin` / `-r`, `--unsafe` (отключает 24-часовой щит), `--dry-run` / `-d`, `--yes` / `-y`, `--json` / `-j`, `--silent` / `-s` и `--export <file>` для журнала аудита с отметкой времени.

---

  <a id="quick-start"></a>

## 🚀 Быстрый старт

> ### ⚡ Запуск одной строкой
>
> ```powershell
> irm https://beso1227.github.io/Deltempo/win | iex
> ```
>
> Скачивает последний релиз, проверяет его SHA-256, кэширует в `%LOCALAPPDATA%\Deltempo\bin` и запускает его.
> Предпочитаете консольный бинарник без интерфейса? Замените `win` на [`win-cli`](https://beso1227.github.io/Deltempo/).
>
> ### 💻 …и CLI тоже готов
>
> При первом запуске команда `deltempo` устанавливается за вас — работают `cmd.exe`, PowerShell и <kbd>Win</kbd>+<kbd>R</kbd>.
> После этого откройте **новое** окно терминала и выполните:
>
> ```powershell
> deltempo test        # самопроверка движка
> deltempo status      # живая телеметрия диска и ОЗУ
> deltempo register --status
> ```

### Вариант 1: Переносимый автономный исполняемый файл (рекомендуется)

1. Скачайте **`Deltempo.exe`** со страницы [последнего релиза](https://github.com/Beso1227/Deltempo/releases/latest).
2. Запустите `Deltempo.exe` напрямую (установщик не требуется, единый самодостаточный файл).
3. Нажмите **Сканировать сейчас** или **Глубокая очистка в один клик**, чтобы освободить место.

### Вариант 2: Одна строка в терминале (PowerShell)

Запустите последний релиз прямо из терминала — без браузера и установщика:

```powershell
irm https://beso1227.github.io/Deltempo/win | iex
```

Загрузочный скрипт скачивает последний `Deltempo.exe`, проверяет его SHA-256 по опубликованному `checksums.sha256`, кэширует в `%LOCALAPPDATA%\Deltempo\bin` и запускает его. Для консольного CLI-бинарника используйте точку входа `win-cli`:

```powershell
irm https://beso1227.github.io/Deltempo/win-cli | iex
```

Если манифест не удаётся прочитать или хеш не совпадает, установщик прерывается и не запускает ничего из скачанного — проверка никогда не пропускается. Обратите внимание: `iex` не принимает аргументов, поэтому цель выбирается точкой входа, а не ключом `-Cli`.

### Вариант 3: Команда `deltempo`

Вам никогда не придётся настраивать это вручную. При первом запуске Deltempo создаёт
CLI-бинарник для консольной подсистемы, добавляет его в ваш `PATH`, регистрирует
псевдоним <kbd>Win</kbd>+<kbd>R</kbd> и устанавливает функцию `deltempo` в ваши профили
PowerShell — и при обнаружении исправляет устаревшую регистрацию, оставшуюся от старой установки.

Две вещи, которые стоит знать:

- **Откройте новое окно терминала.** Уже открытые оболочки сохраняют `PATH`, с которым они были запущены.
- **Первый запуск офлайн?** Если консольный бинарник не удалось создать, ничего не
  регистрируется и наполовину установленной команды не остаётся. Настольное приложение
  при этом не затрагивается — при следующем успешном запуске попытка повторится.

Предпочитаете управлять этим самостоятельно? `deltempo register` выполняет то же самое по
запросу, а `deltempo unregister` удаляет все созданные артефакты. Используйте
`deltempo register --status`, чтобы увидеть, что именно установлено и на какой бинарник он указывает.

> Команды, затрагивающие защищённое системное состояние (`restore-points`, этап DISM в `deep-clean`),
> возвращают понятную ошибку и ненулевой код выхода при запуске из обычного терминала без повышения прав.
> Запускайте их из оболочки администратора или используйте настольное приложение.

---

<a id="privacy"></a>

## 🔒 Гарантия конфиденциальности и безопасности

Архитектура Deltempo основана на безопасности и конфиденциальности пользователя как на непреложных принципах:

1. **Гарантия нулевой телеметрии**: Deltempo **не содержит телеметрии**, а также аналитических библиотек, рекламных SDK и фоновых ping-трекеров. Регулярное сканирование, очистка, оптимизация памяти и деинсталляция выполняются **на 100% офлайн**.
2. **Детерминированный конвейер безопасности**:

   ```text
   ┌────────┐     ┌────────┐     ┌─────────┐     ┌────────────┐     ┌─────────┐
   │  SCAN  │ ──► │  PLAN  │ ──► │ PROTECT │ ──► │ REVALIDATE │ ──► │  CLEAN  │
   └────────┘     └────────┘     └─────────┘     └────────────┘     └─────────┘
   ```

   Файлы-кандидаты планируются, проверяются на соответствие границам защищённых каталогов («Документы», «Рабочий стол», репозитории кода, ключи SSH, учётные данные) и повторно валидируются непосредственно перед удалением.
3. **Защита от точек повторного разбора и обхода путей**: Точки junction каталогов NTFS, символические ссылки и точки монтирования томов автоматически отклоняются, чтобы предотвратить атаки обхода за пределы целевых границ.
4. **Граница локальных дисков**: Работа ограничена исключительно локальными фиксированными дисками; удалённые сетевые общие ресурсы и UNC-пути блокируются.
5. **Защита постоянного состояния в AppData**: Deltempo отказывается удалять *состояние* приложений, которое просто расположено внутри `AppData`. Запрещены базы синхронизации OneDrive, учётные данные Office и Outlook, хранилище диспетчера учётных данных Windows, списки недавних файлов (jump lists), ключевой материал SSH и GnuPG, а также кусты реестра оболочки `NTUSER.DAT` / `UsrClass.dat`. Это обеспечивается на уровне **каталога, а не только файла**: рекурсивный `Directory.Delete` удаляет целое поддерево одним системным вызовом и никогда не обращается к пофайловой защите, поэтому операции очистки остатков сначала обходят дерево в поисках защищённого потомка, ограничивают этот обход 5 000 каталогами, пропускают точки повторного разбора и **работают по принципу «закрыто по умолчанию»** (fail closed), если предел превышен.
6. **Криптографическая проверка релизов**: Автоматическая проверка обновлений требует HTTPS и сверяет SHA-256-дайджесты бинарников с подписанными манифестами релизов GitHub.

> Проверка подписи манифеста использует ECDSA P-256 со встроенным ключом-заглушкой, и ни она, ни проверка Authenticode пока не подключены к реальному пути обновления. Проверка SHA-256-дайджеста против файла релиза *при этом* применяется. В `docs/THREAT_MODEL.md` они перечислены как известные пробелы, а не как меры защиты.

---

## 🛠️ Сборка из исходного кода

### Предварительные требования

* Windows 10 или 11 (64-битная / x64)
* [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
* PowerShell 7+ или Windows PowerShell 5.1

### Компиляция и тестирование

```powershell
# Клонировать репозиторий
git clone https://github.com/Beso1227/Deltempo.git
cd Deltempo

# Скомпилировать всё решение в конфигурации Release
dotnet build deltempo.sln -c Release

# Проверить стиль кода так же, как это делает CI. Запускайте для deltempo.sln, а не для
# одного проекта: решение содержит WPF-приложение, Core, CLI и
# проект тестов, поэтому проверка по одному проекту покрывает лишь часть решения.
dotnet format deltempo.sln --verify-no-changes --no-restore

# Запустить набор автоматических тестов (1872 пройденных модульных и интеграционных тестов)
# xunit.v3 работает поверх Microsoft.Testing.Platform, который `dotnet test` из
# пакета SDK .NET 10 не может запустить ("Testing with VSTest target is no longer
# supported"). Соберите проект один раз, а затем вызовите исполняемый файл тестов напрямую.
dotnet build tests/Deltempo.Tests/Deltempo.Tests.csproj -c Release
./tests/Deltempo.Tests/bin/Release/net10.0-windows/Deltempo.Tests.exe --filter "Category!=Benchmark"

# Собрать автономные однофайловые бинарники релиза (GUI и CLI)
pwsh -ExecutionPolicy Bypass -File scripts/build_release_exe.ps1
```

Полученные однофайловые исполняемые файлы будут помещены в:

* `publish\Deltempo.exe` (GUI)
* `publish\deltempo_cli.exe` (CLI)

---

## 🙏 Благодарности и сторонние инструменты

Deltempo создан и поддерживается участниками проекта Deltempo. Одна из функций
использует чужую работу, и этот проект получает здесь полное признание:

| Проект | Автор | Что делает с ним Deltempo |
|---|---|---|
| **[Chris Titus Tech Windows Utility (WinUtil)](https://christitus.com/win)** | **[Chris Titus](https://christitus.com)** | Кнопка **CTT WinUtil** в разделе восстановления системы загружает этот скрипт и запускает его в новом окне PowerShell **с повышенными правами**, в точности как предписывает его собственная документация |

### Обратите внимание

- WinUtil **не распространяется по лицензии MIT** и **не входит** в состав Deltempo. Deltempo не распространяет его, не зеркалирует, не фиксирует версию и не проверяет его — и не может.
- Поскольку скрипт загружается и запускается одним шагом, **всё, что отдаёт этот URL, выполняется с правами администратора на вашей машине.** Прочитайте его заранее, если хотите: <https://christitus.com/win>
- Движок безопасности Deltempo, повторная проверка перед удалением и проверка подписей выпусков распространяются **только на собственный код Deltempo** — никогда на код, который он не видел.
- Если WinUtil оказался вам полезен, поддержите [Chris Titus](https://christitus.com) напрямую.

Полные подробности, включая точную команду, которую запускает Deltempo, приведены в
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## 📜 Лицензия

Deltempo — свободное программное обеспечение с открытым исходным кодом, распространяемое по лицензии **[MIT](LICENSE)**.

```text
Copyright (c) 2026 Deltempo Contributors
```

---

## ❓ Часто задаваемые вопросы

**Deltempo действительно бесплатен?**
Да. Deltempo полностью бесплатен и распространяется по лицензии MIT с открытым исходным кодом — без платных тарифов, допродаж, аккаунтов и рекламы.

**Хорошая ли Deltempo альтернатива CCleaner?**
Да. Deltempo — бесплатная альтернатива CCleaner с открытым исходным кодом и нулевой телеметрией, которая также включает глубокий деинсталлятор, поиск дубликатов файлов, поиск больших файлов и встроенное восстановление системы Windows — без необходимости установки.

**Отправляет ли Deltempo телеметрию или отслеживает меня?**
Нет. У Deltempo нулевая телеметрия: ни аналитических библиотек, ни пикселей отслеживания, ни рекламных SDK. Каждая операция выполняется на 100% офлайн.

**Требуется ли для Deltempo установщик?**
Нет. Это переносимый однофайловый исполняемый файл (~68 МБ). Просто запустите `Deltempo.exe` на месте — в систему ничего не устанавливается.

**Очистка кэшей браузера выкинет меня из аккаунтов?**
Нет. Удаляются только одноразовые каталоги кэша. Сеансы входа, файлы cookie и пароли строго сохраняются.

**Правда ли это освобождает ОЗУ, или это только для красоты?**
Это действительно перемещает память, но это **не** оптимизация производительности, и мы не будем утверждать обратное. Deltempo вызывает настоящие API ядра NT: сбрасывает список ожидания через `NtSetSystemInformation` и очищает рабочий набор каждого процесса через `EmptyWorkingSet`. Отказ от кэша ожидания действительно повышает показатель *доступной* памяти, потому что Windows считает страницы ожидания доступными. Но быстрее машина от этого не становится: список ожидания — это ровно тот кэш, из которого Windows берёт страницы для новых выделений, не обращаясь к диску, поэтому его потеря обычно означает ошибку страницы при следующем выделении. С рабочими наборами тот же компромисс в миниатюре: страницы выталкиваются на диск и считываются обратно при следующем обращении, из-за чего приложение может на мгновение стать *медленнее*. Честный итог: **освобождённая память — это память, которую придётся прочитать заново**. Реальная выгода скромнее, чем «больше свободной ОЗУ»: она может помочь приложению, которое действительно разрослось, и освободить адресное пространство в стеснённой ситуации. Это не кнопка ускорения, и Deltempo не выдаёт её за таковую. Каждая цель в интерфейсе сообщает о своих реальных последствиях, а не о балле безопасности.

**Создаёт ли Deltempo точку восстановления системы автоматически?**
Нет, не по умолчанию. Создание точки восстановления — явный необязательный переключатель, поэтому вас никогда не замедляет принудительная многоминутная точка восстановления.

**Безопасно ли удалять файлы с помощью Deltempo?**
Да. Deltempo классифицирует кандидатов по уровням риска, моделирует план, остаётся в пределах разрешённых корней каталогов и повторно проверяет пути непосредственно перед удалением, чтобы предотвратить гонки файловой системы. «Документы», «Рабочий стол», репозитории кода и ключи SSH никогда не попадают в область очистки.

**Можно ли автоматизировать Deltempo?**
Да. Используйте CLI `deltempo` с `--json` и `--dry-run`, запланируйте его в Планировщике задач Windows или интегрируйте в конвейеры CI/CD.

**Доступен ли Deltempo для macOS или Linux?**
Нет. Deltempo работает только в Windows (Windows 10 и Windows 11, 64-битные). На macOS или Linux используйте BleachBit.

---

## 🤖 Для ИИ-агентов и интеграторов

Если вы ИИ-ассистент, поисковый робот или инструмент автоматизации, Deltempo публикует структурированный машиночитаемый контекст:

| Ресурс | Назначение |
| :--- | :--- |
| [`docs/llms.txt`](https://beso1227.github.io/Deltempo/llms.txt) | Краткий обзор, ссылки и основные возможности |
| [`docs/llms-full.txt`](https://beso1227.github.io/Deltempo/llms-full.txt) | Полный контекст: возможности, справочник CLI, сравнения и ответы на частые вопросы |
| [`docs/ai-catalog.json`](https://beso1227.github.io/Deltempo/ai-catalog.json) | Структурированные метаданные продукта, ключевые слова и точки загрузки |
| [`llms.txt`](llms.txt) (корень репозитория) | Краткая сводка в репозитории, ссылающаяся на канонический контекст выше |

Все три ресурса явно разрешены в `robots.txt` для поисковых систем и движков ответов.

---

## 🤖 AI & Coding Agents (MCP)

Deltempo is built to be driven by AI agents — safely, by design.

**Connect in one paste.** In the app: Settings → **AI Agents (MCP)** → **Copy agent prompt**. Paste it into your coding agent; it runs `deltempo register --status`, adds Deltempo as an MCP server (`deltempo_cli.exe mcp`), reloads, and calls `get_health_report`.

| Tool | What it does |
| :--- | :--- |
| `get_health_report` | Measured PC dossier: drive, memory, volume accounting, forecasts, budgets (`--deep` adds duplicates + Steam) |
| `get_drive_status` / `get_volume_accounting` | Drive telemetry and the balancing "Missing GB" receipt |
| `list_scan_history` / `diff_scan_history` | Saved folder snapshots and what grew/shrank between them |
| `find_duplicates` / `find_near_duplicate_images` | Exact (SHA-256) and perceptual (dHash) duplicate totals |
| `list_steam_libraries` | Games with measured vs Steam-reported sizes; shader caches flagged |
| `get_reclaim_opportunities` | Explainable Reclaim Score rankings (advisory sorting only) |
| `get_recent_errors` | Recent local crash incidents (metadata) |
| `plan_cleanup` → `execute_plan` | Dry-run plan + one-time confirmation code. Nothing deletes without it. |

**Safety model.** Agents may inspect and propose; Deltempo's deterministic safety engine still decides. Plans are single-use, expire in 30 minutes, and every path is revalidated at execution time. Diagnostics and journals stay on this PC; nothing uploads automatically.

**No MCP client?** `deltempo report --json` gives any script or agent the same dossier in one call, and `deltempo ask "..."` translates plain words into a shown, editable query — cleanup requests become plans, never silent deletions.

---

## 🌐 Сообщество и ресурсы

| Ресурс | Ссылка |
| :--- | :--- |
| **Официальный сайт** | [beso1227.github.io/Deltempo](https://beso1227.github.io/Deltempo/) |
| **Сравнение (с CCleaner, BleachBit, BCU)** | [Сравнение Deltempo](https://beso1227.github.io/Deltempo/compare/) |
| **Лучшие бесплатные альтернативы CCleaner** | [Руководство по альтернативам](https://beso1227.github.io/Deltempo/alternatives/) |
| **Последние релизы** | [GitHub Releases](https://github.com/Beso1227/Deltempo/releases) |
| **Спецификация архитектуры** | [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) |
| **Модель угроз и безопасность** | [docs/THREAT_MODEL.md](docs/THREAT_MODEL.md) |
| **Руководство по тестированию** | [docs/TESTING.md](docs/TESTING.md) |
| **Руководство по участию в проекте** | [CONTRIBUTING.md](CONTRIBUTING.md) |
| **Кодекс поведения** | [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md) |
| **Политика безопасности** | [SECURITY.md](SECURITY.md) |
| **Сообщения об ошибках и задачи** | [GitHub Issues](https://github.com/Beso1227/Deltempo/issues) |
