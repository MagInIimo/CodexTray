<p align="center">
  <a href="README.md">English</a> | <a href="README.ru.md">Русский</a> | <a href="README.es.md">Español</a> | <b>Português (Brasil)</b>
</p>

# CodexTray

**Widget nativo leve de monitoramento de limites e continuação automática multi-chat para OpenAI Codex Desktop no Windows 10 / 11.**

<p align="center">
  <img src="docs/demo.gif" alt="CodexTray demo" width="420" />
</p>

![CodexTray (1 linha)](docs/widget_horizontal.png)

![Painel CodexTray](docs/popup_en.png)

## Recursos

- **Limites ao vivo de `~/.codex/sessions`:** restante de 5 horas e semanal, gráfico de histórico, contagem regressiva exata e ajuste automático para `0%` em `usage_limit_exceeded`.
- **Continuação automática multi-chat:** botão global **`ON / OFF`** (mantém os limites ao vivo), varredura dos **60 logs** mais recentes (subagentes não escondem chats reais), lista limpa de 3 cartões com scrollbar fino e ícone vetorial, envio seguro **Enter-first** (suporta rascunhos e capturas sem clicar no botão de voz), confirmação no log e modo opcional `CLI queue`.
- **Experiência nativa no Windows 10 / 11:** 3 layouts (1 linha, 2 linhas, Mini) com tooltip acima da pílula, fontes suaves `Ideal`, sincronização com [`TempTray`](https://github.com/MagInIimo/TempTray), cores personalizadas, ocultação em tela cheia, compatibilidade com `Win+Shift+S`, tema claro/escuro, **EN/RU** pelo menu de clique direito, aviso `↑ Update` e diálogo **♥ Apoiar projeto**.

## Download

| Sistema | Ambiente | Arquivo | Tamanho |
|---|---|---|---|
| Windows 10 / 11 (x64) | `.NET Framework 4.8` | [CodexTray.exe](https://github.com/MagInIimo/CodexTray/releases/download/v1.0.13/CodexTray.exe) | ~210 KB |

Versão **1.0.13** — veja o [changelog](CHANGELOG.md) ou [todas as versões](https://github.com/MagInIimo/CodexTray/releases).

## Bom saber

- Sem dependências e sem exigir administrador; instala em `%LOCALAPPDATA%\Programs\CodexTray\` e desinstala em Configurações do Windows (`--uninstall`).
- Idioma **EN/RU** em **clique direito → Language**.
- Compilação do código-fonte: `powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1`.
- Encontrou um bug? [Abra uma issue](https://github.com/MagInIimo/CodexTray/issues).

## Apoiar o projeto

CodexTray é gratuito e de código aberto. Você pode apoiar pela **[página de doações](DONATE.md)**.

## Projetos relacionados

- **[TempTray](https://github.com/MagInIimo/TempTray)** — widget nativo de temperatura CPU e GPU para a barra de tarefas do Windows 10/11.

---

[MIT License](LICENSE) © 2026 MagInIimo.
