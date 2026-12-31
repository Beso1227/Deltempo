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

  <p><strong>Limpiador de Windows y optimizador de memoria gratuito y de código abierto: una alternativa a CCleaner sin telemetría, construida para la era de la IA. Análisis de IA integrado y control total mediante agentes de código vía MCP. Mapa de disco, historial de escaneos, descarga verificada/Bóveda de deshacer, duplicados, desinstalador profundo y diagnósticos de fallos. Winget · Scoop · PowerShell en una línea.</strong></p>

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
    <a href="https://github.com/Beso1227/Deltempo/releases"><img alt="Total downloads (live)" src="https://img.shields.io/github/downloads/Beso1227/Deltempo/total?style=flat&amp;label=DOWNLOADS&amp;color=8B5CF6&amp;labelColor=16212B" height="28" /></a>
    <a href="https://beso1227.github.io/Deltempo/downloads/">Gráfico de descargas interactivo en vivo &rarr;</a>
  </p>

  <p>
    <a href="https://github.com/Beso1227/Deltempo/releases/latest"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/v/release/Beso1227/Deltempo?style=flat&label=RELEASE&color=00F2B0&labelColor=16212B"><img alt="Última versión" src="https://img.shields.io/github/v/release/Beso1227/Deltempo?style=flat&label=RELEASE&color=00F2B0" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo/actions/workflows/ci.yml"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/actions/workflow/status/Beso1227/Deltempo/ci.yml?style=flat&label=CI&logo=github&labelColor=16212B"><img alt="Estado de compilación CI" src="https://img.shields.io/github/actions/workflow/status/Beso1227/Deltempo/ci.yml?style=flat&label=CI&logo=github" height="28" /></picture></a>
    <a href="docs/TESTING.md"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/tests-2026_passed-00F2B0?style=flat&label=QUALITY&labelColor=16212B"><img alt="Pruebas: 2026 aprobadas, 0 fallidas" src="https://img.shields.io/badge/tests-2026_passed-00F2B0?style=flat&label=QUALITY" height="28" /></picture></a>
    <a href="LICENSE"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/license/Beso1227/Deltempo?style=flat&label=LICENSE&color=00F2B0&logo=github&labelColor=16212B"><img alt="Licencia: MIT" src="https://img.shields.io/github/license/Beso1227/Deltempo?style=flat&label=LICENSE&color=00F2B0&logo=github" height="28" /></picture></a>
  </p>

  <p>
    <a href="https://dotnet.microsoft.com/"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/.NET-11-512BD4?style=flat&label=RUNTIME&logo=dotnet&logoColor=white&labelColor=16212B"><img alt=".NET 11" src="https://img.shields.io/badge/.NET-11-512BD4?style=flat&label=RUNTIME&logo=dotnet&logoColor=white" height="28" /></picture></a>
    <a href="https://learn.microsoft.com/dotnet/csharp/"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/C%23-14-239120?style=flat&label=LANGUAGE&logo=csharp&logoColor=white&labelColor=16212B"><img alt="C# 14" src="https://img.shields.io/badge/C%23-14-239120?style=flat&label=LANGUAGE&logo=csharp&logoColor=white" height="28" /></picture></a>
    <a href="#at-a-glance"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/windows_10_%2F_11_x64-0078D4?style=flat&label=PLATFORM&logo=windows&labelColor=16212B"><img alt="Compatibilidad de plataforma" src="https://img.shields.io/badge/windows_10_%2F_11_x64-0078D4?style=flat&label=PLATFORM&logo=windows" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo/releases/latest"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/portable_single--file-F59E0B?style=flat&label=BINARY&labelColor=16212B"><img alt="Archivo único portátil" src="https://img.shields.io/badge/portable_single--file-F59E0B?style=flat&label=BINARY" height="28" /></picture></a>
  </p>

  <p>
    <a href="#privacy"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/zero_telemetry-00F2B0?style=flat&label=PRIVACY&labelColor=16212B"><img alt="Cero telemetría, 100% sin conexión" src="https://img.shields.io/badge/zero_telemetry-00F2B0?style=flat&label=PRIVACY" height="28" /></picture></a>
    <a href="docs/THREAT_MODEL.md"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/STRIDE_hardened-8B5CF6?style=flat&label=SECURITY&labelColor=16212B"><img alt="Endurecido según STRIDE" src="https://img.shields.io/badge/STRIDE_hardened-8B5CF6?style=flat&label=SECURITY" height="28" /></picture></a>
    <a href="docs/ARCHITECTURE.md#safety-pipeline"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/two--phase_verified-8B5CF6?style=flat&label=SAFETY&labelColor=16212B"><img alt="Seguridad verificada en dos fases" src="https://img.shields.io/badge/two--phase_verified-8B5CF6?style=flat&label=SAFETY" height="28" /></picture></a>
    <a href="docs/ARCHITECTURE.md"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/NT_kernel_native-0DD3BA?style=flat&label=MEMORY&labelColor=16212B"><img alt="Motor de memoria nativo del kernel NT" src="https://img.shields.io/badge/NT_kernel_native-0DD3BA?style=flat&label=MEMORY" height="28" /></picture></a>
  </p>

  <p>
    <a href="#quick-start"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/one--line_install-00F2B0?style=flat&label=SETUP&labelColor=16212B"><img alt="Instalación en una línea" src="https://img.shields.io/badge/one--line_install-00F2B0?style=flat&label=SETUP" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/stars/Beso1227/Deltempo?style=flat&label=STARS&color=F59E0B&logo=github&labelColor=16212B"><img alt="Estrellas de GitHub" src="https://img.shields.io/github/stars/Beso1227/Deltempo?style=flat&label=STARS&color=F59E0B&logo=github" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo/pulls"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/PRs_welcome-00F2B0?style=flat&label=CONTRIBUTING&labelColor=16212B"><img alt="Se aceptan PR" src="https://img.shields.io/badge/PRs_welcome-00F2B0?style=flat&label=CONTRIBUTING" height="28" /></picture></a>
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

## La primera app de limpieza para Windows construida para la era de la IA

**Deltempo combina un limpiador de Windows de precisión, un desinstalador profundo, un gestor de procesos/inicio en tiempo real, optimización de memoria nativa del kernel NT, herramientas de reparación del sistema, inteligencia de disco medida y una capa de control para agentes de código en una sola app portátil de código abierto.**

> **Los agentes de IA inspeccionan y proponen. El motor de seguridad determinista de Deltempo decide qué puede ocurrir.**

Conecta cualquier agente de código compatible con MCP con un solo pegar — Ajustes → **Agentes de IA (MCP)** → **Copiar prompt del agente** — y el agente podrá inspeccionar tu PC, explicar qué ocupa espacio, ordenar oportunidades de recuperación y preparar planes de limpieza en seco. Nada se borra sin un código de confirmación explícito de un solo uso. Cada cifra se mide, se deriva de datos medidos o se marca explícitamente como no disponible.

---

## Por qué existe Deltempo

La mayoría de los limpiadores te pide confiar en una caja negra. Deltempo se construyó con la idea contraria:

- **Medido, nunca inventado.** Los totales de escaneo provienen de un recorrido real. Las incógnitas se nombran. “Liberado” significa verificado tras la ejecución — no copiado de una estimación previa.
- **Seguridad antes de borrar.** Los archivos se clasifican por niveles de riesgo, se planifican primero, se limitan a raíces autorizadas, se protegen cuando se modificaron recientemente y se revalidan justo antes de eliminarlos.
- **Sin instalación requerida.** Deltempo es una GUI portátil de un solo archivo más una CLI de consola compañera. Sin cuenta, sin anuncios, sin ofertas integradas, sin servicio en segundo plano y sin telemetría. Incluye 2026 pruebas automatizadas (100 % aprobadas, 0 fallidas; las pruebas que requieren un requisito previo no disponible del host informan de una omisión en tiempo de ejecución en lugar de desactivarse en tiempo de compilación) más fuzzing adversarial del sistema de archivos.
- **Humanos y agentes usan los mismos hechos.** La GUI, la CLI JSON, el comando `ask`, el informe de salud y el servidor MCP exponen el mismo estado medido y las mismas decisiones de seguridad.
- **Las rutas de reparación quedan visibles.** Cuando un archivo o ubicación no debe tocarse, Deltempo explica el rechazo en lugar de ocultarlo en silencio o adivinar.

---

## Todas las funciones de un vistazo

### 🧹 Limpieza de almacenamiento de precisión — más de 26 ámbitos

> Cachés y registros desechables en Windows, navegadores, juegos, herramientas de desarrollo, apps de mensajería y la Microsoft Store — clasificados antes de ofrecerse.

- Más de 26 ámbitos registrados para temporales de usuario/sistema, cachés de navegador, cachés de shaders de GPU y juegos, paquetes de desarrollo, cachés de mensajería/multimedia, registros, volcados, miniaturas, residuos de Windows Update, datos de Delivery Optimization y más.
- **Escudo de seguridad de 24 horas** opcional: los archivos modificados recientemente se protegen de la limpieza por defecto.
- **Simulación primero** donde importa, con vistas previas por categoría antes de ejecutar.
- **Modo Papelera de reciclaje** para borrado recuperable, o borrado permanente solo cuando se selecciona explícitamente.
- **Revalidación TOCTOU** justo antes de eliminar: se vuelven a comprobar rutas canónicas, atributos, límites y estado de seguridad.
- **Rechazos deliberados** para ubicaciones críticas que solo parecen cachés — cachés fuente de MSI, raíces de instalación .NET por usuario, raíces raíz de proveedores de controladores, fuentes extraídas de Cargo, datos de recuperación de Audacity, datos de reversión de Defender, ajustes de EA Desktop.
- Detección de apps huérfanas de Microsoft Store desde evidencia del repositorio AppModel, reportada con cautela y nunca preseleccionada.

### 🗺️ Mapa de disco — ve exactamente dónde está cada byte

> Convierte cualquier carpeta en un mapa interactivo: cada archivo dimensionado por sus bytes, cada carpeta explorable, cada escaneo recordado.

- Elige cualquier carpeta o unidad. Los resultados aparecen como **Treemap**, **Sunburst**, **Círculos** o la vista isométrica **Disk City**.
- Haz clic en carpetas para entrar; las rutas de navegación te devuelven arriba.
- Colorea por tamaño, contexto de edad/seguridad o la puntuación de recuperación explicable.
- La cola se pliega en un cubo “Otros” sin cambiar los totales — menos fichas, nunca menos bytes declarados.
- **Historial de escaneos:** cada escaneo se guarda. Compara dos escaneos cualesquiera para ver qué se añadió, eliminó, creció o menguó.
- **Vigilancia en vivo:** los archivos cambiados pulsan en su lugar y los escritores más activos se ordenan por crecimiento observado.
- **Gramática de consultas:** filtra con expresiones como `size>500mb ext:mp4 used>1y`, más traducción a palabras llanas mostrada antes de ejecutarse.
- **Tooltips a escala humana:** contexto calculado solo desde las fotos/vídeos/audio propios de esa carpeta cuando existen suficientes archivos comparables.
- **Exportar:** datos CSV, gráfico SVG, captura PNG o el recibo de volumen equilibrado.

### 📊 Tendencias, presupuestos, previsiones y el recibo de GB perdidos

- **Tendencias** grafica el total de bytes entre instantáneas guardadas y resume el cambio neto desde el escaneo anterior.
- Las **previsiones de disco lleno y de presupuesto** usan regresión lineal solo cuando existe historial estable suficiente. Poco historial, un intervalo menor de un día, uso decreciente o crecimiento errático devuelven un rechazo honesto en lugar de una fecha inventada.
- Los **presupuestos de carpeta** muestran uso frente a límite y la fecha proyectada de superación.
- La **contabilidad de volumen** reconcilia total/usado/libre con líneas medidas para archivos recorridos, archivos de memoria del kernel, Papelera de reciclaje, almacenamiento VSS y el almacén de componentes cuando corresponde. El resto se denomina **Sin contabilizar** — nunca se pliega en otra línea para parecer ordenado.
- Los **registros de escaneo más recientes primero** hacen el crecimiento atribuible en lugar de misterioso.

### ♻️ Traslados verificados: descarga y Bóveda de deshacer

- **Descargar (Offload)** copia archivos a otra unidad, verifica cada copia byte a byte con SHA-256 leído desde el destino, escribe un manifiesto, revierte todo el lote si algo falla, y solo entonces recicla los originales. Nunca sobrescribe destinos existentes.
- **Bóveda de deshacer (Undo Vault)** guarda opcionalmente copias verificadas por hash antes de reciclar por lotes, con límites de tamaño, poda por retención y restauración byte a byte (incluidas marcas de tiempo) incluso después de vaciar la Papelera.
- Un archivo demasiado grande para proteger se deja sin borrar en vez de borrarse sin protección.

### 🔍 Archivos grandes, duplicados e inteligencia de recuperación

- **Inspector de archivos grandes** con grupos categorizados por IA, niveles de riesgo, ordenación, veredictos explicables, movimiento a la Papelera, revelar en el Explorador e inspección puntual.
- Los **duplicados exactos** se encuentran por etapas — agrupación por tamaño, hash de cabecera y SHA-256 completo — para que el escaneo siga rápido sin debilitar la prueba.
- Las **imágenes casi duplicadas** usan agrupación perceptual dHash para copias redimensionadas/recodificadas. Es solo informe: la similitud perceptual no se trata como identidad de bytes.
- La **puntuación de recuperación explicable** ordena las oportunidades usando percentil de tamaño, evidencia de edad/último uso, regenerabilidad, existencia de duplicados, marcas de descarga de Windows y copias de seguridad comprobables en otros lugares. Las señales no medidas reducen la confianza y se nombran; cero nunca sustituye a “desconocido”. La puntuación ordena y explica — los niveles de seguridad siguen decidiendo el borrado.
- La **contabilidad de volumen** expone el recibo equilibrado en lugar de fingir que los archivos visibles explican cada byte usado.

### 🎮 Inteligencia de juegos y aplicaciones

- **Bibliotecas de Steam:** análisis real de `libraryfolders.vdf`, tamaños de instalación medidos junto a los reportados por Steam; instalación base, caché de shaders y contenido de Workshop medidos por separado. Solo la caché de shaders se presenta como recuperable porque se regenera.
- **Informe de huella de AppData:** cuenta de solo lectura, de mayor a menor, del consumo de AppData con evidencia de apps huérfanas de la Store.
- **Desinstalador profundo:** inventario de registro y Store, eliminación silenciosa masiva, puntos de restauración opcionales, limpieza residual de AppData/ProgramData/registro/inicio/accesos directos y borrado forzado para instaladores rotos.
- **Buscador de credenciales extraviadas:** encuentra archivos tipo clave fuera de su hogar por nombre/ubicación solamente. El contenido nunca se lee; no hay botón de borrado — solo un renombre confirmado a su hogar adecuado.

### ⚡ Inicio, procesos e inteligencia del sistema

- Administrador de inicio con valoraciones de impacto y veredictos de tres niveles “¿se romperá algo si lo desactivo?”.
- Desactivaciones de inicio reversibles mediante un área de respaldo del registro propia de Deltempo.
- Administrador de procesos en tiempo real con huella de memoria, iconos, contexto de editor/ruta, recorte de working set y terminación protegida.
- Inteligencia de servicios/inicio usando evidencia local determinista, con enriquecimiento de IA en línea opcional solo cuando está activado.
- Descripciones de apps y evidencia de identidad ayudan a distinguir componentes reales del sistema de lanzadores desechables.

### 🧠 Optimización nativa de memoria de Windows

- Usa mecanismos documentados de Windows/NT como gestión de la lista de reserva, recorte de working sets, gestión de la caché del sistema, gestión de páginas modificadas y zonas de memoria relacionadas.
- **Exclusiones de recorte:** fija procesos en Ajustes → Memoria cuyos working sets nunca deben recortarse por el motor de RAM, Smart Clean o las rutas de impulso de la CLI.
- Los rechazos de procesos protegidos siguen siendo centrales; las exclusiones del usuario añaden una capa en lugar de sustituir las reglas de seguridad.
- **Clic central en el icono de la bandeja** purga la memoria de reserva al instante.
- Las opciones de optimización por presión y programadas son medidas y conscientes de permisos.

### 🛠️ Reparación y mantenimiento del sistema

- SFC, análisis/reparación del almacén de componentes DISM, limpieza de WinSxS, CHKDSK, restablecimiento de Windows Update/BITS, restablecimiento de red y gestión de puntos de restauración/VSS.
- Integración del lanzador de Chris Titus Tech WinUtil (terceros; enlazado y acreditado, no incluido como código de Deltempo).
- Las visitas/tareas programadas y AutoClean están protegidas por preview en la primera ejecución, límites semanales y por ejecución, y umbrales de preguntar primero cuando se configuran.
- Flujo de actualización firmado con comprobaciones de integridad por etapas, informes medidos y gestión transaccional orientada a recuperación.

### 🤖 IA que explica — sin anular la seguridad

- Análisis de IA multiproveedor opcional para archivos grandes, elementos de inicio y apps instaladas.
- Los proveedores incluyen inteligencia local integrada y extremos en línea/locales configurables por el usuario como Ollama, con validación y gestión de credenciales.
- La salida de la IA es contexto consultivo. No puede promover un archivo protegido a borrable; el motor de seguridad determinista sigue siendo la autoridad.
- Los informes de IA en caché caducan según los ajustes de retención para que los veredictos obsoletos no aparenten actualidad.
- La **puntuación de recuperación** deliberadamente no es un oráculo: cada contribución y señal ausente puede inspeccionarse.

### 🔌 Control por agentes de código: CLI + MCP

> Una única CLI portable funciona para humanos, scripts, CI y agentes de código compatibles con MCP. Sin instalar un servidor aparte y sin listener de red.

#### Conecta un agente en un solo pegar

1. Abre **Ajustes → Agentes de IA (MCP)** en Deltempo.
2. Haz clic en **Copiar prompt del agente**.
3. Pégalo en Claude, Cursor, Copilot u otro agente compatible con MCP.
4. Deja que el agente registre Deltempo, recargue sus herramientas y ejecute un informe de salud.

El comando de servidor compatible es simplemente:

```text
<ruta-a-deltempo_cli.exe> mcp
```

#### Herramientas MCP

| Herramienta | Propósito |
| :--- | :--- |
| `get_health_report` | Dossier medido del PC; `deep=true` añade duplicados y Steam |
| `get_drive_status` | Capacidad y espacio libre medidos de la unidad del sistema |
| `get_recent_errors` | Metadatos recientes de incidentes locales |
| `list_scan_history` | Instantáneas guardadas de una carpeta |
| `diff_scan_history` | Archivos añadidos/eliminados/cambiados y cambio neto en bytes |
| `find_duplicates` | Grupos duplicados exactos y bytes desperdiciados |
| `find_near_duplicate_images` | Grupos de imágenes casi duplicadas perceptuales (solo informe) |
| `get_volume_accounting` | Recibo equilibrado del espacio usado |
| `list_steam_libraries` | Bibliotecas/juegos y totales de caché de shaders |
| `get_reclaim_opportunities` | Candidatos de recuperación ordenados y explicables |
| `plan_cleanup` | Crear un plan de limpieza en seco y código de confirmación |
| `execute_plan` | Ejecutar solo con el código válido, no caducado y de un solo uso de ese plan |

#### Garantía de seguridad del agente

- Los agentes pueden inspeccionar y proponer.
- La ejecución destructiva requiere un ID de plan más su código de confirmación de un solo uso.
- Los códigos caducan, son de un solo uso y se almacenan solo como hashes.
- Cada ruta se revalida en tiempo de ejecución con el mismo motor de seguridad determinista usado por la GUI y la CLI.
- Los planes, rechazos, ejecuciones y fallos se registran localmente.
- MCP usa solo stdio local; Deltempo no abre un listener de red para agentes.

#### ¿Sin cliente MCP? Usa el mismo motor directamente

```powershell
deltempo report --json
deltempo report --deep --json
deltempo ask "find videos I have not opened in a year larger than 1 GB"
deltempo ask "clean old temp files" --json
```

`ask` muestra primero su traducción local. La intención de limpieza crea un plan en seco; nunca borra directamente.

### 🩺 Diagnósticos e informes de fallos

Deltempo está diseñado para que los fallos produzcan evidencia en lugar de callejones sin salida.

- Los paquetes de incidentes locales capturan tipo/mensaje de excepción, excepciones internas, evidencia de pila saneada, código de error, detalles de app/SO/runtime, estado medido de la unidad, contexto de operación y una cola de registro reciente redactada.
- Secretos, tokens, nombres de usuario, prefijos exactos de perfil y contenidos de archivos se redactan por defecto.
- El diálogo de fallo ofrece **Copiar diagnósticos**, **Copiar archivo de registro**, **Abrir carpeta de diagnósticos** y **Reportar en GitHub**.
- El botón de GitHub abre un formulario de informe de fallo prellenado en el host fijo del repositorio de Deltempo. Nada se envía automáticamente.
- Los incidentes de terminal pueden inspeccionarse con:

```powershell
deltempo diagnostics list
deltempo diagnostics show <incident-id>
deltempo diagnostics open
```

- Los diagnósticos permanecen locales salvo que el usuario copie, adjunte o envíe explícitamente un informe.

### 🎨 Experiencia y accesibilidad

- La GUI y la CLI de Deltempo comparten el mismo motor de seguridad y medición.
- Se admiten temas oscuro/claro, estados de alto contraste, foco de teclado y diseños RTL en todo el producto.
- La CLI tiene un banner Slant/Ocean animado en terminales interactivas, mientras que la salida JSON, canalizada, silenciosa, `NO_COLOR` y `--no-anim` permanece limpia y segura para máquinas.
- La integración con la bandeja proporciona acciones rápidas de memoria sin abrir la ventana principal.

---

## 🧭 Cómo se compara Deltempo

| Capacidad | **Deltempo** | Limpiadores típicos | BleachBit | Bulk Crap Uninstaller | Windows Storage Sense |
| :--- | :---: | :---: | :---: | :---: | :---: |
| Licencia y código | **MIT open source** | Propietario | GPLv3 | Apache 2.0 | Propietario |
| Telemetría | **Cero; offline por defecto** | Variable | Cero | Mínima | Diagnósticos de Windows |
| Anuncios/ofertas | **Nunca** | A menudo | Ninguno | Ninguno | Ninguno |
| Ámbitos de caché de precisión | **Más de 26 ámbitos medidos** | Básico | Limitado | N/A | Básico |
| Inteligencia interactiva de disco | **Mapa de disco + historial + previsiones** | Limitada | Limitada | Ninguna | Desglose básico |
| Descubrimiento de duplicados | **Exacto + perceptual** | Básico | Limitado | Ninguno | Ninguno |
| Offload verificado/Cofre de deshacer | **Sí** | Ninguno | Ninguno | Ninguno | Ninguno |
| Zonas nativas de memoria | **Sí** | Limitado/de pago | Ninguna | Ninguna | Básicos de procesos |
| Inteligencia de inicio | **Veredictos en tres niveles** | Listas de interruptores | Ninguna | Lista del registro | Métricas básicas |
| Desinstalación profunda + restos | **Sí** | De pago/parcial | Ninguna | Sí | Básica |
| Reparación del sistema | **SFC/DISM/CHKDSK integrados** | De pago/parcial | Ninguna | Ninguna | Manual |
| Análisis de IA | **Opcional, consultivo, con seguridad** | Variable | Ninguno | Ninguno | Ninguno |
| Agentes de código | **MCP + CLI JSON + ask** | CLI limitada | CLI básica | CLI básica | Ninguno |
| Seguridad plan/confirmar para agentes | **Planes de un solo uso con caducidad** | Ninguno | Ninguno | Ninguno | Ninguno |
| Diagnósticos de fallos | **Paquetes locales + informe en GitHub en un clic** | Variable | Issues/registros | Registros | Comentarios de Windows |
| Distribución | **GUI + CLI portables de un solo archivo** | Instalador/servicios | Instalador/portable | Instalador/runtime | Integrado |

---

## 💻 Esenciales de la CLI

Comandos cotidianos:

```powershell
deltempo scan
deltempo clean --dry-run
deltempo smart-clean --dry-run
deltempo deep-clean --dry-run
deltempo boost
deltempo large
deltempo appdata-report --top 15
deltempo duplicates --perceptual
deltempo status
deltempo report --json
deltempo ask "find videos I have not opened in a year larger than 1 GB"
deltempo mcp
```

Las banderas útiles incluyen `--json`, `--dry-run`, `--recycle-bin`, `--safe`, `--yes`, `--silent`, `--deep`, `--root`, `--top` y `--no-anim`. Ejecuta `deltempo help` para la referencia completa.

---

## 🛡️ Modelo de seguridad y privacidad

La promesa central de Deltempo es deliberadamente estrecha:

1. **Planificar antes de actuar.** La salida de simulación muestra el mismo plan determinista usado para ejecutar.
2. **Clasificar antes de ofrecer.** Documentos del usuario, credenciales, sesiones activas, rutas protegidas del sistema, escapes por enlaces simbólicos y ubicaciones críticas que parecen cachés se tratan con cautela.
3. **Revalidar antes de borrar.** El estado puede cambiar entre el escaneo y la ejecución; Deltempo vuelve a comprobar en el momento de la acción.
4. **Medir después de actuar.** Los bytes liberados reportados se basan en operaciones completadas, no en estimaciones optimistas.
5. **Local por defecto.** Diagnósticos, historial de escaneos, diarios y ajustes permanecen en el PC del usuario. Las funciones de red son explícitas y opcionales.
6. **Los agentes proponen; el motor decide.** MCP y la IA nunca eluden ProtectionPolicy, la contención de raíces, las comprobaciones de enlaces ni los requisitos de confirmación.

---

## ❓ Preguntas frecuentes

**¿Deltempo es realmente gratuito y de código abierto?**
Sí. Deltempo tiene licencia MIT, no tiene anuncios ni ofertas integradas y puede usarse de forma portable sin instalación.

**¿Envía telemetría?**
No. El escaneo, la limpieza, la memoria, la desinstalación y los informes de diagnóstico principales operan localmente. La IA en línea y las comprobaciones de actualización son funciones separadas y explícitas.

**¿Un agente de IA borra archivos por sí solo?**
No. La limpieza por agentes comienza como un plan en seco. La ejecución requiere su código de confirmación de un solo uso y Deltempo revalida cada ruta al ejecutar.

**¿Qué ocurre si Deltempo falla?**
Captura un paquete de incidentes local redactado cuando es posible. El diálogo de fallo permite copiar diagnósticos/archivos de registro o abrir un informe de GitHub prellenado. Nada se envía automáticamente.

**¿Qué versiones de Windows son compatibles?**
Windows 10 y Windows 11 en compilaciones compatibles de 64 bits/ARM64.

**¿Necesito mantener un terminal abierto?**
No. La GUI, la CLI, el mantenimiento programado y la sesión MCP se ejecutan solo cuando se lanzan.

---

## 🤖 Para agentes de IA e integradores

Deltempo publica contexto estructurado para motores de respuesta y automatización:

| Recurso | Propósito |
| :--- | :--- |
| `docs/llms.txt` | Resumen conciso del producto y capacidades |
| `docs/llms-full.txt` | Contexto completo, referencia CLI, comparativas y FAQ |
| `docs/ai-catalog.json` | Metadatos estructurados, versión, capacidades y extremos de descarga |
| `deltempo report --json` | Dossier medido en vivo de la máquina |
| `deltempo mcp` | Herramientas MCP locales interactivas para agentes de código |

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
* [.NET 11.0 SDK](https://dotnet.microsoft.com/download/dotnet/11.0)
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

# Ejecuta la suite de pruebas automatizadas (2026 pruebas unitarias y de integración aprobadas)
# xunit.v3 se ejecuta sobre Microsoft.Testing.Platform, que el `dotnet test` del SDK
# de .NET 11 no puede ejecutar ("Testing with VSTest target is no longer
# supported"). Compila una vez y luego invoca directamente el ejecutable de pruebas.
dotnet build tests/Deltempo.Tests/Deltempo.Tests.csproj -c Release
./tests/Deltempo.Tests/bin/Release/net11.0-windows/Deltempo.Tests.exe --filter "Category!=Benchmark"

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
