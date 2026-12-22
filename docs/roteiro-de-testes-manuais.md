# Roteiro de testes manuais

O que a suíte automatizada **não** consegue provar: registro de atalho global, geometria
entre monitores, e — o mais importante — o que cada programa faz ao receber um `Ctrl+V`.

Marque a cada release. Um item que falha aqui vale mais que dez testes verdes.

---

## 1. A matriz de colagem

**É o teste mais importante do projeto.** Capture uma região e dê `Ctrl+V` em cada alvo.

### Devem colar a IMAGEM

| Alvo | Observação |
|---|---|
| WhatsApp Web (Chrome) | Abre a prévia de envio |
| Discord (aplicativo) | |
| Slack (aplicativo) | |
| Microsoft Word | Imagem embutida no texto |
| Corpo de e-mail no Outlook | ⚠️ Se virar **anexo**, o formato de arquivo está ligado |
| Paint | |
| Photoshop / GIMP / Paint.NET | ⚠️ **Sem fundo preto** — é a prova de que o canal alfa está certo |
| Figma / Excalidraw (Chrome) | |
| Google Docs (Chrome) | |
| PowerPoint | |

### Devem colar o CAMINHO

| Alvo | Observação |
|---|---|
| Windows Terminal (PowerShell) | Com aspas, se houver espaço no caminho |
| `cmd.exe` | |
| Bloco de Notas | |
| VS Code, arquivo `.ts` | |
| Prompt do Claude Code no terminal | |

### Não recebem o caminho (fora da lista de programas)

O caminho só é entregue a quem está em `areaDeTransferencia.programasQueRecebemCaminho`. O log
registra cada decisão: `Caminho entregue a <processo>` ou `Caminho não entregue a <processo>`.

| Alvo | Esperado |
|---|---|
| `<textarea>` e `<input>` no navegador | A imagem, se a página aceitar; senão, nada |
| Barra de endereço do Explorador | Nada — `Ctrl+Shift+V` cola o caminho |
| Histórico do `Win+V` | **A miniatura**, nunca o caminho |
| Colar num terminal e, em seguida, no WhatsApp Web | Caminho no terminal, **imagem** no WhatsApp |

### O aviso

- [ ] O **X** fecha em qualquer estado: normal, perguntando do envio, enviando, com falha.
- [ ] Clicar em **Copiar caminho** com o cursor num terminal e colar em seguida, sem clicar
      no terminal: o caminho sai, porque o aviso não tomou o foco.
- [ ] Mouse por cima: a barra de tempo enche e para. Tirar o mouse: a contagem recomeça.
- [ ] Três capturas seguidas: os avisos se empilham sem se sobrepor. Fechar o de baixo: os
      outros descem deslizando.
- [ ] Capturas em monitores diferentes: cada aviso no monitor da própria captura.
- [ ] Com o painel aberto na página **Nuvem**, desligar o botão de enviar: ele some do próximo
      aviso e da barra do seletor (`Shift` ao soltar), e a tecla `N` deixa de enviar.

### Arrastar a miniatura do aviso

- [ ] Para uma pasta do Explorador: o arquivo é copiado para lá.
- [ ] Para o campo de anexo de um issue do GitHub e para o WhatsApp Web: a imagem sobe.
- [ ] O aviso não some no meio do arrasto, mesmo demorando mais que o tempo dele.
- [ ] Clique simples, sem arrastar, continua abrindo a imagem.

### Casos de fronteira

- [ ] Explorador, dentro de uma pasta, com `incluirArquivo` **ligado**: cola o arquivo.
- [ ] O mesmo com `incluirArquivo` **desligado**: não cola nada. *(Provar os dois.)*
- [ ] `Win+V` mostra a **miniatura** da captura, e colar do histórico entrega a imagem.
- [ ] Colar num Bloco de Notas aberto **como administrador**.
- [ ] `Ctrl+Shift+V` num editor de imagem: cola o **caminho**, não a imagem.
- [ ] `Ctrl+Alt+V` num editor de texto: cola a **imagem**, se ele aceitar.

### Prova objetiva

Um inspetor de área de transferência (NirSoft *InsideClipboard*) mostra **quais formatos**
estão presentes e **em que ordem** — vale mais que os vinte testes de aplicativo acima.

A ordem esperada é: `PNG`, `CF_DIBV5`, `CF_DIB`, `CF_UNICODETEXT`. Os formatos
`CF_BITMAP`, `CF_TEXT`, `CF_OEMTEXT` e `CF_LOCALE` aparecem **depois**: são sintetizados
pelo próprio Windows.

---

## 2. Captura e geometria

- [ ] Arrastar do monitor 1 para o 2, cruzando a fronteira: recorte contínuo e do tamanho
      certo.
- [ ] Arrastar passando por uma **área morta** do desktop virtual (existe quando os
      monitores têm alturas diferentes): a moldura não é desenhada no vazio.
- [ ] Repetir os dois depois de mudar a escala de um monitor para 150% **com o programa
      aberto** — prova que o PerMonitorV2 funciona sem reiniciar.
- [ ] Modo Janela: destacar janela maximizada, janela de aplicativo da Store, e uma com
      sombra. **Sem borda escura** no recorte.
- [ ] Desconectar e reconectar um monitor com o programa aberto.
- [ ] Capturar com um vídeo protegido na tela: sai preto, e o aviso de tela preta aparece
      no log. *(É limitação da plataforma, não defeito.)*
- [ ] 200 capturas seguidas: a contagem de identificadores GDI no Gerenciador de Tarefas
      fica **estável**.

---

- [ ] `Ctrl+Shift+PrtSc` repete a última região, também depois de reiniciar o programa. Sem
      região nenhuma, ou depois de desligar o monitor em que ela estava, abre o seletor.

---

## 3. Atalhos

- [ ] `PrtSc` abre o seletor.
- [ ] **Configurações → Captura**: escurecimento em 0% e em 90%, linhas-guia e dimensões
      desligadas. Cada um muda o seletor na abertura seguinte.
- [ ] Com **Incluir o cursor do mouse** ligado: o ponteiro sai no recorte, na tela inteira e
      na janela ativa, na posição certa também no segundo monitor. Em `Ctrl+Alt+T` ele não
      aparece no texto reconhecido.
- [ ] A barra de modos some enquanto se arrasta e volta ao soltar com `Shift`.
- [ ] `Ctrl+Alt+PrtSc` e, durante a contagem, abrir um menu em outro programa: o menu sai na
      imagem, a contagem não, e `Esc` fecha o seletor.
- [ ] Durante a contagem: a mesma combinação cancela, o X também, e `PrtSc` abre o seletor na
      hora. Continuar digitando em outro programa: nenhuma tecla se perde.
- [ ] **Configurações → Captura → Som de captura**: toca ao ligar, e em cada captura. Não toca
      ao salvar no editor nem no conta-gotas.
- [ ] Com outro capturador rodando (Lightshot, ShareX, Greenshot): o log **nomeia** o
      programa em vez de dizer só que falhou.
- [ ] Fechar o concorrente sem reiniciar o Print Dev: em até 30 segundos o atalho é
      reavido.
- [ ] `PrtSc` com o Gerenciador de Tarefas em primeiro plano: **não funciona** no modo
      normal, **funciona** no modo elevado.
- [ ] Trocar um atalho no `settings.json` com o programa aberto: vale na hora.
- [ ] Configurar `Win+Shift+S`: recusado com o motivo escrito.

---

## 4. Interface

- [ ] Menu da bandeja segue o tema, claro e escuro, e já abre com o conteúdo certo: não muda
      de tamanho depois de aberto.
- [ ] **Capturar** e **Capturar com atraso** pelo menu da bandeja: o menu não aparece na
      imagem.
- [ ] **Capturas recentes**: o nome do arquivo aparece inteiro, com o `_`.
- [ ] Trocar o tema do Windows com o painel aberto e `tema: sistema`: o painel acompanha.
- [ ] Tema claro: percorrer as dez seções procurando texto sem contraste.
- [ ] Percorrer as dez seções: o cartão tem a mesma largura em todas.
- [ ] **Avançado → Restaurar padrões**: o primeiro clique só pergunta, e a pergunta some em
      cinco segundos. Clique duplo não restaura.
- [ ] Com **Efeitos de animação** desligados no Windows (abrir o programa depois de
      desligar): a troca de seção é imediata, e o aviso e os interruptores não deslizam.
- [ ] Escolher um item numa lista suspensa e girar a roda com o mouse em cima dela: o valor
      não muda, também em **Geral**, que cabe inteira.
- [ ] Maximizar o painel: **não cobre a barra de tarefas** e não sangra para fora da tela.
- [ ] Redimensionar pelas bordas e pelos cantos.
- [ ] Navegar o painel inteiro **só pelo teclado**: o anel de foco aparece sempre, e cada
      `Tab` para num controle.
- [ ] Clicar com o mouse em botão, interruptor, lista e controle deslizante: o anel **não**
      aparece.
- [ ] Nada colado: `rg 'Margin="[0-9]' src/PrintDev.App/Settings src/PrintDev.App/Overlay`
      volta vazio.

---

## 5. Anotação e ocultação

- [ ] Cada uma das nove ferramentas. Trocar de uma para outra não muda a imagem de tamanho
      nem de lugar.
- [ ] A espessura marcada ao abrir é a que sai no desenho.
- [ ] Com alguma marca na imagem, `Esc`, o X e `Alt+F4` só fecham na segunda vez. Com um
      texto ainda no campo, também: ele vira marca em vez de sumir.
- [ ] Maximizar o editor: **não cobre a barra de tarefas**.
- [ ] `Ctrl+Z` e `Ctrl+Y` em sequência.
- [ ] **Esconder um trecho de texto e conferir no arquivo salvo** que os pixels foram
      substituídos — abrir a imagem e ampliar. É a promessa que a barra faz.
- [ ] Os três estilos: pixelar, tarja e desfocar.

---

### Captura fixada

- [ ] **Fixar** na barra do seletor: a janela abre exatamente sobre a área recortada, sem
      faixa dos lados, com recorte pequeno, médio e grande.
- [ ] O X aparece com o mouse em cima e fecha. Num recorte minúsculo ele não aparece.

---

## 6. Desfazer uma captura

**O botão "Desfazer" já derrubou o programa uma vez** — corrupção de memória num P/Invoke,
que o .NET não deixa capturar e não deixa rastro no log. Marque com atenção.

- [ ] Clicar em **Desfazer** no aviso: o arquivo vai para a **Lixeira** e o programa
      continua vivo.
- [ ] `Ctrl+Alt+Z` sem o aviso na tela: desfaz a última captura do mesmo jeito.
- [ ] Depois de desfazer, colar num terminal: **não pode sair o caminho** do arquivo que
      foi para a Lixeira.
- [ ] Copiar um texto qualquer *depois* da captura e só então desfazer: **o texto copiado
      tem de sobreviver**. Desfazer só limpa a área de transferência se o conteúdo ainda
      for nosso.
- [ ] Desfazer com o arquivo aberto em outro programa: o aviso **fica na tela** com o
      motivo escrito, em vez de sumir fingindo sucesso, e o X o fecha.
- [ ] `Ctrl+Alt+Z` sem nenhuma captura na sessão: nada acontece, e o log diz por quê.
- [ ] Desfazer uma captura que **não chegou ao disco** (pasta sem permissão de escrita):
      sai do histórico e limpa a área de transferência mesmo assim.
- [ ] Ligar a limpeza automática com `moverParaLixeira` e rodar de verdade: os arquivos
      vão para a Lixeira e **o programa continua vivo** — ela usa o mesmo caminho de
      código do "Desfazer".

## 7. Peso

- [ ] Gerenciador de Tarefas com o programa parado na bandeja: **por volta de 20 MB**.
- [ ] Capturar a tela inteira e esperar o aviso sumir: a memória sobe durante o trabalho e
      **volta a cair** quando o último aviso sai.
- [ ] 50 capturas seguidas: a memória não cresce sem parar, e a contagem de identificadores
      fica estável.

## 8. Ciclo de vida

- [ ] Ícone aparece na bandeja *(o Windows 11 esconde ícones novos no estouro)*.
- [ ] **Clique simples no ícone da bandeja: abre o painel** — e ele vem para a frente,
      não atrás da janela que estava em uso.
- [ ] Abrir o programa de novo: abre as configurações em vez de uma segunda instância.
- [ ] Duplo clique no atalho da Área de Trabalho **com o programa já aberto**: o painel
      vem para a frente. *(Se só piscar na barra de tarefas, o Windows recusou o primeiro
      plano — é o caso que a cessão de direito na instância secundária resolve.)*
- [ ] Ligar "Iniciar com o Windows", reiniciar, e conferir que ele sobe.
- [ ] Ligar o modo elevado: pede elevação **uma vez** e depois sobe sem prompt de UAC.
- [ ] Reiniciar o Explorador (`taskkill /f /im explorer.exe` e abrir de novo): o ícone da
      bandeja **volta**.
- [ ] Editar o `settings.json` à mão com o programa aberto: recarrega.
- [ ] Corromper o `settings.json` de propósito: o programa sobe com os padrões e guarda o
      arquivo antigo.

---

## 9. Limpeza automática

- [ ] Com a limpeza **desligada**, apertar "Simular limpeza": lista vazia.
- [ ] Pôr um arquivo que **não** é do Print Dev na pasta de capturas, ligar a limpeza com
      um prazo curto e simular: **o arquivo alheio não pode aparecer na lista.**
- [ ] Rodar a limpeza de verdade e conferir que os arquivos foram para a **Lixeira**.
