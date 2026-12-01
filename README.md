# pauto

App nativo ultraleve para Windows que pausa o **Spotifast** automaticamente quando um player de vídeo/mídia começa a tocar em qualquer navegador **ou em programas configurados** (como DaVinci Resolve, Premiere, After Effects, CapCut, DAWs, etc.) e retoma a música sozinho quando eles param — **apenas** quando foi o `pauto` que pausou.

## Como funciona

- Usa o **SMTC (System Media Transport Controls)** nativo do Windows para navegadores e o **Mixer de Áudio (WASAPI / Core Audio)** nativo para programas desktop que não usam SMTC — sem extensão no navegador, sem API/login do Spotify e sem dependências externas.
- Reage por eventos do sistema (~0% de CPU parado) e faz polling leve no WASAPI apenas quando há programas customizados configurados.
- **Pausa instantânea (`0ms`)** quando qualquer navegador (Chrome, Edge, Brave, Opera/GX, Firefox, Zen, Arc, Vivaldi, etc.) começa a tocar mídia, e pausa rápida quando um programa monitorado emite áudio em qualquer saída ativa do Windows.
- **Retomada automática** (`350ms` anti-flicker para navegadores; `1500ms` configurável para programas customizados, com opção de modo "só pausar").
- Respeita seus comandos manuais:
  - Se você já tinha pausado o Spotifast manualmente, o `pauto` nunca dá play sozinho depois.
  - Se você der play manualmente no Spotifast enquanto um vídeo está rodando, o `pauto` não briga com você.

## Requisitos

- Windows 10 ou Windows 11 (usa apenas o compilador `csc.exe` e as bibliotecas `.NET Framework 4.x` / `WinMetadata` que já vêm no Windows).

## Compilar e testar

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Isso roda os testes unitários da máquina de estados e gera o executável em `dist\pauto.exe`.

Para rodar somente os testes:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -TestOnly
```

## Usar

Execute `.\dist\pauto.exe`. Um ícone discreto aparece na bandeja do sistema (perto do relógio):

- **Verde:** monitorando.
- **Âmbar (`||`):** Spotifast pausado pelo navegador ou programa monitorado.
- **Cinza:** monitoramento desativado.

Clique com o botão direito no ícone para:
- **Ativo** — ligar/desligar rapidamente (duplo clique no ícone também alterna).
- **Programas monitorados...** — abre a janela para adicionar/remover programas (ex.: `Resolve`, `CapCut`, `Adobe Premiere Pro`) escolhendo da lista de apps abertos, procurando o `.exe` ou digitando o nome, além de configurar retomada automática e tempo de silêncio (`%APPDATA%\pauto\config.txt`).
- **Iniciar com o Windows** — ativa/desativa a inicialização automática em `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.
- **Ver sessões de mídia** — lista os IDs do SMTC e os programas ativos no Mixer de Áudio (WASAPI) para diagnóstico.
- **Sair** — encerra o app.
