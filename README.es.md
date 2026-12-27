<p align="center">
  <a href="README.md">English</a> | <a href="README.ru.md">Русский</a> | <b>Español</b> | <a href="README.pt-BR.md">Português (Brasil)</a>
</p>

# CodexTray

Widget nativo ligero de **monitoreo de límites y continuación automática** para **OpenAI Codex Desktop** en **Windows 10 / 11**, con estilo Fluent Design.

<p align="center">
  <img src="docs/demo.gif" alt="CodexTray demo" width="420" />
</p>

![CodexTray (1 fila)](docs/widget_horizontal.png)

![Panel CodexTray](docs/popup_en.png)

## Características

- **Límites en vivo de Codex** (leídos directamente desde `~/.codex/sessions`): porcentaje restante de 5 horas y semanal, gráfico histórico, cuenta regresiva exacta hasta el reinicio y ajuste automático a `0%` ante `usage_limit_exceeded`.
- **Continuación automática multichat:** interruptor global **`ON / OFF`** (mantiene los porcentajes en vivo), escaneo de los **60 registros** más recientes (los subagentes no ocultan chats reales), lista limpia de 3 tarjetas con scrollbar fino e icono vectorial, envío seguro **Enter-first** (compatible con borradores y capturas sin tocar el botón de voz), confirmación en el log y modo opcional `CLI queue`.
- **Experiencia nativa en Windows 10 / 11:** 3 diseños (1 fila, 2 filas, Mini) con tooltip sobre la píldora, fuentes suaves `Ideal`, sincronización de posición con [`TempTray`](https://github.com/MagInIimo/TempTray), colores personalizados, ocultamiento en juegos/videos a pantalla completa, compatibilidad con `Win+Shift+S`, tema claro/oscuro, **EN/RU** desde el menú de clic derecho, aviso `↑ Update` de GitHub y diálogo **♥ Apoyar proyecto**.
- Un solo ejecutable de ~196 KB (`.NET Framework 4.8`), instalación por usuario en `%LOCALAPPDATA%\Programs\CodexTray\` sin permisos de administrador y desinstalación desde Configuración de Windows (`--uninstall`).

## Instalación

1. Descarga **`CodexTray.exe`** desde [Releases](https://github.com/MagInIimo/CodexTray/releases/latest).
2. Ejecuta **`CodexTray.exe`**.

## Compilar desde el código fuente

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

## Apoyar el proyecto

<details>
<summary><b>Mostrar billeteras (BTC, ETH, GRAM/TON, SOL, TRC-20)</b></summary>

- **BTC:** `bc1qmgm8kumzesyp3uvzs00x2l7dkx37gxncxg6aeq` / `bc1quz3akscxttvq22u3kg60hqcq4d6up99j3r2s2j`
- **ETH:** `0xD944B27A340786b107B3190E6A5C6232fE4fdF1D` / `0xfE0A8163Eb49a7d173b3C9C5bC46e28B3A95aF58`
- **GRAM (TON):** `UQDz4pObm1jmI5KPgOYDckno1jt5KH4X50wHNiEKCtPIB8iW` / `UQDTC2KAZc65Nm2P_50RQ7AYHvhWAYZ6tjaFlkzUyJ0YIFW-` / `UQCGVX9IpbBsunHZoy0jlcliB4MZd9_8XCiLGa70vJIsxxRk`
- **SOL:** `7ng6DzVquxZdhx4zDfDAM17EwQbH6FEYV8YopbLHUuEz` / `CZvKBoecfKfULZP3Bi7s8B7hdTtxUyQ77qWkBhhJJhHh`
- **TRC-20:** `TDuMsoWon25xuW3RCWiJfFkGNfSap4nHaZ` / `TTcnfCQeyjVe27YAEVwDWAVAtaYjSAssbw`

</details>

## Proyectos relacionados

- **[TempTray](https://github.com/MagInIimo/TempTray)** — widget nativo de temperatura CPU y GPU para la barra de tareas de Windows 10/11.

## Licencia

[MIT License](LICENSE) © 2026 MagInIimo
