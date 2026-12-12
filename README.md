# AutoTermo TI — Fila de Atendimento e Impressão Automática de Termos

Sistema em **C# (.NET 10)** + **React (Vite + TypeScript)** empacotado em **Docker** para automatizar o atendimento da TI (admissão, devolução e manutenção de notebooks) com fila em tempo real, geração dos termos oficiais em `.docx` / `.pdf` e envio automático para impressora.

## Fluxo do Sistema

1. **Celular do colaborador (`/` via QR Code):**
   - Seleciona o motivo da vinda:
     - **Admissão de Notebook:** entra na fila e gera automaticamente o **Termo de Responsabilidade**.
     - **Devolução de Notebook:** entra na fila e gera automaticamente o **Termo de Devolução**.
     - **Manutenção / Suporte:** entra na fila apenas com os dados básicos (sem imprimir termo antecipado). No atendimento, o TI decide se conclui sem termo ou se gera **Devolução**, **Responsabilidade** ou **Ambos** (ex.: troca de máquina).
   - Preenche nome, cargo, projeto e (opcionalmente) os dados do notebook.
   - Recebe uma **senha sequencial do dia (`#01`, `#02`...)** e acompanha a posição na fila em tempo real pelo celular.

2. **Painel do TI (`/ti`) e Tela de Chamada (`/tv`):**
   - Fila atualizada em tempo real via SignalR.
   - Botão **Chamar próximo**, edição/complemento de Série, Patrimônio e troca de equipamento.
   - Geração de termos com 1 clique mantendo 100% do layout original dos modelos da Infotec (`backend/AutoTermo.Api/Templates/`).
   - Fila de impressão com histórico, visualização em PDF/DOCX e botão de reimpressão.
   - Modal com **QR Code** pronto para impressão usando o IP da rede local do notebook.

---

## Como rodar com Docker no notebook

Na pasta raiz do projeto, execute:

```bash
docker compose up -d --build
```

No Windows, para o QR Code acompanhar automaticamente o IP atual da rede, execute `print-agent\Iniciar-Atualizacao-QR.bat` e mantenha a janela aberta. O endereço é atualizado automaticamente quando o notebook troca de rede. Se o agente de impressão Windows (`Iniciar-Agente-Impressao.bat`) já estiver rodando, não é necessário iniciar o atualizador separadamente.

Depois de subir:
- **Painel do TI:** `http://localhost:8080/ti`
- **Tela de chamada (TV/Monitor):** `http://localhost:8080/tv`
- **Formulário do colaborador (celular):** `http://<IP-DO-NOTEBOOK>:8080/`

> **Persistência:** o banco SQLite (`autotermo.db`) e todos os `.docx`/`.pdf` gerados ficam salvos na pasta `./data`.

### Acesso dos celulares no Wi-Fi da empresa (Windows)
Se o Docker estiver rodando em um notebook Windows, libere a porta `8080` no Firewall do Windows (uma única vez, como Administrador):

```powershell
New-NetFirewallRule -DisplayName "AutoTermo TI 8080" -Direction Inbound -Protocol TCP -LocalPort 8080 -Action Allow
```

Abra `http://localhost:8080/ti` e clique em **QR Code** para exibir ou imprimir o cartaz com o endereço de rede. O QR busca o endereço atual ao abrir e o atualiza enquanto a janela estiver aberta.

---

## Impressão Automática

No painel `/ti` → **Configurações**, você pode escolher o modo de impressão:

### 1. Notebook Windows com Docker Desktop (`windows-agent` — padrão)
Como o container Linux não acessa diretamente impressoras locais do spooler do Windows, o projeto inclui um agente leve em PowerShell:

1. Deixe o sistema rodando com `docker compose up -d --build`.
2. Execute `print-agent\Iniciar-Agente-Impressao.bat` no notebook. Esse agente também atualiza o IP usado no QR Code.
   - *Dica:* para impressão 100% silenciosa sem abrir janelas no Windows, coloque o `SumatraPDF.exe` portátil dentro da pasta `print-agent\` (ou instale SumatraPDF / Adobe Reader).

### 2. Impressora de rede / Linux (`cups`)
1. Em `/ti` → **Configurações**, altere o modo para **CUPS dentro do Docker** e informe o nome da impressora configurada no CUPS (se necessário).

### 3. Somente manual (`manual`)
Desativa o envio automático e permite abrir/imprimir o PDF pelo navegador quando quiser.
