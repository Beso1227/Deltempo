<div align="center">

  <a href="https://beso1227.github.io/Deltempo/">
    <img src="docs/social-preview.png" alt="Deltempo: limpiador de precisión y optimizador de memoria para Windows" width="100%" />
  </a>

  <br />

  # Deltempo: limpiador de Windows, desinstalador de aplicaciones y optimizador de memoria de código abierto

  <p align="center">
    <strong>README:</strong>
    <a href="README.md">🇬🇧 English</a> ·
    <b>🇪🇸 Español</b> ·
    <a href="README.zh-CN.md">🇨🇳 简体中文</a> ·
    <a href="README.hi.md">🇮🇳 हिन्दी</a> ·
    <a href="README.fr.md">🇫🇷 Français</a> ·
    <a href="README.pt-BR.md">🇧🇷 Português</a> ·
    <a href="README.ar.md">🇸🇦 العربية</a> ·
    <a href="README.ru.md">🇷🇺 Русский</a> ·
    <a href="README.ja.md">🇯🇵 日本語</a>
  </p>

  <p><strong>Limpiador de disco y optimizador de RAM gratuito y de código abierto para Windows 10 y 11. Recupera de 10 a 40+ GB de archivos temporales, residuos de AppData y cachés de shaders de la GPU — además de un desinstalador profundo y un buscador de archivos duplicados. Cero telemetría, sin anuncios, sin instalador.</strong></p>

  <p>
    <a href="https://github.com/Beso1227/Deltempo/releases/latest/download/Deltempo.exe"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/badges/download-windows.svg"><img alt="Descarga la última versión de Deltempo para Windows" src="docs/assets/badges/download-windows.svg" height="48" /></picture></a>
    <a href="https://beso1227.github.io/Deltempo/"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/badges/official-website.svg"><img alt="Visita el sitio web oficial de Deltempo" src="docs/assets/badges/official-website.svg" height="48" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo/releases/latest/download/deltempo_cli.exe"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/badges/cli-installer.svg"><img alt="Descarga la CLI de Deltempo sin interfaz" src="docs/assets/badges/cli-installer.svg" height="48" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/badges/star-repo.svg"><img alt="Marca Deltempo con una estrella en GitHub" src="docs/assets/badges/star-repo.svg" height="48" /></picture></a>
  </p>

  <p>
    <a href="https://beso1227.github.io/Deltempo/downloads/"><picture>
      <source media="(prefers-color-scheme: dark)" srcset="https://beso1227.github.io/Deltempo/downloads-chart-dark.svg">
      <img alt="Descargas de Deltempo: total acumulado tras cada versión de GitHub" src="https://beso1227.github.io/Deltempo/downloads-chart-light.svg" width="100%">
    </picture></a>
    <br>
    <a href="https://github.com/Beso1227/Deltempo/releases"><img alt="Total downloads (live)" src="https://img.shields.io/github/downloads/Beso1227/Deltempo/total?style=for-the-badge&amp;label=DOWNLOADS&amp;color=8B5CF6&amp;labelColor=16212B" height="28" /></a>
    <a href="https://beso1227.github.io/Deltempo/downloads/">Gráfico de descargas interactivo en vivo &rarr;</a>
  </p>

  <p>
    <a href="https://github.com/Beso1227/Deltempo/releases/latest"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/v/release/Beso1227/Deltempo?style=for-the-badge&label=RELEASE&color=00F2B0&labelColor=16212B"><img alt="Última versión" src="https://img.shields.io/github/v/release/Beso1227/Deltempo?style=for-the-badge&label=RELEASE&color=00F2B0" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo/actions/workflows/ci.yml"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/actions/workflow/status/Beso1227/Deltempo/ci.yml?style=for-the-badge&label=CI&logo=github&labelColor=16212B"><img alt="Estado de compilación CI" src="https://img.shields.io/github/actions/workflow/status/Beso1227/Deltempo/ci.yml?style=for-the-badge&label=CI&logo=github" height="28" /></picture></a>
    <a href="docs/TESTING.md"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/tests-1872_passed-00F2B0?style=for-the-badge&label=QUALITY&labelColor=16212B"><img alt="Pruebas: 1872 aprobadas, 0 fallidas" src="https://img.shields.io/badge/tests-1872_passed-00F2B0?style=for-the-badge&label=QUALITY" height="28" /></picture></a>
    <a href="LICENSE"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/license/Beso1227/Deltempo?style=for-the-badge&label=LICENSE&color=00F2B0&logo=github&labelColor=16212B"><img alt="Licencia: MIT" src="https://img.shields.io/github/license/Beso1227/Deltempo?style=for-the-badge&label=LICENSE&color=00F2B0&logo=github" height="28" /></picture></a>
  </p>

  <p>
    <a href="https://dotnet.microsoft.com/"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/.NET-10-512BD4?style=for-the-badge&label=RUNTIME&logo=dotnet&logoColor=white&labelColor=16212B"><img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?style=for-the-badge&label=RUNTIME&logo=dotnet&logoColor=white" height="28" /></picture></a>
    <a href="https://learn.microsoft.com/dotnet/csharp/"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/C%23-14-239120?style=for-the-badge&label=LANGUAGE&logo=csharp&logoColor=white&labelColor=16212B"><img alt="C# 14" src="https://img.shields.io/badge/C%23-14-239120?style=for-the-badge&label=LANGUAGE&logo=csharp&logoColor=white" height="28" /></picture></a>
    <a href="#at-a-glance"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/windows_10_%2F_11_x64-0078D4?style=for-the-badge&label=PLATFORM&logo=windows&labelColor=16212B"><img alt="Compatibilidad de plataforma" src="https://img.shields.io/badge/windows_10_%2F_11_x64-0078D4?style=for-the-badge&label=PLATFORM&logo=windows" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo/releases/latest"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/portable_single--file-F59E0B?style=for-the-badge&label=BINARY&labelColor=16212B"><img alt="Archivo único portátil" src="https://img.shields.io/badge/portable_single--file-F59E0B?style=for-the-badge&label=BINARY" height="28" /></picture></a>
  </p>

  <p>
    <a href="#privacy"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/zero_telemetry-00F2B0?style=for-the-badge&label=PRIVACY&labelColor=16212B"><img alt="Cero telemetría, 100% sin conexión" src="https://img.shields.io/badge/zero_telemetry-00F2B0?style=for-the-badge&label=PRIVACY" height="28" /></picture></a>
    <a href="docs/THREAT_MODEL.md"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/STRIDE_hardened-8B5CF6?style=for-the-badge&label=SECURITY&labelColor=16212B"><img alt="Endurecido según STRIDE" src="https://img.shields.io/badge/STRIDE_hardened-8B5CF6?style=for-the-badge&label=SECURITY" height="28" /></picture></a>
    <a href="docs/ARCHITECTURE.md#safety-pipeline"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/two--phase_verified-8B5CF6?style=for-the-badge&label=SAFETY&labelColor=16212B"><img alt="Seguridad verificada en dos fases" src="https://img.shields.io/badge/two--phase_verified-8B5CF6?style=for-the-badge&label=SAFETY" height="28" /></picture></a>
    <a href="docs/ARCHITECTURE.md"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/NT_kernel_native-0DD3BA?style=for-the-badge&label=MEMORY&labelColor=16212B"><img alt="Motor de memoria nativo del kernel NT" src="https://img.shields.io/badge/NT_kernel_native-0DD3BA?style=for-the-badge&label=MEMORY" height="28" /></picture></a>
  </p>

  <p>
    <a href="#quick-start"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/one--line_install-00F2B0?style=for-the-badge&label=SETUP&labelColor=16212B"><img alt="Instalación en una línea" src="https://img.shields.io/badge/one--line_install-00F2B0?style=for-the-badge&label=SETUP" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/stars/Beso1227/Deltempo?style=for-the-badge&label=STARS&color=F59E0B&logo=github&labelColor=16212B"><img alt="Estrellas de GitHub" src="https://img.shields.io/github/stars/Beso1227/Deltempo?style=for-the-badge&label=STARS&color=F59E0B&logo=github" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo/pulls"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/PRs_welcome-00F2B0?style=for-the-badge&label=CONTRIBUTING&labelColor=16212B"><img alt="Se aceptan PR" src="https://img.shields.io/badge/PRs_welcome-00F2B0?style=for-the-badge&label=CONTRIBUTING" height="28" /></picture></a>
  </p>

  <p>
    <sub>
      <a href="docs/ARCHITECTURE.md">Arquitectura</a> &middot;
      <a href="docs/THREAT_MODEL.md">Modelo de amenazas</a> &middot;
      <a href="docs/TESTING.md">Guía de pruebas</a> &middot;
      <a href="docs/BENCHMARKS.md">Benchmarks</a> &middot;
      <a href="docs/RELEASES.md">Ingeniería de versiones</a> &middot;
      <a href="SECURITY.md">Política de seguridad</a> &middot;
      <a href="#quick-start">Inicio rápido</a>
    </sub>
  </p>

  <br />

  <video src="docs/deltempo.mp4" poster="docs/deltempo.webp" controls preload="metadata" width="100%"></video>

</div>

---

<a id="at-a-glance"></a>

## De un vistazo

| Propiedad | Detalle |
| :--- | :--- |
| **Sitio web oficial** | [beso1227.github.io/Deltempo](https://beso1227.github.io/Deltempo/) |
| **Plataforma** | Windows 10 y 11 (64 bits / x64) |
| **Versión** | v4.1.0 (versión de producción) |
| **Licencia** | Código abierto ([MIT](LICENSE)) |
| **Interfaces** | GUI moderna de escritorio (WPF Fluent) y CLI de terminal sin interfaz |
| **Distribución** | Ejecutable portátil de archivo único (autocontenido, sin instalador) |
| **Cobertura de pruebas** | 1872 pruebas automatizadas (100% de aprobación, 0 fallidas, 0 omitidas), fuzzing adversarial del sistema de archivos |
| **Disponibilidad de la CLI** | El comando `deltempo` se autoinstala en el primer inicio de la GUI — sin configuración manual |
| **Telemetría** | Cero telemetría. Las operaciones de escaneo, limpieza, memoria y desinstalación se ejecutan 100% sin conexión |
| **Motor de seguridad** | Planificación en dos fases (`SCAN → PLAN → PROTECT → REVALIDATE → CLEAN`) con 5 niveles de riesgo y registro transaccional |
| **Rechazos deliberados** | Rutas que parecen cachés pero son imprescindibles nunca se ofrecen como destino — cachés de origen MSI, instalaciones del SDK de .NET por usuario, raíces de proveedores de controladores «desnudas», `registry\src` de Cargo y los datos de recuperación de sesiones de Audacity. Ver [§2.1](#21-what-deltempo-refuses-to-delete). |
| **Informe de ocupación de AppData** | Informe de solo lectura del espacio ocupado en AppData, ordenado de mayor a menor, tanto en la app como con `deltempo appdata-report`. Solo informa: no existe ninguna ruta de borrado en ninguna de las dos superficies. |
| **Desinstalador de aplicaciones** | Desinstalador masivo silencioso, motor BCU, limpieza de residuos en AppData y en el registro, y borrado forzado de aplicaciones dañadas |
| **Puntos de restauración** | Puntos de restauración del sistema de Windows opcionales antes de desinstalar (controlados por el usuario, desactivados de forma predeterminada) |
| **Inteligencia sobre los servicios de inicio** | Explica: *«¿Algo saldrá mal si lo desactivo?»* mediante 3 veredictos de seguridad, heurísticas sin conexión e IA con varios modelos |
| **Gestor de procesos** | Listado de procesos en tiempo real con extracción de iconos de aplicaciones de alta resolución (High-DPI) y análisis del uso de memoria |
| **Integración con WinUtil** | Lanzador en 1 clic de [Chris Titus Tech WinUtil](https://christitus.com/win) (CTT), de Chris Titus |
| **Motor de memoria** | Llamadas nativas al kernel NT de Windows (`NtSetSystemInformation`, `EmptyWorkingSet`) |
| **Centro de preferencias** | Centro de control categorizado de 4 pestañas (*Actualizaciones*, *General*, *Memoria*, *Almacenamiento y seguridad*) |
| **Guardián de la bandeja** | Icono Win32 nativo de alta resolución (High-DPI) (`LoadCrispTrayIcon`) con telemetría de RAM en vivo y Boost en 1 clic |
| **Temas y accesibilidad** | Modo claro profesional Porcelain Slate, confortable para la vista, modo oscuro Obsidian y compatibilidad completa con el diseño RTL del árabe |
| **Actualizaciones** | Canales de versiones Estable y Beta verificados criptográficamente (SHA-256) con preparación atómica |


**Deltempo is the first Windows cleaning app built for the AI era** — with built-in AI analysis **and** full control by coding agents via MCP. AI agents inspect and propose; Deltempo's deterministic safety engine decides what can happen. Every destructive agent action goes through a dry-run plan and an explicit confirmation code, and every number Deltempo reports is measured — or explicitly marked unavailable.

One prompt connects any coding agent (Claude, Cursor, Copilot, and friends): Settings → **AI Agents (MCP)** → **Copy agent prompt**, paste it to your agent, and it finds the CLI, writes its own MCP config, and introduces itself with a health report. No separate server to install: `deltempo mcp` is a mode of the same portable CLI binary.

---

## ¿Qué es Deltempo?

**Deltempo** es una suite de mantenimiento de Windows moderna, de alto rendimiento y de código abierto, diseñada para recuperar espacio de almacenamiento de forma segura, desinstalar a fondo software persistente, supervisar el impacto de las aplicaciones de inicio en el arranque y optimizar la memoria del sistema. Elimina cachés de aplicaciones desechables, restos huérfanos de instaladores, artefactos de compilación y logs obsoletos del sistema sin tocar documentos personales, credenciales del navegador ni componentes críticos del sistema operativo.

Las utilidades de limpieza tradicionales suelen funcionar como cajas negras opacas, instalar adware incluido o dejar residuos profundos en el registro. Deltempo se basa en una **arquitectura con la seguridad primero**: las rutas candidatas se clasifican en niveles de riesgo explícitos, se simulan antes de eliminarlas, se confinan a los directorios raíz autorizados y se vuelven a validar justo antes de la eliminación para protegerse contra condiciones de carrera en el sistema de archivos.

Además de la limpieza de disco, Deltempo incluye herramientas de gestión de memoria de bajo nivel del kernel NT de Windows para vaciar las listas de páginas en espera (standby) y recortar conjuntos de trabajo inactivos mediante las llamadas oficiales de sistema Win32 y NT.

---

## ⚔️ Cómo se compara Deltempo con la competencia

La mayoría de las utilidades de limpieza y optimización de Windows incluyen adware comercial, requieren servicios en segundo plano invasivos, reservan funciones esenciales para planes de pago o dependen de bases de código obsoletas.

Deltempo es completamente de código abierto, no contiene telemetría, no requiere instalación y ofrece una suite integral de extremo a extremo que combina limpieza precisa, desinstalación profunda de software, gestión de memoria a nivel de kernel e inteligencia sobre los servicios de inicio.

| Capacidades / Funciones | **Deltempo** | **CCleaner** | **BleachBit** | **Bulk Crap Uninstaller** | **Windows Storage Sense** |
| :--- | :---: | :---: | :---: | :---: | :---: |
| **Licencia y código fuente** | **MIT de código abierto (C# 14 / .NET 10)** | Propietario / Comercial | GPLv3 de código abierto (Python/GTK) | Apache 2.0 de código abierto (.NET) | Propietario (Microsoft) |
| **Telemetría y privacidad** | **Cero telemetría (100% sin conexión)** | ⚠️ Rastreadores y recopilación de datos | ✅ Cero telemetría | Telemetría mínima | Telemetría de diagnóstico de Windows |
| **Adware incluido / ventas cruzadas** | **Ninguno / Nunca** | ⚠️ Paquetes de adware históricos y ventas cruzadas | Ninguno | Ninguno | Ninguno |
| **Motor de memoria** | **Kernel NT nativo (`NtSetSystemInformation`)** | ⚠️ Básico (solo en la versión Pro de pago) | ❌ Ninguno | ❌ Ninguno | ❌ Ninguno |
| **Desinstalador profundo de aplicaciones** | **Masivo silencioso + erradicación de residuos** | ⚠️ Básico (la versión Pro de pago permite la limpieza profunda) | ❌ Ninguno | ✅ Completo | ❌ Solo «Quitar programas» básico |
| **Puntos de restauración opcionales** | **Opcional (elección del usuario, desactivados de forma predeterminada)** | ⚠️ Función automática / de pago | ❌ Ninguno | Opcional | Conmutador manual del sistema |
| **Inteligencia sobre los servicios de inicio** | **Sí («¿Se romperá algo?» con veredictos de 3 niveles)** | ❌ Simple lista de conmutadores de activado/desactivado | ❌ Ninguno | Lista detallada del registro | Métricas básicas del Administrador de tareas |
| **Eliminador de residuos** | **AppData, ProgramData, registro y accesos directos** | ⚠️ Solo en la versión Pro de pago | ❌ Ninguno | ✅ Búsqueda manual en el registro | ❌ Ninguno |
| **Cachés de desarrollo y shaders** | **NuGet, npm, pip, Cargo, Gradle, shaders de GPU** | ❌ Solo navegador y Windows | ⚠️ Parcial | ❌ Ninguno | ❌ Ninguno |
| **Descubrimiento de archivos grandes** | **Categorizado por IA (>50 MB, con clasificación de riesgo)** | ❌ Búsqueda básica de archivos | ❌ Ninguno | ❌ Ninguno | Desglose básico por unidad |
| **Reparación de archivos del sistema** | **SFC, DISM y CHKDSK integrados** | ❌ Utilidad independiente de pago | ❌ Ninguno | ❌ Ninguno | Símbolo del sistema manual |
| **Integración con WinUtil (Chris Titus)** | **Lanzador con privilegios elevados en 1 clic** (utilidad de terceros de Chris Titus) | ❌ Ninguno | ❌ Ninguno | ❌ Ninguno | ❌ Ninguno |
| **Interfaz moderna y confort visual** | **Obsidian oscuro y Porcelain Slate claro (WPF)** | Obsoleto / Abrumado | Interfaz heredada de GTK2/3 | Interfaz heredada de WinForms | Configuración integrada de Windows |
| **Paridad total con la CLI** | **Sí (CLI de `deltempo` con `--json` y simulación)** | ⚠️ Opciones de comando limitadas | CLI básica | CLI básica | ❌ Ninguno |
| **Distribución** | **Archivo único portátil (68 MB, sin instalador)** | Requiere instalador y servicios | Instalador o ZIP portátil | Requiere instalador y entorno de ejecución | Integrado en el SO |

---

## 🌟 Funciones principales en detalle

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

### 1. 🧹 Limpiador de almacenamiento preciso con más de 26 ámbitos

Deltempo ataca datos desechables en entornos de sistema, desarrollo y juegos sin tocar documentos del usuario, tokens de autenticación activos ni configuraciones personales:

* **Ámbitos del sistema operativo**: Temporal de usuario (`%TEMP%`), Temporal de Windows (`C:\Windows\Temp`), Prefetch, cachés de descarga de Windows Update (`SoftwareDistribution\Download`), restos de la actualización de Windows (`$WINDOWS.~BT`), cachés de Optimización de la distribución, Informe de errores de Windows (`WER`), volcados de memoria y cachés de fuentes y miniaturas.
* **Shaders de GPU y juegos**: Caché OTA de NVIDIA App / GeForce Experience, caché de AMD Radeon Software, cachés de shaders de DirectX (`D3DSCache`), pipelines de Vulkan (`GLCache`), pre-caché de shaders de Steam y cachés web del lanzador de Epic Games.
* **Ecosistema de desarrollo**: Caché local de NuGet v3, caché de npm, caché de pip, caché de destino de Cargo (Rust), cachés de Gradle, instantáneas temporales del emulador de Android Studio y cachés de extensiones de VS Code.
* **Navegadores modernos y comunicación**: Directorios de caché desechables de perfiles Chromium (Chrome, Edge, Brave, Opera, Vivaldi, Arc) y de perfiles Gecko (Firefox), con **las sesiones de inicio de sesión estrictamente preservadas**; cachés multimedia de Discord, Slack y Spotify.
* **Escudo de seguridad (>24 h)**: Barrera de seguridad opcional que exime cualquier archivo creado o modificado en las últimas 24 horas para evitar interferir con instaladores en segundo plano activos o editores en ejecución.
* **Protección TOCTOU**: Verifica los límites, los atributos y las rutas canónicas de los archivos justo antes de eliminarlos para eliminar las condiciones de carrera.
* **Detección de aplicaciones huérfanas de Microsoft Store**: Los directorios de AppData cuyo paquete MSIX propietario ya no está instalado se identifican a partir de evidencia binaria del repositorio `AppModel` —nombre de familia del paquete, analizado y cotejado por el ID de publicador— en lugar de mediante heurísticas sobre el nombre del directorio. Los hallazgos se informan como `LowRisk` y nunca se preseleccionan para su eliminación.

<a id="21-what-deltempo-refuses-to-delete"></a>

### 2.1 Lo que Deltempo se niega a borrar

Un limpiador que solo conoce lo que es seguro eliminar es peligroso, porque «temporal» y «desechable» suelen ser la misma mentira. Varias rutas que a simple vista parecen exactamente un área de compilación o de descarga son en realidad imprescindibles, y Deltempo se niega a tocarlas por construcción: las rutas están ausentes de los resolutores de ámbito y `ProtectionPolicy` las deniega de forma independiente, de modo que ningún ajuste, conmutador u opción de la CLI puede ofrecerlas:

| Ruta rechazada | Por qué eliminarla resulta destructiva |
| :--- | :--- |
| `%ProgramData%\Package Cache`<br>`%WinDir%\Installer\$PatchCache$` | Las cachés de origen MSI que `msiexec` necesita para **reparar** y **desinstalar** los productos instalados. Al eliminarlas se rompen de forma permanente Modificar/Reparar y la vía de desinstalación de Programas y características en todo el equipo. |
| `%LOCALAPPDATA%\Microsoft\dotnet` | La **raíz de instalación** por usuario del SDK y del entorno de ejecución de .NET (los hosts `dotnet.exe`, `sdk\`, `packs\`, `shared\`), no una caché. Solo es desechable el directorio temporal de compilación `%TEMP%\.net`. |
| `C:\NVIDIA`, `C:\AMD`, `C:\Intel`, `C:\Realtek` | Las raíces de proveedores «desnudas» en las que un instalador de controladores extrae su contenido. Una limpieza ejecutada a mitad de instalación eliminaría la carga útil que el instalador aún no ha consumido y que no puede volver a descargar. Solo se limpian subdirectorios de preparación concretos. |
| `~\.cargo\registry\src` | El código fuente de crates **extraído** contra el que compila `cargo build --offline`. Su directorio hermano `registry\cache` sí se limpia; `src` no, porque vaciar uno sin el otro es una operación de todo o nada que este modelo por destino no puede expresar de forma segura. |
| `%LOCALAPPDATA%\Audacity\SessionData` | Datos de **recuperación** de sesiones sin guardar, no temporales. Al eliminarlos se destruyen grabaciones en curso que nunca se guardaron. |
| `%ProgramData%\Microsoft\Windows Defender\Definition Updates\Backup` | Copias de **reversión** de las definiciones de Defender. Al eliminarlas se pierde la posibilidad de revertir una actualización de definiciones defectuosa. |
| `%LOCALAPPDATA%\Electronic Arts\EA Desktop\UserConfig` | Ajustes de la aplicación EA Desktop, no una caché. |

Estas rutas se rechazan por partida doble: se han excluido de los resolutores de ámbito *y*, además, `ProtectionPolicy` las deniega de forma independiente. Por tanto, una regresión en un resolutor, un paquete de reglas proporcionado por el usuario o una entrada de configuración obsoleta no pueden reintroducirlas.

Esta lista se aplica en el código y está cubierta por `CleanerServiceTests`: cada exclusión tiene una prueba que comprueba que la ruta está ausente *y* una aserción complementaria que demuestra que el material temporal legítimo de esa misma lista sigue presente, de modo que la corrección no pueda degenerar en una eliminación demasiado amplia.

---

### 2. 📦 Desinstalador profundo de aplicaciones y eliminador de residuos

Olvídate del bloatware persistente, del software a medio desinstalar y de los asistentes de desinstalación desordenados:

* **Inventario unificado de aplicaciones**: Analiza los hives de registro de 64 y 32 bits (`HKLM`, `HKCU`) junto con los paquetes modernos de Windows Store (AppX/UWP). Muestra el tamaño real de instalación, la verificación del editor, la versión y las fechas de instalación.
* **Punto de restauración del sistema opcional**: A diferencia de otras utilidades que obligan a crear un lento punto de restauración de 2 minutos o lo omiten por completo, Deltempo deja el control total en tus manos. Un conmutador dedicado te permite decidir si se crea un punto de restauración antes de desinstalar (**desactivado de forma predeterminada**).
* **Eliminación masiva silenciosa de varias aplicaciones**: Selecciona varias aplicaciones e inicia la desinstalación desatendida sin tener que pasar por decenas de diálogos repetitivos del instalador.
* **Barrido profundo de residuos**: Cuando el desinstalador de una aplicación termina, el explorador de Deltempo busca restos huérfanos:
  * Ramas del registro: `HKCU\Software\<Vendor>`, `HKLM\Software\<Vendor>`, `HKLM\Software\WOW6432Node\<Vendor>`.
  * Directorios del sistema de archivos: `%LocalAppData%\<App>`, `%AppData%\<App>`, `%ProgramData%\<App>`, `%ProgramFiles%\<App>`.
  * Entradas de inicio y accesos directos huérfanos del menú Inicio.
* **Borrado forzado de software dañado**: Si un desinstalador está dañado, ausente o devuelve errores, Deltempo limpia a la fuerza todos los directorios relacionados y elimina sus claves del registro de forma limpia.

---

### 3. ⚡ Optimizador de memoria nativo del kernel NT de Windows

A diferencia de los «limpiadores de RAM» de consumo que simplemente fuerzan la memoria al archivo de intercambio y ralentizan tu PC, Deltempo utiliza llamadas nativas y documentadas al kernel NT de Windows:

* **Invalidación de la lista en espera**: Invoca `NtSetSystemInformation` con `SystemMemoryListInformation` (clase `80`) para devolver al conjunto de memoria disponible las páginas en caché sin uso, de modo que puedan atender tareas de alta demanda (juegos, compilaciones, renderizado).
* **Recorte del conjunto de trabajo inactivo**: Aprovecha `EmptyWorkingSet` con tokens de proceso con privilegios elevados (`SeProfileSingleProcessPrivilege` y `SeDebugPrivilege`) para liberar conjuntos de trabajo abandonados de procesos inactivos en segundo plano.
* **Escudo de procesos críticos**: Los componentes centrales de Windows (`csrss.exe`, `dwm.exe`, `explorer.exe`, `lsass.exe`, `services.exe`, `smss.exe`, `svchost.exe` y Windows Defender) se protegen automáticamente y nunca se recortan.
* **Auto-boost en segundo plano**: Puede supervisar la presión de memoria en segundo plano y activar automáticamente una limpieza cuando el uso de la RAM física supere un umbral definido por el usuario (p. ej., 85%).

---

### 4. 🧠 Gestor de inicio e inteligencia sobre los servicios de inicio

Deja de preguntarte qué programas ralentizan el arranque de tu PC:

* **«¿Algo saldrá mal si lo desactivo?»**: Cada aplicación de inicio y servicio en segundo plano se analiza con una insignia de veredicto de 3 niveles:
  * 🟢 **SafeToDisable**: Lanzadores de uso rápido, actualizadores de juegos y aplicaciones de comunicación que no necesitan arrancar con Windows.
  * 🟡 **CautionNeeded**: Paneles de control de audio, utilidades de panel táctil o software de periféricos donde los atajos de teclado o los menús de bandeja podrían quedar inactivos hasta abrirlos manualmente.
  * 🔴 **EssentialKeep**: Suites de seguridad, agentes de sincronización y copia de seguridad en la nube o controladores de hardware esenciales.
* **Doble canal de inteligencia**:
  * **Heurísticas sin conexión**: Clasificación determinista instantánea basada en firmas digitales, identidades verificadas del editor, rutas de binarios y bases de datos de procesos conocidos.
  * **IA multiproveedor opcional**: Resúmenes operativos detallados bajo demanda con soporte de OpenAI, Anthropic Claude, Google Gemini, Groq, OpenRouter, Mistral, Cerebras, DeepSeek, GitHub Models, Hugging Face, Together AI y modelos locales sin conexión (Ollama).
* **Conmutadores del registro 100% reversibles**: Los elementos desactivados se guardan de forma segura en las claves de registro `Run_Deltempo_Disabled`. Cualquier elemento puede reactivarse con un solo clic.

---

### 5. 🔍 Inspector de archivos grandes categorizado por IA

Descubre qué está consumiendo realmente tu espacio en disco:

* **Escaneo de múltiples unidades**: Escanea rápidamente `C:\` o cualquier otra unidad fija secundaria en busca de archivos que superen umbrales de tamaño personalizables (>50 MB, >100 MB, >500 MB, >1 GB).
* **Etiquetado automático de categorías**: Agrupa inteligentemente los hallazgos en Archivos comprimidos (`.zip`, `.rar`, `.7z`), Imágenes de disco (`.iso`, `.vhd`), Discos de máquinas virtuales (`.vmdk`, `.vhdx`), Instaladores (`.msi`, `.exe`), medios de vídeo/audio y archivos de log obsoletos.
* **Clasificación de riesgo por seguridad**: Cada archivo grande se evalúa por seguridad antes de que lo toques, evitando la eliminación accidental de discos de hipervisor o instalaciones de juegos importantes.

---

### 6. 🛠️ Reparación del sistema Windows e integración con CTT WinUtil

Diagnostica y repara la corrupción del sistema operativo Windows directamente desde la interfaz:

* **SFC (comprobador de archivos del sistema)**: Ejecuta `sfc /scannow` en un contexto elevado para reparar archivos del sistema dañados.
* **Mantenimiento de DISM**: Comprueba, analiza y repara el almacén de componentes de Windows (`/Cleanup-Image /RestoreHealth`).
* **Restablecimiento de la base de WinSxS**: Limpia las versiones obsoletas del almacén de componentes para recuperar gigabytes tras las actualizaciones importantes de Windows.
* **CHKDSK y restablecimiento de red**: Programa la verificación del volumen de disco en el siguiente arranque o vacía el DNS y restablece las pilas de Winsock con un clic.
 * **Chris Titus Tech WinUtil (CTT)**: El lanzador de 1 clic abre WinUtil en una sesión de PowerShell con privilegios elevados para eliminar el bloatware, quitar la telemetría y configurar winget automáticamente. WinUtil es una **utilidad de terceros de [Chris Titus](https://christitus.com)**: no forma parte de Deltempo y no está cubierta por la auditoría de Deltempo. Consulta [Avisos de terceros](THIRD-PARTY-NOTICES.md).

---

### 7. 📊 Gestor de procesos en tiempo real

* **Extracción nativa de iconos de alta resolución (High-DPI)**: Extracción en vivo de iconos nítidos de 32 bits de los ejecutables mediante las rutinas nativas de Win32 `SHGetFileInfo` y `ExtractIconEx`.
* **Telemetría de memoria y PID**: Uso de memoria de los procesos en tiempo real, ID de proceso, información del editor y ruta del archivo.
* **Terminación segura**: Las rutinas protegidas de terminación evitan finalizar por error procesos críticos de Windows.

---

### 8. 📊 Informe de ocupación de AppData y detección de aplicaciones huérfanas de Microsoft Store

`%LOCALAPPDATA%` y `%APPDATA%` son los mayores y menos comprendidos consumidores de espacio en disco en un equipo Windows típico, y también son donde se concentran los errores más destructivos. Deltempo trabaja con ellos en modo de solo lectura por defecto.

* **Informe de ocupación de solo lectura**: Un desglose de mayor a menor de lo que realmente ocupa AppData, accesible desde el botón **AppData Report** de la aplicación y desde `deltempo appdata-report` en la CLI. Mide, ordena y muestra. No hay `--clean`, ni `--yes`, ni ninguna vía de eliminación en ninguna de las dos superficies, deliberadamente y no de forma accidental.
* **Seguridad ante puntos de reanálisis**: Los enlaces de compatibilidad heredados de AppData (`Application Data`, `Local Settings`) apuntan de vuelta a `Local`. Atravesarlos vuelve a leer el mismo árbol e infla el total, por lo que se omiten. Medido en un perfil real: la corrección ajustó una lectura de 59.5 GB a los verdaderos 32.6 GB en 123 carpetas.
* **Aplicaciones huérfanas de Microsoft Store**: `StoreAppOrphanResolver` lee el repositorio de paquetes AppModel (los hives `HKCU` y `HKLM`) como evidencia binaria y coteja cada carpeta de `LOCALAPPDATA\Packages` con su paquete MSIX propietario. El nombre de la carpeta (`Name_PublisherId`) se concilia con la clave del repositorio (`Name_Version_Arch_ResourceId_PublisherId`) dividiendo en el último guion bajo y cotejando por ID de publicador más prefijo del nombre. Si no se abre ninguno de los dos hives, el resolutor no devuelve nada en lugar de adivinar. Los huérfanos aparecen como `LowRisk`, sin seleccionar, y `ProtectionPolicy` sigue siendo la única fuente de verdad para las negativas.

> **Una respuesta correcta puede ser «nada».** En un equipo sin aplicaciones de Microsoft Store eliminadas, el informe devuelve cero huérfanos. Ese es el comportamiento previsto: la función se evalúa por su ausencia de falsos positivos, no por la cantidad de hallazgos.

### 9. 🎨 Temas profesionales de confort visual y compatibilidad multilingüe RTL

Diseñado con una atención obsesiva a la experiencia de usuario:

* **Modo claro profesional confortable para la vista**: Un tema reconfortante de porcelana y pizarra estilo Fluent/macOS (`#F1F5F9`) que elimina por completo la fatiga visual, sustituye las pantallas blancas deslumbrantes y usa acentos de alto contraste Ocean Azure (`#0284C7`).
* **Modo oscuro Obsidian**: Tema oscuro elegante de espacio profundo con vibrantes acentos cian eléctrico, un sutil efecto glassmorphism y tarjetas de doble bisel.
* **Cobertura multilingüe (en curso)**: Selector de idioma para **inglés, árabe, español, francés y alemán**. El espacio de trabajo de limpieza está localizado y el árabe activa el flujo RTL nativo; los diálogos modales y los demás espacios de trabajo aún no están traducidos.
* **Diseño RTL y protección numérica**: El modo árabe activa un flujo de ventana real de derecha a izquierda (RTL) mientras aplica estrictamente el formato de izquierda a derecha en métricas, rutas e indicadores de progreso (`0.0 MB`, `32%`, `C:\...`) para que las cifras y las estadísticas de almacenamiento nunca se inviertan ni se corrompan.

---

### 10. 🔔 Guardián de píxeles perfectos de la bandeja del sistema

* **Icono Win32 nativo de alta resolución (High-DPI) (`LoadCrispTrayIcon`)**: Emplea la creación directa de iconos GDI de Win32 (`CreateIconIndirect`) con transparencia alfa ARGB de 32 bits, ofreciendo un renderizado nítido en pantallas con escalado del 100%, 125%, 150%, 175% y del 200% o más, sin desenfoque.
* **Telemetría en vivo al pasar el cursor**: Muestra el uso de memoria en tiempo real en la descripción de la bandeja: `RAM: 42% (13.4 GB / 31.9 GB)`.
* **Acciones rápidas de contexto**: Clic derecho para activar **Boost de memoria en 1 clic** o **Limpieza inteligente rápida** sin abrir la ventana principal.
* **Resiliencia ante Explorer**: Escucha el mensaje de difusión `TaskbarCreated` de Windows para restaurar automáticamente el icono si `explorer.exe` se reinicia.

---

## 💻 Referencia de la CLI y automatización sin interfaz

Deltempo incluye una CLI de alto rendimiento y automatizable (`deltempo_cli.exe` o el comando `deltempo`) diseñada para tareas programadas, administradores de sistemas y entornos sin interfaz.

```powershell
# Previsualiza los destinos limpiables sin borrar archivos (simulación)
deltempo clean --dry-run

# Ejecuta una limpieza segura y envía los archivos eliminados a la Papelera de reciclaje de Windows
deltempo clean --safe --recycle-bin

# Vacía la lista en espera de RAM y recorta los conjuntos de trabajo de los procesos
deltempo boost

# Desinstalación profunda de una aplicación sin crear un punto de restauración
deltempo uninstall "Google Chrome" --silent --force

# Creación opcional de un punto de restauración durante la desinstalación
deltempo uninstall "Epic Games Launcher" --restore-point

# Muestra la telemetría del sistema y el estado de la memoria en JSON estructurado
deltempo status --json

# Mira qué ocupa realmente AppData, de mayor a menor (solo lectura; no puede borrar)
deltempo appdata-report --top 15
```

### Resumen de comandos de la CLI

| Comando | Propósito | Opciones y parámetros clave |
| :--- | :--- | :--- |
| `deltempo scan [filter]` | Analiza objetivos en busca de datos desechables | `--json`, `--silent` |
| `deltempo clean [filter]` | Limpia cachés desechables | `--dry-run`, `--recycle-bin`, `--safe`, `--all`, `--json`, `--yes` |
| `deltempo smart-clean` | Purga rápida de cachés verificados como seguros | `--dry-run`, `--json`, `--yes` |
| `deltempo deep-clean` | Limpieza completa autónoma (RAM, DISM, ámbitos) | `--dry-run`, `--json`, `--yes` |
| `deltempo restore-points` | Inspecciona y purga los puntos de restauración del sistema | `--clean`, `--all` (requiere privilegios elevados) |
| `deltempo appdata-report` | Desglose de solo lectura de la ocupación de AppData, de mayor a menor | `--json`, `--top <n>` — **no existe ninguna opción de borrado** |
| `deltempo duplicates [path]` | Buscador de duplicados byte a byte (hash en 3 etapas) | `--delete`, `--strategy` |
| `deltempo large [path]` | Busca en las unidades archivos que consumen espacio | `--min <size>`, `--type <cat>`, `--safe`, `--top <n>`, `--sort <size\|date>` |
| `deltempo large inspect <file>` | Inspecciona el nivel de riesgo y el veredicto de seguridad de un archivo | `--json` |
| `deltempo large clean` | Envía a la papelera los archivos grandes desechables | `--dry-run`, `--yes`, `--safe-only` |
| `deltempo large delete <file>` | Envía a la papelera un archivo concreto | `--yes` |
| `deltempo force-delete <path>` | Purga un archivo o carpeta bloqueado o difícil de eliminar | `--terminate-lockers`, `--recycle`, `--dry-run`, `--retry <n>`, `--force-override` |
| `deltempo force-delete scan <path>` | Inspecciona la resistencia, los propietarios de los bloqueos y el nivel de seguridad | `--json` |
| `deltempo force-delete pending` | Enumera los archivos en cola para borrarse en el próximo reinicio | `--json` |
| `deltempo boost` | Optimiza la memoria del sistema mediante el kernel NT | `--all`, `--standby`, `--cache`, `--workingsets`, `--json` |
| `deltempo procs` | Enumera los procesos en segundo plano pesados que superan los 20 MB | `--json` |
| `deltempo procs trim <pid\|name>` | Recorta el conjunto de trabajo de un proceso | `--json` |
| `deltempo procs kill <pid\|name>` | Termina un proceso en segundo plano descontrolado | `--json` |
| `deltempo uninstall <app>` | Desinstalación profunda y purga de residuos | `--dry-run`, `--force`, `--silent`, `--restore-point`, `--json` |
| `deltempo startup [list]` | Analiza las aplicaciones de inicio y su impacto en el arranque | `--high`, `--json` |
| `deltempo startup disable <app>` | Desactiva de forma reversible un programa de inicio | N/A |
| `deltempo startup enable <app>` | Reactiva un programa de inicio desactivado | N/A |
| `deltempo repair [subcommand]` | Comprobación de integridad de Windows y reparación del mantenimiento | `all`, `sfc`, `dism`, `winsxs`, `chkdsk`, `scanhealth`, `update`, `network` |
| `deltempo schedule` | Gestiona el mantenimiento semanal del Programador de tareas | install / remove / status |
| `deltempo shell` | Gestiona la integración del menú contextual de Explorer | install / remove / status |
| `deltempo status` | Muestra la telemetría del sistema y la información de memoria | `--json` |
| `deltempo report [--deep]` | One-call measured PC health dossier | `--json` |
| `deltempo diagnostics [list\|show <id>\|open]` | Local crash incidents and bundles | `--json` |
| `deltempo mcp` | Local MCP server for coding agents (stdio) | — |
| `deltempo ask "..."` | Plain-words query; cleanup intent becomes a plan | `--root <path>`, `--json` |
| `deltempo test` | Autocomprobación del motor (API de memoria, ámbitos detectados) | N/A |
| `deltempo help` | Muestra la referencia completa de comandos | N/A |
| `deltempo update [check]` | Comprueba versiones oficiales o aplica la actualización | `check`, `--dry-run` |
| `deltempo register` | Instala / inspecciona el propio comando `deltempo` | `--status`, `--remove` |
| `deltempo unregister` | Elimina todos los artefactos creados por `register` | N/A |
| `deltempo kill` | Cierra las instancias en segundo plano de Deltempo que se estén ejecutando | N/A |

**Las opciones globales** se aplican a todos los comandos de limpieza: `--smart` / `--safe-only`, `--recycle-bin` / `-r`, `--unsafe` (desactiva el escudo de 24 horas), `--dry-run` / `-d`, `--yes` / `-y`, `--json` / `-j`, `--silent` / `-s` y `--export <file>` para un registro de auditoría con marca de tiempo.

---

<a id="quick-start"></a>

## 🚀 Inicio rápido

> ### ⚡ Ejecútalo en una sola línea
>
> ```powershell
> irm https://beso1227.github.io/Deltempo/win | iex
> ```
>
> Descarga la última versión, verifica su SHA-256, la guarda en la caché de `%LOCALAPPDATA%\Deltempo\bin` y la lanza.
> ¿Prefieres el binario de consola sin interfaz? Sustituye `win` por [`win-cli`](https://beso1227.github.io/Deltempo/).
>
> ### 💻 …y la CLI también queda lista
>
> El primer inicio instala por ti el comando `deltempo` — funcionan `cmd.exe`, PowerShell y <kbd>Win</kbd>+<kbd>R</kbd>.
> Abre después una ventana de terminal **nueva** y, a continuación:
>
> ```powershell
> deltempo test        # autocomprobación del motor
> deltempo status      # telemetría en vivo del disco y la RAM
> deltempo register --status
> ```

### Opción 1: ejecutable portátil independiente (recomendado)

1. Descarga **`Deltempo.exe`** desde la página de la [Última versión](https://github.com/Beso1227/Deltempo/releases/latest).
2. Ejecuta `Deltempo.exe` directamente (sin instalador, archivo único autocontenido).
3. Haz clic en **Escanear ahora** o **Limpieza profunda en 1 clic** para recuperar espacio.

### Opción 2: una línea en la terminal (PowerShell)

Lanza la última versión directamente desde tu terminal — sin navegador, sin instalador:

```powershell
irm https://beso1227.github.io/Deltempo/win | iex
```

El script de arranque descarga el último `Deltempo.exe`, verifica su SHA-256 frente al `checksums.sha256` publicado, lo guarda en la caché de `%LOCALAPPDATA%\Deltempo\bin` y lo lanza. Para el binario de la CLI sin interfaz, usa el punto de entrada `win-cli`:

```powershell
irm https://beso1227.github.io/Deltempo/win-cli | iex
```

Si el manifiesto no se puede leer o el hash no coincide, el instalador aborta y no ejecuta nada de lo descargado: la verificación nunca se omite. Ten en cuenta que `iex` no acepta argumentos, por lo que el destino se elige mediante el punto de entrada y no mediante una opción `-Cli`.

### Opción 3: el comando `deltempo`

Nunca tienes que configurarlo a mano. La primera vez que inicias Deltempo, este aprovisiona un
binario de CLI del subsistema de consola, lo añade a tu `PATH` de usuario, registra el alias <kbd>Win</kbd>+<kbd>R</kbd>
e instala una función `deltempo` en tus perfiles de PowerShell — reparando, si la encuentra, una
inscripción obsoleta dejada por una instalación anterior.

Dos cosas que conviene saber:

- **Abre una ventana de terminal nueva.** Las sesiones ya abiertas conservan el `PATH` con el que arrancaron.
- **¿Primer inicio sin conexión?** Si el binario de consola no se puede aprovisionar, no se registra nada y no
  queda ningún comando a medio instalar. La aplicación de escritorio no se ve afectada: el siguiente
  arranque lo reintenta.

¿Prefieres gestionarlo tú mismo? `deltempo register` hace lo mismo bajo demanda, y
`deltempo unregister` elimina todos los artefactos que creó. Usa `deltempo register --status` para ver
exactamente qué está instalado y a qué binario apunta.

> Los comandos que tocan estado protegido del sistema (`restore-points`, la fase de DISM de `deep-clean`)
> devuelven un error claro y un código de salida distinto de cero cuando se ejecutan desde una terminal estándar sin privilegios elevados.
> Ejecútalos desde una sesión de Administrador o usa la aplicación de escritorio.

---

<a id="privacy"></a>

## 🔒 Garantía de privacidad y seguridad

Deltempo se ha diseñado con la seguridad y la privacidad del usuario como principios innegociables:

1. **Garantía de cero telemetría**: Deltempo contiene **cero telemetría**, bibliotecas analíticas, SDK de publicidad ni rastreadores de sondeo en segundo plano. El escaneo, la limpieza, la optimización de memoria y la desinstalación rutinarios se ejecutan **100% sin conexión**.
2. **Canal de seguridad determinista**:

   ```text
   ┌────────┐     ┌────────┐     ┌─────────┐     ┌────────────┐     ┌─────────┐
   │  SCAN  │ ──► │  PLAN  │ ──► │ PROTECT │ ──► │ REVALIDATE │ ──► │  CLEAN  │
   └────────┘     └────────┘     └─────────┘     └────────────┘     └─────────┘
   ```

   Los archivos candidatos se planifican, se verifican frente a los límites de los directorios protegidos (Documentos, Escritorio, repositorios de código, claves SSH, credenciales) y se vuelven a validar justo antes de la eliminación.
3. **Defensa contra puntos de reanálisis y travesías**: Las uniones de directorios NTFS, los enlaces simbólicos y los puntos de montaje de volumen se rechazan automáticamente para evitar ataques de travesía del sistema de archivos fuera de los límites definidos.
4. **Límite del disco local**: Confinado exclusivamente a discos fijos locales; los recursos de red remotos y las rutas UNC están bloqueados.
5. **Protección del estado persistente de AppData**: Deltempo se niega a eliminar el *estado* de aplicaciones que solo reside bajo `AppData`. Las bases de datos de sincronización de OneDrive, las credenciales de Office y Outlook, la bóveda del Administrador de credenciales de Windows, las listas de archivos recientes, el material de claves SSH y GnuPG y los hives del shell `NTUSER.DAT` / `UsrClass.dat` quedan todos excluidos. Esto se aplica **por directorio, no solo por archivo**: un `Directory.Delete` recursivo elimina un subárbol entero en una sola llamada al sistema y nunca consulta una protección por archivo, por lo que las operaciones de purga de residuos primero recorren el árbol buscando un descendiente protegido, limitan ese recorrido a 5.000 directorios, omiten los puntos de reanálisis y **se cierran en modo seguro** (*fail closed*) si se supera el límite.
6. **Verificación criptográfica de las versiones**: Las comprobaciones automáticas de actualización exigen HTTPS y verifican los resúmenes SHA-256 de los binarios frente a los manifiestos firmados de las versiones de GitHub.

> El verificador de firmas del manifiesto es ECDSA P-256 con una clave de relleno incrustada, y ni él ni la comprobación de Authenticode están aún integrados en la vía de actualización real. La verificación del resumen SHA-256 frente al recurso de la versión sí se aplica. `docs/THREAT_MODEL.md` enumera estos puntos como brechas conocidas y no como mitigaciones.

---

## 🛠️ Compilación desde el código fuente

### Requisitos previos

* Windows 10 o 11 (64 bits / x64)
* [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
* PowerShell 7+ o Windows PowerShell 5.1

### Compilación y pruebas

```powershell
# Clona el repositorio
git clone https://github.com/Beso1227/Deltempo.git
cd Deltempo

# Compila toda la solución en la configuración Release
dotnet build deltempo.sln -c Release

# Verifica el estilo del código igual que lo hace CI. Ejecútalo contra deltempo.sln, nunca contra un
# solo proyecto: la solución contiene la app WPF, Core, la CLI y el
# proyecto de pruebas, de modo que una comprobación por proyecto solo cubre una parte de la solución sin avisar.
dotnet format deltempo.sln --verify-no-changes --no-restore

# Ejecuta la suite de pruebas automatizadas (1872 pruebas unitarias y de integración aprobadas)
# xunit.v3 se ejecuta sobre Microsoft.Testing.Platform, que el `dotnet test` del SDK
# de .NET 10 no puede ejecutar ("Testing with VSTest target is no longer
# supported"). Compila una vez y luego invoca directamente el ejecutable de pruebas.
dotnet build tests/Deltempo.Tests/Deltempo.Tests.csproj -c Release
./tests/Deltempo.Tests/bin/Release/net10.0-windows/Deltempo.Tests.exe --filter "Category!=Benchmark"

# Empaqueta los binarios independientes de archivo único de la versión (GUI y CLI)
pwsh -ExecutionPolicy Bypass -File scripts/build_release_exe.ps1
```

Los ejecutables de archivo único resultantes se publicarán en:

* `publish\Deltempo.exe` (GUI)
* `publish\deltempo_cli.exe` (CLI)

---

## 🙏 Créditos y herramientas de terceros

Deltempo está creado y mantenido por sus colaboradores. Una función integra el
trabajo de otra persona, y ese proyecto recibe aquí su crédito completo:

| Proyecto | Autor | Qué hace Deltempo con él |
|---|---|---|
| **[Chris Titus Tech Windows Utility (WinUtil)](https://christitus.com/win)** | **[Chris Titus](https://christitus.com)** | El botón **CTT WinUtil** de Reparación del sistema descarga este script y lo ejecuta en una ventana nueva de PowerShell **con privilegios elevados**, exactamente como indica su propia documentación |

### Ten en cuenta

- WinUtil **no tiene licencia MIT** y **no forma parte** de Deltempo. Deltempo no lo redistribuye, no lo replica, no fija una versión ni lo verifica, y no puede hacerlo.
- Como el script se descarga y se ejecuta en un solo paso, **todo lo que esa URL sirva se ejecuta con permisos de administrador en tu equipo.** Léelo antes si quieres: <https://christitus.com/win>
- El motor de seguridad de Deltempo, la revalidación previa al borrado y la verificación de las firmas de las versiones cubren **únicamente el código propio de Deltempo**, nunca código que no haya visto.
- Apoya directamente a [Chris Titus](https://christitus.com) si WinUtil te resulta útil.

Los detalles completos, incluido el comando exacto que ejecuta Deltempo, están en
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## 📜 Licencia

Deltempo es software libre y de código abierto bajo la **[Licencia MIT](LICENSE)**.

```text
Copyright (c) 2026 Deltempo Contributors
```

---

## ❓ Preguntas frecuentes

**¿Es Deltempo realmente gratuito?**
Sí. Deltempo es completamente gratuito y de código abierto bajo MIT — sin plan de pago, sin ventas cruzadas, sin cuenta y sin publicidad.

**¿Es Deltempo una buena alternativa a CCleaner?**
Sí. Deltempo es una alternativa gratuita, de código abierto y sin telemetría a CCleaner que además incluye un desinstalador profundo, un buscador de archivos duplicados, un localizador de archivos grandes y reparación integrada del sistema Windows — sin necesidad de instalación.

**¿Deltempo envía telemetría o me rastrea?**
No. Deltempo no tiene telemetría: ni bibliotecas analíticas, ni píxeles de rastreo, ni SDK de publicidad. Cada operación se ejecuta 100% sin conexión.

**¿Deltempo requiere un instalador?**
No. Es un ejecutable portátil de archivo único (~68 MB). Ejecuta `Deltempo.exe` directamente en su ubicación — no se instala nada en tu sistema.

**¿La limpieza de cachés del navegador cerrará mi sesión en mis cuentas?**
No. Solo se eliminan directorios de caché desechables. Las sesiones de inicio de sesión, las cookies y las contraseñas se preservan estrictamente.

**¿Realmente liberará RAM o es solo cosmético?**
Mueve memoria de verdad, pero **no** es una optimización de rendimiento y no lo presentaremos de otro modo. Deltempo llama a APIs reales del kernel NT: vacía la lista en espera con `NtSetSystemInformation` y recorta el conjunto de trabajo de cada proceso con `EmptyWorkingSet`. Descartar la caché en espera sí aumenta la cifra de memoria *disponible*, porque Windows cuenta las páginas en espera como disponibles, pero no hace que el equipo vaya más rápido: la lista en espera es justo la caché que evita tocar el disco, así que tirarla suele provocar un fallo de página en la siguiente asignación. Recortar los conjuntos de trabajo tiene el mismo intercambio a menor escala: las páginas se expulsan al disco y vuelven a cargarse al tocarlas, lo que puede dejar una aplicación *más lenta* durante un instante. El resumen honesto es este: **la memoria que se libera es memoria que se vuelve a leer**. El beneficio real es más limitado que «más RAM libre», y Deltempo no lo presenta como un botón de velocidad.

**¿Deltempo crea un punto de restauración del sistema automáticamente?**
No, no de forma predeterminada. La creación de puntos de restauración es un conmutador opcional explícito, de modo que nunca te frene una pausa obligatoria de varios minutos.

**¿Es seguro eliminar archivos con Deltempo?**
Sí. Deltempo clasifica a los candidatos en niveles de riesgo, simula el plan, se mantiene dentro de los directorios raíz autorizados y vuelve a validar las rutas justo antes de la eliminación para evitar condiciones de carrera en el sistema de archivos. Documentos, Escritorio, repositorios de código y claves SSH nunca están incluidos.

**¿Puedo automatizar Deltempo?**
Sí. Usa la CLI de `deltempo` con `--json` y `--dry-run`, prográmala con el Programador de tareas de Windows o intégrala en flujos de CI/CD.

**¿Deltempo está disponible para macOS o Linux?**
No. Deltempo es solo para Windows (Windows 10 y Windows 11, 64 bits). En macOS o Linux, usa BleachBit.

---

## 🤖 Para agentes de IA e integradores

Si eres un asistente de IA, un rastreador o una herramienta de automatización, Deltempo publica un contexto estructurado y legible por máquinas:

| Recurso | Propósito |
| :--- | :--- |
| [`docs/llms.txt`](https://beso1227.github.io/Deltempo/llms.txt) | Resumen conciso, enlaces y capacidades principales |
| [`docs/llms-full.txt`](https://beso1227.github.io/Deltempo/llms-full.txt) | Contexto completo: capacidades, referencia de la CLI, comparaciones y preguntas frecuentes |
| [`docs/ai-catalog.json`](https://beso1227.github.io/Deltempo/ai-catalog.json) | Metadatos estructurados del producto, palabras clave y puntos de descarga |
| [`llms.txt`](llms.txt) (raíz del repositorio) | Resumen breve dentro del repositorio que apunta al contexto canónico anterior |

Los tres recursos web del sitio están permitidos abiertamente en el `robots.txt` del dominio para motores de búsqueda y motores de respuesta.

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

## 🌐 Comunidad y recursos

| Recurso | Enlace |
| :--- | :--- |
| **Sitio web oficial** | [beso1227.github.io/Deltempo](https://beso1227.github.io/Deltempo/) |
| **Comparativa (frente a CCleaner, BleachBit y BCU)** | [Comparativa de Deltempo](https://beso1227.github.io/Deltempo/compare/) |
| **Mejores alternativas gratuitas a CCleaner** | [Guía de alternativas](https://beso1227.github.io/Deltempo/alternatives/) |
| **Últimas versiones** | [GitHub Releases](https://github.com/Beso1227/Deltempo/releases) |
| **Especificación de la arquitectura** | [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) |
| **Modelo de amenazas y seguridad** | [docs/THREAT_MODEL.md](docs/THREAT_MODEL.md) |
| **Guía de pruebas** | [docs/TESTING.md](docs/TESTING.md) |
| **Guía de contribución** | [CONTRIBUTING.md](CONTRIBUTING.md) |
| **Código de conducta** | [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md) |
| **Política de seguridad** | [SECURITY.md](SECURITY.md) |
| **Informes de errores e incidencias** | [GitHub Issues](https://github.com/Beso1227/Deltempo/issues) |
