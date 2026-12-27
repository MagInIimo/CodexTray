<p align="center">
  <a href="README.md">English</a> | <a href="README.ru.md">Русский</a> | <a href="README.es.md">Español</a> | <b>Português (Brasil)</b>
</p>

# CodexTray

Widget nativo leve de **monitoramento de limites e continuação automática** para **OpenAI Codex Desktop** no **Windows 10 / 11**, com estilo Fluent Design.

<p align="center">
  <img src="docs/demo.gif" alt="CodexTray demo" width="420" />
</p>

![CodexTray (1 linha)](docs/widget_horizontal.png)

![Painel CodexTray](docs/popup_en.png)

## Recursos

- **Limites do Codex ao vivo** (lidos diretamente de `~/.codex/sessions`): restante de 5 horas e semanal, gráfico de histórico, contagem regressiva exata e ajuste automático para `0%` em `usage_limit_exceeded`.
- **Continuação automática multi-chat:** botão global **`ON / OFF`** (mantém os limites ao vivo), varredura dos **60 logs** mais recentes (subagentes não escondem chats reais), lista limpa de 3 cartões com scrollbar fino e ícone vetorial, envio seguro **Enter-first** (suporta rascunhos e capturas sem clicar no botão de voz), confirmação no log e modo opcional `CLI queue`.
- **Experiência nativa no Windows 10 / 11:** 3 layouts (1 linha, 2 linhas, Mini) com tooltip acima da pílula, fontes suaves `Ideal`, sincronização de posição com [`TempTray`](https://github.com/MagInIimo/TempTray), cores personalizadas, ocultação em jogos/vídeos fullscreen, compatibilidade com `Win+Shift+S`, tema claro/escuro, **EN/RU** pelo menu de clique direito, aviso `↑ Update` do GitHub e diálogo **♥ Apoiar projeto**.
- Executável único de ~196 KB (`.NET Framework 4.8`), instalação por usuário em `%LOCALAPPDATA%\Programs\CodexTray\` sem exigir administrador e desinstalação em Configurações do Windows (`--uninstall`).

## Instalação

1. Baixe **`CodexTray.exe`** em [Releases](https://github.com/MagInIimo/CodexTray/releases/latest).
2. Execute **`CodexTray.exe`**.

## Compilar do código-fonte

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

## Apoiar o projeto

<details>
<summary><b>Mostrar carteiras (BTC, ETH, GRAM/TON, SOL, TRC-20)</b></summary>

- **BTC:** `bc1qmgm8kumzesyp3uvzs00x2l7dkx37gxncxg6aeq` / `bc1quz3akscxttvq22u3kg60hqcq4d6up99j3r2s2j`
- **ETH:** `0xD944B27A340786b107B3190E6A5C6232fE4fdF1D` / `0xfE0A8163Eb49a7d173b3C9C5bC46e28B3A95aF58`
- **GRAM (TON):** `UQDz4pObm1jmI5KPgOYDckno1jt5KH4X50wHNiEKCtPIB8iW` / `UQDTC2KAZc65Nm2P_50RQ7AYHvhWAYZ6tjaFlkzUyJ0YIFW-` / `UQCGVX9IpbBsunHZoy0jlcliB4MZd9_8XCiLGa70vJIsxxRk`
- **SOL:** `7ng6DzVquxZdhx4zDfDAM17EwQbH6FEYV8YopbLHUuEz` / `CZvKBoecfKfULZP3Bi7s8B7hdTtxUyQ77qWkBhhJJhHh`
- **TRC-20:** `TDuMsoWon25xuW3RCWiJfFkGNfSap4nHaZ` / `TTcnfCQeyjVe27YAEVwDWAVAtaYjSAssbw`

</details>

## Projetos relacionados

- **[TempTray](https://github.com/MagInIimo/TempTray)** — widget nativo de temperatura CPU e GPU para a barra de tarefas do Windows 10/11.

## Licença

[MIT License](LICENSE) © 2026 MagInIimo
