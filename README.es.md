<p align="center">
  <a href="README.md">English</a> · <a href="README.ru.md">Русский</a> · <b>Español</b> · <a href="README.pt-BR.md">Português (Brasil)</a>
</p>

<h1 align="center">CodexTray</h1>
<p align="center"><b>Controla tus límites. Sigue avanzando.</b></p>
<p align="center">Un asistente nativo y ligero de Codex Desktop para Windows.</p>
<p align="center"><b>v2.1.6</b> · Windows 10 / 11 (x64) · 7 idiomas · MIT</p>
<p align="center">
  <a href="https://github.com/MagInIimo/CodexTray/releases/download/v2.1.6/CodexTray.exe"><b>Descargar v2.1.6</b></a> · <a href="CHANGELOG.md">Novedades</a> · <a href="https://github.com/MagInIimo/CodexTray/issues">Notificar un error</a>
</p>
<p align="right"><sub>Desarrollado por MagInIimo</sub></p>

<p align="center">
  <img src="docs/popup_en.png" alt="Resumen de CodexTray" width="350" />
  <img src="docs/popup_auto_en.png" alt="Continuación automática de CodexTray" width="350" />
</p>
<p align="center"><sub>Resumen y continuación automática — datos de demostración</sub></p>

## Novedades de 2.0

**v2.1.4:** El widget conserva su visibilidad durante toda la transición del selector de teclado de Windows 11, incluida la ventana inicial y la ventana transparente posterior.

<p align="center"><img src="docs/widget_stacked_uk.png" alt="Widget de dos filas en ucraniano; datos de demostración" width="250" /></p>
<p align="center"><sub>Widget de dos filas en ucraniano; datos de demostración</sub></p>

<p align="center"><img src="docs/widget_horizontal.png" alt="Widget horizontal con mascota de demostración" width="330" /></p>
<p align="center"><sub>Widget horizontal con mascota de demostración</sub></p>

### Tus límites de un vistazo

- El resumen muestra la cuota restante de 5 horas, el porcentaje semanal **usado** y las horas de reinicio si están disponibles. La consulta periódica de cuota se realiza por separado de la lectura de registros locales; los datos no disponibles se indican con un guion.
- La clasificación diaria muestra la proporción de **tokens observados localmente desde la medianoche local**, no la cuota de la cuenta ni los créditos gastados. Registros que faltan, otros dispositivos y ponderación de modelos pueden afectar la cobertura.
- Nombre e imagen de la mascota de Codex cuando están disponibles en la aplicación instalada. Puedes elegir una imagen local propia si la mascota está desactivada o no disponible; si no, se usa el icono estándar. Las imágenes de mascotas no se incluyen en el paquete.

### Continuación bajo tu control

- Selecciona uno o varios chats en una lista compacta con desplazamiento. La vista distingue los que están listos, en espera o pausados, y el panel nativo cambia de tamaño suavemente manteniendo su anclaje.
- Los modos **Común** e **Individual** conservan borradores por separado. El texto de un solo uso se consume únicamente con una confirmación de entrega correspondiente a su chat; el siguiente texto predeterminado sigue el idioma elegido.
- Editor multilínea integrado y redimensionable junto al panel, o superpuesto en pantallas estrechas. Crece dentro de los límites de la pantalla; ofrece desplazamiento, contador de caracteres, Listo y Cancelar.
- **Continuar ahora** omite la espera automática de reinicio, no las comprobaciones de cuota y destinatario. El texto o los adjuntos existentes en el chat verificado tienen prioridad; el texto configurado solo se usa si el campo se confirma vacío. Una entrega incierta no se reintenta a ciegas.
- **Créditos desactivados por defecto.** Si no se puede verificar la cuota o los créditos permitidos, se interrumpe el envío. Con automatización activa y agotamiento de cuota incluida confirmado explícitamente, se intenta interrumpir turnos activos verificados de los chats seleccionados. No garantiza gasto cero ni limita toda la cuenta u otras aplicaciones.

<p align="center"><img src="docs/side_editor_en.png" alt="Editor integrado de mensajes" width="780" /></p>
<p align="center"><sub>Editor integrado — datos de demostración</sub></p>

### Widget nativo y discreto

- Tres diseños (una fila, dos filas y compacto), estilos, etiquetas, temas claro/oscuro, ocultación en pantalla completa, compatibilidad DPI e inicio automático opcional.
- El widget muestra la cuota restante de forma predeterminada. Clic derecho → **Porcentajes del widget → Restante / Usado** cambia ambos porcentajes.
- Siete idiomas: inglés, ruso, ucraniano, español, portugués brasileño, alemán y francés, con detección según Windows y texto de continuación localizado.
- Compatible con [TempTray](https://github.com/MagInIimo/TempTray); incluye comprobación de actualizaciones y un interruptor global de continuación automática.

## Descarga

| Sistema | Entorno | Archivo | Tamaño |
|---|---|---|---|
| Windows 10 / 11 (x64) | `.NET Framework 4.8` | [CodexTray.exe v2.1.6](https://github.com/MagInIimo/CodexTray/releases/download/v2.1.6/CodexTray.exe) | ~487 KiB |

SHA-256: consulta las [notas de la versión](https://github.com/MagInIimo/CodexTray/releases/tag/v2.1.6).

Ejecuta el EXE para instalar o actualizar tu copia sin permisos de administrador. Todas las versiones publicadas están en [Releases](https://github.com/MagInIimo/CodexTray/releases).

## Requisitos y seguridad

- Sin dependencias adicionales a Windows y Codex Desktop. Instalación en `%LOCALAPPDATA%\Programs\CodexTray\`; desinstalación desde las aplicaciones instaladas de Windows o con `--uninstall`.
- La monitorización lee registros locales y no sube nombres de chats ni estadísticas de tokens. La automatización usa el CLI/servicio local de Codex, verificando el destinatario. Si no está disponible, se pausa; inícialo con `codex app-server daemon start`.
- Para un chat no cargado, una cuota de cuenta reciente y verificada solo se admite bajo condiciones estrictamente comprobadas del mismo perfil y con saldo de créditos de pago explícitamente cero. Los demás casos inciertos quedan en pausa.
- CodexTray es un proyecto independiente de código abierto, no un producto oficial de OpenAI. Consulta la [política de compilación y firma](CODE_SIGNING_POLICY.md).

## Compilar y probar

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\run-offline.ps1
```

Las pruebas sin conexión usan el código real y datos sintéticos, sin enviar mensajes ni consumir créditos. Historial: [CHANGELOG.md](CHANGELOG.md).

## Apoyar el proyecto

CodexTray es gratuito y de código abierto. La [página de donaciones](DONATE.md) permite apoyar el desarrollo sin desbloquear funciones adicionales.

[TempTray](https://github.com/MagInIimo/TempTray) es un widget nativo de temperatura CPU/GPU para la barra de tareas de Windows.

---

[MIT License](LICENSE) © 2026 MagInIimo.

## Exportar diagnóstico

Haz clic derecho en el widget y elige **Exportar registros de diagnóstico…**. Guarda y revisa el archivo de texto antes de compartirlo con el desarrollador. No incluye mensajes, títulos de chats, identificadores de cuenta, tokens ni rutas completas. No se carga automáticamente.
