using System.Text.Json;
using System.Text.Json.Serialization;
using PrintDev.Core.Clipboard;

namespace PrintDev.Core.Configuration;

/// <summary>
/// Todas as configurações do Print Dev.
/// <para>
/// O código é em inglês, mas as chaves do JSON são em português: o arquivo é feito
/// para ser editado à mão pelo dono da máquina, e ninguém deveria precisar traduzir
/// nada para mexer nas próprias preferências.
/// </para>
/// <para>
/// Todas as seções são <c>record</c> imutáveis. Trocar uma configuração produz um
/// objeto novo, o que elimina a classe de defeito em que metade do programa já leu o
/// valor antigo e a outra metade já leu o novo.
/// </para>
/// </summary>
public sealed record AppSettings
{
    /// <summary>Versão de esquema que este código sabe escrever.</summary>
    public const int CurrentSchemaVersion = 1;

    [JsonPropertyName("versaoDoSchema")]
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    [JsonPropertyName("geral")]
    public GeneralSettings General { get; init; } = new();

    [JsonPropertyName("captura")]
    public CaptureSettings Capture { get; init; } = new();

    [JsonPropertyName("salvamento")]
    public SaveSettings Save { get; init; } = new();

    [JsonPropertyName("areaDeTransferencia")]
    public ClipboardSettings Clipboard { get; init; } = new();

    [JsonPropertyName("atalhos")]
    public HotkeySettings Hotkeys { get; init; } = new();

    [JsonPropertyName("anotacao")]
    public AnnotationSettings Annotation { get; init; } = new();

    [JsonPropertyName("historico")]
    public HistorySettings History { get; init; } = new();

    [JsonPropertyName("limpeza")]
    public CleanupSettings Cleanup { get; init; } = new();

    [JsonPropertyName("cor")]
    public ColorSettings Color { get; init; } = new();

    [JsonPropertyName("atualizacao")]
    public UpdateSettings Updates { get; init; } = new();

    [JsonPropertyName("nuvem")]
    public CloudSettings Cloud { get; init; } = new();

    [JsonPropertyName("avancado")]
    public AdvancedSettings Advanced { get; init; } = new();

    /// <summary>
    /// Chaves que este código não conhece, preservadas na regravação.
    /// Sem isso, abrir um arquivo escrito por uma versão mais nova apagaria as
    /// configurações dela em silêncio.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extras { get; init; }
}

/// <summary>Comportamento geral do programa.</summary>
public sealed record GeneralSettings
{
    [JsonPropertyName("iniciarComOWindows")]
    public bool StartWithWindows { get; init; }

    /// <summary>
    /// Iniciar elevado, via Agendador de Tarefas. É o que faz o atalho global
    /// funcionar mesmo com uma janela de administrador em primeiro plano.
    /// </summary>
    [JsonPropertyName("iniciarElevado")]
    public bool StartElevated { get; init; }

    [JsonPropertyName("tema")]
    public ThemeMode Theme { get; init; } = ThemeMode.Sistema;

    [JsonPropertyName("mostrarBoasVindas")]
    public bool ShowWelcome { get; init; } = true;
}

/// <summary>Como a captura se comporta.</summary>
public sealed record CaptureSettings
{
    [JsonPropertyName("modoPadraoDoSeletor")]
    public CaptureMode DefaultMode { get; init; } = CaptureMode.Regiao;

    [JsonPropertyName("opacidadeDoEscurecimento")]
    public double VeilOpacity { get; init; } = 0.55;

    [JsonPropertyName("mostrarLupa")]
    public bool ShowMagnifier { get; init; } = true;

    [JsonPropertyName("zoomDaLupa")]
    public int MagnifierZoom { get; init; } = 10;

    [JsonPropertyName("mostrarLinhasGuia")]
    public bool ShowCrosshair { get; init; } = true;

    [JsonPropertyName("mostrarDimensoes")]
    public bool ShowDimensions { get; init; } = true;

    [JsonPropertyName("incluirCursor")]
    public bool IncludeCursor { get; init; }

    /// <summary>
    /// Quanto a captura com atraso espera. Não vale para o PrtSc comum, que é sempre na
    /// hora. Ler por <see cref="Capture.CaptureDelay.From"/>, que trata o zero.
    /// </summary>
    [JsonPropertyName("atrasoAntesDeCapturarMs")]
    public int DelayBeforeCaptureMs { get; init; } = 3000;

    /// <summary>Um som curto de obturador quando a imagem é capturada.</summary>
    [JsonPropertyName("somDeCaptura")]
    public bool PlaySound { get; init; }

    [JsonPropertyName("mostrarAviso")]
    public bool ShowToast { get; init; } = true;

    [JsonPropertyName("segundosDoAviso")]
    public double ToastSeconds { get; init; } = 4;

    /// <summary>
    /// "Repetir a última região" continua valendo depois de fechar o programa. Desligado, a
    /// região só dura até ele fechar.
    /// </summary>
    [JsonPropertyName("lembrarUltimaRegiao")]
    public bool RememberLastRegion { get; init; } = true;
}

/// <summary>Onde e como o arquivo é gravado.</summary>
public sealed record SaveSettings
{
    /// <summary>
    /// Pasta de destino. Vazio significa a pasta padrão em Imagens, resolvida em
    /// tempo de execução — gravar o caminho absoluto aqui quebraria o arquivo de
    /// configuração ao ser copiado para outra máquina ou outro usuário.
    /// </summary>
    [JsonPropertyName("pasta")]
    public string Folder { get; init; } = string.Empty;

    [JsonPropertyName("subpastaPorData")]
    public DateSubfolder DateSubfolder { get; init; } = DateSubfolder.Nenhuma;

    [JsonPropertyName("formato")]
    public ImageFormat Format { get; init; } = ImageFormat.Png;

    [JsonPropertyName("qualidadeJpeg")]
    public int JpegQuality { get; init; } = 92;

    [JsonPropertyName("modeloDeNome")]
    public string NameTemplate { get; init; } = "PrintDev_{ano}-{mes}-{dia}_{hora}{min}{seg}";

    [JsonPropertyName("aoColidirNome")]
    public NameCollision OnNameCollision { get; init; } = NameCollision.SufixoNumerico;

    [JsonPropertyName("acaoAposCapturar")]
    public PostCaptureAction PostCaptureAction { get; init; } = PostCaptureAction.CopiarEFechar;

    [JsonPropertyName("abrirPastaAposSalvar")]
    public bool OpenFolderAfterSave { get; init; }
}

/// <summary>O coração do produto: o que vai para a área de transferência.</summary>
public sealed record ClipboardSettings
{
    [JsonPropertyName("copiarAutomaticamente")]
    public bool CopyAutomatically { get; init; } = true;

    [JsonPropertyName("conteudo")]
    public ClipboardContent Content { get; init; } = ClipboardContent.ImagemECaminho;

    /// <summary>
    /// Programas que recebem o caminho quando a captura tem imagem e caminho. Nome do
    /// processo, sem <c>.exe</c>. Todo o resto recebe a imagem.
    /// </summary>
    [JsonPropertyName("programasQueRecebemCaminho")]
    public NameList TextDestinations { get; init; } = TextDestination.Defaults;

    [JsonPropertyName("formatoDoCaminho")]
    public PathTextFormat PathFormat { get; init; } = PathTextFormat.Windows;

    [JsonPropertyName("aspas")]
    public QuoteMode Quotes { get; init; } = QuoteMode.QuandoTiverEspaco;

    /// <summary>Raiz do WSL. Barra-mnt-barra no WSL; apenas a barra no Git Bash.</summary>
    [JsonPropertyName("raizWsl")]
    public string WslRoot { get; init; } = "/mnt/";

    /// <summary>
    /// Publicar também o formato de arquivo (CF_HDROP). Desligado por padrão: o
    /// Chromium já expõe a imagem da área de transferência como arquivo sozinho,
    /// então o ganho é pequeno, enquanto o custo é o Outlook anexar em vez de
    /// embutir a imagem no corpo do e-mail.
    /// </summary>
    [JsonPropertyName("incluirArquivo")]
    public bool IncludeFileDrop { get; init; }

    /// <summary>
    /// Publicar o formato HTML. Desligado: em campo de texto rico o Chromium
    /// prefere o HTML à imagem, e uma marcação apontando para o protocolo de
    /// arquivo local resulta em imagem quebrada na tela.
    /// </summary>
    [JsonPropertyName("incluirHtml")]
    public bool IncludeHtml { get; init; }

    [JsonPropertyName("modeloMarkdown")]
    public string MarkdownTemplate { get; init; } = "![{nome}]({caminho})";

    [JsonPropertyName("modeloHtml")]
    public string HtmlTemplate { get; init; } = "<img src={aspa}{caminho}{aspa} alt={aspa}{nome}{aspa}>";
}

/// <summary>Atalhos globais, no formato aceito pelo interpretador de atalho.</summary>
public sealed record HotkeySettings
{
    [JsonPropertyName("capturar")]
    public string Capture { get; init; } = "PrtSc";

    [JsonPropertyName("telaInteira")]
    public string FullScreen { get; init; } = "Ctrl+PrtSc";

    [JsonPropertyName("janelaAtiva")]
    public string ActiveWindow { get; init; } = "Shift+PrtSc";

    [JsonPropertyName("repetirUltimaRegiao")]
    public string RepeatLastRegion { get; init; } = "Ctrl+Shift+PrtSc";

    [JsonPropertyName("colarComoCaminho")]
    public string PasteAsPath { get; init; } = "Ctrl+Shift+V";

    [JsonPropertyName("colarComoImagem")]
    public string PasteAsImage { get; init; } = "Ctrl+Alt+V";

    [JsonPropertyName("contaGotas")]
    public string ColorPicker { get; init; } = "Ctrl+Alt+P";

    [JsonPropertyName("reconhecerTexto")]
    public string Ocr { get; init; } = "Ctrl+Alt+T";

    /// <summary>
    /// Ctrl+Alt+Z, e não Ctrl+Z nem Ctrl+Shift+Z: os dois são desfazer e refazer dentro
    /// de praticamente todo programa, e tomá-los globalmente quebraria o desfazer alheio
    /// da máquina inteira para resolver um problema nosso.
    /// </summary>
    [JsonPropertyName("desfazerUltimaCaptura")]
    public string UndoLastCapture { get; init; } = "Ctrl+Alt+Z";

    /// <summary>Envia a captura mais recente para a nuvem e copia o link.</summary>
    [JsonPropertyName("enviarParaNuvem")]
    public string SendToCloud { get; init; } = "Ctrl+Alt+U";

    /// <summary>
    /// Conta na tela e só então captura. Não é Alt+PrtSc, que seria mais curto: aquele é do
    /// Windows, e copia a janela ativa em qualquer computador.
    /// </summary>
    [JsonPropertyName("capturarComAtraso")]
    public string DelayedCapture { get; init; } = "Ctrl+Alt+PrtSc";
}

/// <summary>Ferramentas de anotação.</summary>
public sealed record AnnotationSettings
{
    [JsonPropertyName("cor")]
    public string Color { get; init; } = "#FF3B30";

    [JsonPropertyName("espessura")]
    public double Thickness { get; init; } = 3;

    [JsonPropertyName("tamanhoDaFonte")]
    public double FontSize { get; init; } = 18;

    [JsonPropertyName("estiloDeOcultacao")]
    public RedactionStyle RedactionStyle { get; init; } = RedactionStyle.Pixelar;

    [JsonPropertyName("intensidadeDaOcultacao")]
    public int RedactionStrength { get; init; } = 12;

    [JsonPropertyName("salvarComoNovoArquivo")]
    public bool SaveAsNewFile { get; init; }
}

/// <summary>Histórico das capturas recentes.</summary>
public sealed record HistorySettings
{
    [JsonPropertyName("quantidade")]
    public int Count { get; init; } = 20;

    [JsonPropertyName("mostrarNaBandeja")]
    public bool ShowInTray { get; init; } = true;

    [JsonPropertyName("tamanhoDaMiniatura")]
    public int ThumbnailSize { get; init; } = 160;
}

/// <summary>Limpeza automática de capturas antigas.</summary>
public sealed record CleanupSettings
{
    /// <summary>Desligada por padrão. Apagar arquivo do usuário exige pedido dele.</summary>
    [JsonPropertyName("ativa")]
    public bool Enabled { get; init; }

    [JsonPropertyName("manterDias")]
    public int KeepDays { get; init; } = 30;

    [JsonPropertyName("tamanhoMaximoMb")]
    public int MaxSizeMb { get; init; } = 2048;

    /// <summary>Manda para a Lixeira em vez de apagar de vez.</summary>
    [JsonPropertyName("moverParaLixeira")]
    public bool MoveToRecycleBin { get; init; } = true;

    /// <summary>
    /// Trava de segurança: só remove arquivo cujo nome casa com o modelo do Print
    /// Dev. Se o usuário apontar a pasta de capturas para uma pasta que já tem
    /// coisa dele, nada que não seja nosso pode ser tocado.
    /// </summary>
    [JsonPropertyName("somenteArquivosDoPrintDev")]
    public bool OnlyPrintDevFiles { get; init; } = true;
}

/// <summary>Conta-gotas de cor.</summary>
public sealed record ColorSettings
{
    [JsonPropertyName("formatoPadrao")]
    public ColorFormat Format { get; init; } = ColorFormat.Hex;

    [JsonPropertyName("hexEmMaiusculas")]
    public bool UppercaseHex { get; init; }
}

/// <summary>Ajustes que a maioria nunca toca.</summary>
public sealed record AdvancedSettings
{
    /// <summary>Verbose, Debug, Information, Warning ou Error.</summary>
    [JsonPropertyName("nivelDeLog")]
    public string LogLevel { get; init; } = "Information";

    [JsonPropertyName("diasDeLog")]
    public int LogRetentionDays { get; init; } = 7;

    [JsonPropertyName("aoDetectarConcorrente")]
    public CompetitorPolicy OnCompetitorDetected { get; init; } = CompetitorPolicy.Perguntar;

    /// <summary>
    /// Vigia o atalho e tenta reassumir a tecla se um concorrente tomá-la depois
    /// que o Print Dev já estava rodando.
    /// </summary>
    [JsonPropertyName("vigiarAtalho")]
    public bool GuardHotkey { get; init; } = true;
}

/// <summary>
/// Atualização automática.
/// <para>
/// O padrão instala <b>ao sair</b>: é a única política que mantém o programa em dia
/// sem nunca interromper o que a pessoa está fazendo. Um capturador de tela vive em
/// segundo plano justamente para estar pronto no instante em que a tecla é apertada;
/// reiniciar sozinho no meio do dia contraria a razão de ele existir.
/// </para>
/// </summary>
public sealed record UpdateSettings
{
    [JsonPropertyName("acao")]
    public UpdateAction Action { get; init; } = UpdateAction.InstalarAoSair;

    /// <summary>
    /// De quanto em quanto tempo perguntar ao GitHub. Doze horas cobre "saiu versão
    /// nova hoje" sem transformar o programa em cliente de sondagem.
    /// </summary>
    [JsonPropertyName("intervaloDeHoras")]
    public int IntervalHours { get; init; } = 12;

    /// <summary>Também oferecer versões marcadas como pré-lançamento no GitHub.</summary>
    [JsonPropertyName("incluirPreLancamentos")]
    public bool IncludePrereleases { get; init; }

    /// <summary>
    /// Repositório consultado, no formato <c>dono/nome</c>. Configurável para quem
    /// mantém um fork — o que a licença permite, desde que o crédito fique.
    /// </summary>
    [JsonPropertyName("repositorio")]
    public string Repository { get; init; } = "marreiradigital/print-dev";
}

/// <summary>
/// Envio temporário da captura para a nuvem, para colar o link num chat.
/// <para>
/// Nada é enviado sozinho, em nenhuma configuração: o envio é sempre um clique
/// explícito. Uma captura costuma ser exatamente a tela onde estava o segredo, e
/// um programa que a mandasse para fora por conta própria seria indefensável.
/// </para>
/// </summary>
public sealed record CloudSettings
{
    /// <summary>Se o botão de enviar aparece. Desligar não apaga nada já enviado.</summary>
    [JsonPropertyName("ativo")]
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// Serviço de destino. O padrão é o serviço público mantido pelo autor; trocar
    /// aqui aponta o programa para um destino próprio, com a mesma interface
    /// (<c>POST /novo</c>, <c>GET /&lt;id&gt;</c>, <c>DELETE /&lt;id&gt;</c>).
    /// </summary>
    [JsonPropertyName("endereco")]
    public string Endpoint { get; init; } = "https://printdev.marreira.dev/i";

    /// <summary>
    /// Chave do serviço. Vazio usa a que veio embutida na compilação — o caso de
    /// quem só instalou o programa e não quer configurar nada.
    /// </summary>
    [JsonPropertyName("chave")]
    public string? Key { get; init; }

    /// <summary>
    /// Explicar, antes do primeiro envio, que a imagem sai da máquina. Vira
    /// <see langword="false"/> quando a pessoa marca "não perguntar de novo".
    /// </summary>
    [JsonPropertyName("avisarAntesDeEnviar")]
    public bool WarnBeforeSending { get; init; } = true;

    /// <summary>Pôr o link na área de transferência assim que o envio terminar.</summary>
    [JsonPropertyName("copiarLinkAoEnviar")]
    public bool CopyLinkAfterSending { get; init; } = true;
}
