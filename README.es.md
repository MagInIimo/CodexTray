<p align="center">
  <a href="README.md">English</a> | <a href="README.ru.md">Русский</a> | <b>Español</b> | <a href="README.pt-BR.md">Português (Brasil)</a>
</p>

# CodexTray

**Widget nativo ligero de monitoreo de límites y continuación automática multichat para OpenAI Codex Desktop en Windows 10 / 11.**

<p align="center">
  <img src="docs/demo.gif" alt="CodexTray demo" width="420" />
</p>

![CodexTray (1 fila)](docs/widget_horizontal.png)

![Panel CodexTray](docs/popup_en.png)

## Características

- **Límites en vivo desde `~/.codex/sessions`:** porcentaje restante de 5 horas y semanal, gráfico histórico, cuenta regresiva exacta hasta el reinicio y ajuste automático a `0%` ante `usage_limit_exceeded`.
- **Continuación automática multichat:** interruptor global **`ON / OFF`** (mantiene los porcentajes en vivo), escaneo de los **60 registros** más recientes (los subagentes no ocultan chats reales), lista limpia de 3 tarjetas con scrollbar fino e icono vectorial, envío seguro **Enter-first** (compatible con borradores y capturas sin tocar el botón de voz), confirmación en el log y modo opcional `CLI queue`.
- **Experiencia nativa en Windows 10 / 11:** 3 diseños (1 fila, 2 filas, Mini) con tooltip sobre la píldora, fuentes suaves `Ideal`, sincronización con [`TempTray`](https://github.com/MagInIimo/TempTray), colores personalizados, ocultamiento en pantalla completa, compatibilidad con `Win+Shift+S`, tema claro/oscuro, **EN/RU** desde el menú de clic derecho, aviso `↑ Update` y diálogo **♥ Apoyar proyecto**.

## Descarga

| Sistema | Entorno | Archivo | Tamaño |
|---|---|---|---|
| Windows 10 / 11 (x64) | `.NET Framework 4.8` | [CodexTray.exe](https://github.com/MagInIimo/CodexTray/releases/download/v1.0.11/CodexTray.exe) | ~196 KB |

Versión **1.0.11** — consulta el [historial de cambios](CHANGELOG.md) o [todos los lanzamientos](https://github.com/MagInIimo/CodexTray/releases).

## Bueno saber

- Sin dependencias y sin permisos de administrador; se instala en `%LOCALAPPDATA%\Programs\CodexTray\` y se desinstala desde Configuración de Windows (`--uninstall`).
- Idioma **EN/RU** desde **clic derecho → Language**.
- Compilación desde código fuente: `powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1`.
- ¿Encontraste un error? [Abre un issue](https://github.com/MagInIimo/CodexTray/issues).

## Apoyar el proyecto

CodexTray es gratuito y de código abierto. Puedes agradecer mediante la **[página de donaciones](DONATE.md)**.

## Proyectos relacionados

- **[TempTray](https://github.com/MagInIimo/TempTray)** — widget nativo de temperatura CPU y GPU para la barra de tareas de Windows 10/11.

---

[MIT License](LICENSE) © 2026 MagInIimo.
