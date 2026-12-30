# ✨ RRZC BAR — Barra Inteligente de Produtividade para Windows 11

[![License: MIT](https://img.shields.io/badge/License-MIT-a855f7.svg)](LICENSE)
[![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/)
[![WinUI 3](https://img.shields.io/badge/UI-WinUI%203%20%2F%20Fluent%202-0078D4.svg)](https://learn.microsoft.com/windows/apps/winui/winui3/)
[![Win2D](https://img.shields.io/badge/GPU-Win2D%20Neon%20Engine-ec4899.svg)](https://github.com/microsoft/Win2D)

**RRZC BAR** é uma barra de menu flutuante e inteligente em **C# / WinUI 3 (.NET 8)** projetada para gerenciar tarefas do dia a dia no Windows 11 com visual moderno estilo **Velvet Pill / Liquid Glass**, bordas néon aceleradas por GPU (Win2D), robô companheiro vivo ao minimizar, leitura de ecrã com voz natural, comandos de voz, IA integrada e muito mais.

---

## 🚀 Principais Recursos

### 🎨 Visual, Bordas Neon (Win2D GPU) & Animações
- **Temas prontos**: Velvet Pill (Ametista), Midnight Violet, Liquid Glass, Dark Frosted, Minimalist, Cyberpunk Neon e Light Acrylic.
- **Motor de Bordas GPU**: Pílula Glass Cristalina, Destaque Inferior Luminoso, Contorno Duplo, Cometa Orbital, Onda Dupla, Chroma Flow RGB, Audio-Reactive e **Spotlight Magnético** seguindo o cursor.
- **Layout 100% modular e reordenável**: reorganize módulos, espaçamentos, estilos de ícones, posicionamento multi-monitor (Topo, Base, Laterais ou Flutuante Livre) e animações gerais do menu.

### 🎛️ Central de Ações Configurável & Gaveta de Apps
- **Central de Ações extensível**: 23 ações nativas do Windows (Wi-Fi, Bluetooth, Modo Avião, Hotspot, Privacidade de Câmera/Localização, Modo Escuro, Economia de Energia, CoreAudio Volume/Microfone, Mini Player de Mídia) + **adição de ícones personalizados** (`.exe`, `.lnk`, pastas ou URLs).
- **Gaveta retrátil inline (`‹` ↔ `›`)** na barra e **Gaveta completa de aplicativos (`⊞`)** com busca em todos os apps instalados do Windows.

### 🔊 Leitura de Ecrã (OCR) com Voz Natural & Seleção Inteligente
- **Ler Ecrã Inteiro** em voz natural (vozes neurais/OneCore do Windows).
- **Selecionar área do ecrã (OCR)** com menu instantâneo sobre a seleção:
  - **🔊 Ler**: extrai o texto da região e lê com voz natural.
  - **🔍 Pesquisar**: pesquisa automaticamente o texto selecionado.
  - **✨ Adivinhar / Analisar com IA**: analisa, explica, traduz ou resolve o conteúdo selecionado usando IA.
  - **📋 Copiar**: copia o texto extraído direto para a área de transferência.

### 🎙️ Comandos de Voz & Assistente de IA Conversacional
- **Fale com a IA por voz** e ouça a resposta em voz natural (suporte a **OpenAI**, **Google Gemini**, **Anthropic Claude**, **Ollama** e endpoints compatíveis, com chaves protegidas via Windows DPAPI).
- **Abrir e fechar programas por voz**: diga *"Abrir Calculadora"*, *"Abrir Spotify"*, *"Fechar Bloco de Notas"*, *"Ler tela"*, *"Selecionar para pesquisar"*, *"Timer 5 minutos"*, entre outros.

### ⏱️ Timer, Cronômetro, Pomodoro, Alarmes & 📋 Área de Transferência
- **Timer completo** com roletas roláveis (`horas | min | seg`), presets rápidos, Cronômetro com voltas, Pomodoro e Alarmes — com **animação da contagem diretamente no Robô Vivo**.
- **Histórico da Área de Transferência** com captura automática de textos, links e arquivos + ações rápidas (*Fixar*, *Abrir*, *Pesquisar*, *Enviar à IA*).

### 🤖 Robô Vivo (Modo Minimizado) & 🎵 Player Global de Mídia
- Ao minimizar a barra, surge um **Robô Vivo interativo** que segue o mouse com olhos e cabeça em 2.5D, possui 6 rostos, 6 pacotes de sons sintetizados, reage a cliques/arquivos/cópias e **dança no ritmo da música** do sistema (WASAPI + SMTC).
- **Player Global de Mídia**: controla Spotify, YouTube, Edge, Chrome, VLC e qualquer app do Windows diretamente pela barra.

---

## ⌨️ Atalhos Globais Padrão (100% Personalizáveis)

| Atalho | Ação |
| --- | --- |
| `Alt + Space` | Pesquisa Rápida (Apps, Arquivos, Músicas, Vídeos, Imagens, Docs) |
| `Ctrl + Alt + I` | Assistente de IA |
| `Alt + G` | Gaveta de Aplicativos |
| `Ctrl + Alt + C` | Central de Ações |
| `Ctrl + Alt + V` | Área de Transferência (Histórico) |
| `Ctrl + Alt + T` | Timer / Cronômetro / Pomodoro |
| `Ctrl + Alt + R` | Selecionar no Ecrã (Ler / Pesquisar / Adivinhar) |
| `Ctrl + Alt + L` | Ler Ecrã Inteiro com Voz Natural |
| `Ctrl + Alt + F` | Comandos de Voz (Falar com IA / Abrir & Fechar Apps) |
| `Ctrl + Alt + M` | Minimizar / Restaurar Robô Vivo |
| `Ctrl + Alt + P` | Reproduzir / Pausar Mídia Global |
| `Ctrl + Alt + S` | Configurações da RRZC BAR |

---

## 🛠️ Requisitos & Como Compilar

- **Windows 10 (19041+) ou Windows 11 (x64)**
- **.NET 8 SDK** (`net8.0-windows10.0.19041.0`)
- **Windows App SDK 1.7 Runtime**

```powershell
# Restaurar e compilar em Release x64
dotnet build AuraBar.WinUI.csproj -c Release -p:Platform=x64

# Gerar os instaladores (RRZC-BAR-Setup.exe e RRZC-BAR-InnoSetup.exe)
powershell -ExecutionPolicy Bypass -File "Installer\build-installer.ps1"
```

---

## 👨‍💻 Desenvolvedor & Contato

- **Desenvolvedor:** Rafael Rodrigo
- **WhatsApp:** `958861894`
- **E-mail:** [rafaeldev906@gmail.com](mailto:rafaeldev906@gmail.com)
- **Repositório GitHub:** [Rodrigo40/Ferramentas](https://github.com/Rodrigo40/Ferramentas)

---

## 📄 Licença

Este projeto está licenciado sob a **Licença MIT** — veja o arquivo [LICENSE](LICENSE) para mais detalhes.
