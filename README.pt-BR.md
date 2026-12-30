<p align="center">
  <a href="README.md">English</a> · <a href="README.ru.md">Русский</a> · <a href="README.es.md">Español</a> · <b>Português (Brasil)</b>
</p>

<h1 align="center">CodexTray</h1>
<p align="center"><b>Conheça seus limites. Continue trabalhando.</b></p>
<p align="center">Um assistente nativo e leve do Codex Desktop para Windows.</p>
<p align="center"><b>v2.1.6</b> · Windows 10 / 11 (x64) · 7 idiomas · MIT</p>
<p align="center">
  <a href="https://github.com/MagInIimo/CodexTray/releases/download/v2.1.6/CodexTray.exe"><b>Baixar v2.1.6</b></a> · <a href="CHANGELOG.md">Novidades</a> · <a href="https://github.com/MagInIimo/CodexTray/issues">Relatar um erro</a>
</p>
<p align="right"><sub>Desenvolvido por MagInIimo</sub></p>

<p align="center">
  <img src="docs/popup_en.png" alt="Visão geral do CodexTray" width="350" />
  <img src="docs/popup_auto_en.png" alt="Continuação automática do CodexTray" width="350" />
</p>
<p align="center"><sub>Visão geral e continuação automática — dados de demonstração</sub></p>

## Novidades da versão 2.0

**v2.1.4:** O widget mantém sua visibilidade durante toda a transição do seletor de teclado do Windows 11, incluindo a janela inicial e a janela transparente posterior.

<p align="center"><img src="docs/widget_stacked_uk.png" alt="Widget de duas linhas em ucraniano; dados de demonstração" width="250" /></p>
<p align="center"><sub>Widget de duas linhas em ucraniano; dados de demonstração</sub></p>

<p align="center"><img src="docs/widget_horizontal.png" alt="Widget horizontal com mascote de demonstração" width="330" /></p>
<p align="center"><sub>Widget horizontal com mascote de demonstração</sub></p>

### Seus limites de relance

- A visão geral mostra a cota restante de 5 horas, o percentual semanal **usado** e os horários de reinício, quando disponíveis. A consulta periódica de cota é separada da leitura de logs locais; dados indisponíveis aparecem como um traço.
- O ranking diário mostra a participação de **tokens observados localmente desde a meia-noite local**, não da cota da conta nem dos créditos gastos. Logs ausentes, outros dispositivos e pesos dos modelos podem afetar a cobertura.
- Nome e imagem do mascote do Codex quando disponíveis no aplicativo instalado. Escolha uma imagem local própria para quando o mascote estiver desativado ou indisponível; sem ela, aparece o ícone padrão. As imagens dos mascotes não fazem parte do pacote.

### Continuação no seu controle

- Selecione um ou vários chats em uma lista compacta com rolagem. A prévia distingue destinatários prontos, aguardando e pausados, e o painel nativo redimensiona suavemente mantendo sua âncora.
- Os modos **Compartilhado** e **Por chat** preservam rascunhos separados. O texto de uso único só é consumido após confirmação de entrega correspondente ao chat; o próximo texto padrão segue o idioma escolhido.
- Editor multilinha integrado e redimensionável ao lado do painel, ou sobreposto em telas estreitas. Cresce nos limites da tela, com rolagem, contador de caracteres e botões Concluir/Cancelar.
- **Continuar agora** ignora o atraso automático de reinício, mas não as verificações de cota e destinatário. Texto ou anexos existentes no chat verificado têm prioridade; o texto configurado só é usado se o campo estiver comprovadamente vazio. Uma entrega incerta não é repetida às cegas.
- **Créditos desativados por padrão.** Se a cota ou créditos permitidos não puderem ser confirmados, o envio pausa. Com automação ativa e esgotamento da cota incluída confirmado explicitamente, o app tenta interromper turnos ativos verificados dos chats selecionados. Não garante gasto zero nem limita toda a conta ou outros apps.

<p align="center"><img src="docs/side_editor_en.png" alt="Editor integrado de mensagens" width="780" /></p>
<p align="center"><sub>Editor integrado — dados de demonstração</sub></p>

### Widget nativo e discreto

- Três layouts (uma linha, duas linhas e compacto), estilos, rótulos, temas claro/escuro, ocultação em tela cheia, suporte a DPI e início automático opcional.
- O widget mostra a cota restante por padrão. Clique direito → **Percentuais do widget → Restante / Usado** altera ambos os percentuais.
- Sete idiomas: inglês, russo, ucraniano, espanhol, português brasileiro, alemão e francês, com detecção pelo Windows e texto de continuação localizado.
- Compatível com [TempTray](https://github.com/MagInIimo/TempTray); verificação integrada de atualizações e interruptor global de continuação automática.

## Download

| Sistema | Ambiente | Arquivo | Tamanho |
|---|---|---|---|
| Windows 10 / 11 (x64) | `.NET Framework 4.8` | [CodexTray.exe v2.1.6](https://github.com/MagInIimo/CodexTray/releases/download/v2.1.6/CodexTray.exe) | ~487 KiB |

SHA-256: consulte as [notas da versão](https://github.com/MagInIimo/CodexTray/releases/tag/v2.1.6).

Execute o EXE para instalar ou atualizar sua cópia sem exigir administrador. Todas as versões publicadas estão em [Releases](https://github.com/MagInIimo/CodexTray/releases).

## Requisitos e segurança

- Sem dependências adicionais além do Windows e Codex Desktop. Instalação em `%LOCALAPPDATA%\Programs\CodexTray\`; desinstalação pelos aplicativos instalados do Windows ou com `--uninstall`.
- O monitoramento lê logs locais e não envia nomes de chats nem estatísticas de tokens. A automação usa o CLI/serviço local do Codex e verifica o destinatário. Se estiver indisponível, o envio pausa; inicie com `codex app-server daemon start`.
- Para um chat não carregado, uma cota de conta recente e verificada só é aceita em condições rigorosamente verificadas do mesmo perfil, com saldo de créditos pagos explicitamente zero. Outros casos incertos ficam pausados.
- CodexTray é um projeto independente de código aberto, não um produto oficial da OpenAI. Veja a [política de compilação e assinatura](CODE_SIGNING_POLICY.md).

## Compilar e testar

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\run-offline.ps1
```

Os testes offline usam código real e dados sintéticos, sem enviar mensagens nem consumir créditos. Histórico: [CHANGELOG.md](CHANGELOG.md).

## Apoiar o projeto

CodexTray é gratuito e de código aberto. A [página de doações](DONATE.md) permite apoiar o desenvolvimento sem desbloquear recursos adicionais.

[TempTray](https://github.com/MagInIimo/TempTray) é um widget nativo de temperatura de CPU/GPU para a barra de tarefas do Windows.

---

[MIT License](LICENSE) © 2026 MagInIimo.

## Exportar diagnóstico

Clique com o botão direito no widget e escolha **Exportar logs de diagnóstico…**. Salve e revise o arquivo antes de compartilhá-lo com o desenvolvedor. Não inclui mensagens, títulos de chats, identificadores de conta, tokens ou caminhos completos. Nada é enviado automaticamente.
