using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using PrintDev.Capture;
using PrintDev.Core.Capture;
using PrintDev.Core.Clipboard;
using PrintDev.Core.Cloud;
using PrintDev.Core.Configuration;
using PrintDev.Core.Infrastructure;
using PrintDev.Core.Paths;
using PrintDev.Core.Runtime;
using PrintDev.Core.Storage;
using PrintDev.Core.Updates;

namespace PrintDev.Settings;

/// <summary>Uma opção de lista suspensa, com o rótulo já em português.</summary>
/// <param name="Value">O valor que vai para as configurações.</param>
/// <param name="Label">O que o usuário lê.</param>
public sealed record Option<T>(T Value, string Label)
{
    /// <inheritdoc/>
    public override string ToString() => Label;
}

/// <summary>
/// A ponte entre o painel de configurações e o arquivo.
/// <para>
/// Cada propriedade lê direto de <see cref="ISettingsService.Current"/> e escreve por
/// <see cref="ISettingsService.Update"/>. Não existe cópia intermediária, e por isso não
/// existe o estado "o painel mostra uma coisa e o arquivo tem outra" — que é o defeito
/// clássico de painel de configurações com botão OK.
/// </para>
/// <para>
/// Também não há botão OK, de propósito: a mudança vale na hora, e a gravação em disco é
/// adiada meio segundo pelo próprio serviço. Arrastar um controle deslizante dispara
/// dezenas de mudanças por segundo e não pode virar dezenas de gravações.
/// </para>
/// </summary>
public sealed class SettingsViewModel : INotifyPropertyChanged
{
    private readonly ISettingsService _settings;
    private readonly IAppPaths _paths;
    private readonly AutoStartService _autoStart;
    private readonly UpdateService _updates;
    private readonly CloudUploader _cloud;
    private readonly CloudLinkStore _links;
    private readonly CaptureSound _sound;

    // A última configuração que a tela já mostra. Serve para reconhecer o aviso de
    // mudança que o próprio painel provocou (e que já foi refletido na tela) e distingui-lo
    // de uma edição do arquivo por fora.
    private volatile AppSettings? _shown;

    // Estado real da inicialização com o Windows, lido do sistema fora da thread de
    // interface. Nulo = ainda não consultado (vale o que as configurações dizem).
    private bool? _runKeyOn;
    private bool? _taskOn;
    private int _refreshing;
    private bool _startupBusy;

    public SettingsViewModel(
        ISettingsService settings,
        IAppPaths paths,
        AutoStartService autoStart,
        UpdateService updates,
        CloudUploader cloud,
        CloudLinkStore links,
        CaptureSound sound)
    {
        _settings = settings;
        _paths = paths;
        _autoStart = autoStart;
        _updates = updates;
        _cloud = cloud;
        _links = links;
        _sound = sound;

        // O serviço verifica sozinho, em segundo plano. Quando ele descobre algo com o
        // painel aberto, a tela precisa acompanhar sem ninguém clicar em nada.
        _updates.Changed += (_, _) => Notify(nameof(UpdateStatus));

        // Editar o settings.json na mao com o painel aberto tem que refletir na tela. Mas
        // so quando a mudanca veio de FORA: o que o proprio painel mudou ja foi notificado
        // propriedade por propriedade, e reavisar tudo a cada tecla digitada ou a cada
        // passo de um controle deslizante refazia a tela inteira.
        _shown = settings.Current;
        _settings.Changed += (_, current) => OnSettingsChanged(current);
    }

    private void OnSettingsChanged(AppSettings current)
    {
        if (current == _shown)
        {
            return;
        }

        _shown = current;
        RefreshAll();
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    // ==================== Geral ====================

    /// <summary>
    /// Le do SISTEMA, e nao das configuracoes: quem manda e o registro do Windows. Se o
    /// usuario desligar a entrada pelo Gerenciador de Tarefas, o painel tem que mostrar
    /// desligado - e nao o que o nosso arquivo achava que era verdade.
    /// </summary>
    public bool StartWithWindows
    {
        get => RunKeyOn || TaskOn;
        set => _ = SetStartWithWindowsAsync(value);
    }

    public bool StartElevated
    {
        get => TaskOn;
        set => _ = SetStartElevatedAsync(value);
    }

    // Estes getters são lidos a CADA mudança de qualquer configuração. Consultar o
    // Agendador é executar o schtasks.exe, síncrono e sem limite de tempo: digitar no
    // campo "Modelo de nome" lançava um processo por tecla na thread de interface. Por
    // isso o estado fica em cache, e só é relido de verdade (fora da interface) ao abrir
    // o painel e depois de cada ação do usuário sobre a inicialização.
    private bool RunKeyOn => _runKeyOn
        ?? (_settings.Current.General.StartWithWindows && !_settings.Current.General.StartElevated);

    private bool TaskOn => _taskOn ?? _settings.Current.General.StartElevated;

    /// <summary>
    /// Lê do sistema (registro e Agendador) o que está valendo de fato, sem travar a
    /// interface, e atualiza os dois interruptores. Se alguém desligar a entrada pelo
    /// Gerenciador de Tarefas, o painel mostra desligado na próxima abertura.
    /// </summary>
    public async Task RefreshStartupAsync()
    {
        // Uma consulta por vez: abrir o painel e clicar logo em seguida não empilha processos.
        if (Interlocked.Exchange(ref _refreshing, 1) == 1)
        {
            return;
        }

        try
        {
            (bool runKey, bool task) = await Task.Run(
                () => (_autoStart.IsRunKeyEnabled, _autoStart.IsElevatedTaskInstalled));

            _runKeyOn = runKey;
            _taskOn = task;

            Notify(nameof(StartWithWindows));
            Notify(nameof(StartElevated));
        }
        finally
        {
            Interlocked.Exchange(ref _refreshing, 0);
        }
    }

    /// <summary>
    /// Liga ou desliga o início com o Windows.
    /// <para>
    /// Com a tarefa elevada instalada, desligar é remover a tarefa — o que pede elevação
    /// e o usuário pode recusar. Por isso as configurações só mudam depois da resposta:
    /// gravar "desligado" antes deixaria o arquivo dizendo uma coisa e o Windows fazendo
    /// outra.
    /// </para>
    /// </summary>
    private async Task SetStartWithWindowsAsync(bool value)
    {
        if (_startupBusy)
        {
            // Já há uma troca em andamento (talvez esperando o UAC): a tela volta ao que tem.
            Notify(nameof(StartWithWindows));
            return;
        }

        _startupBusy = true;

        try
        {
            // Consulta fresca, e fora da interface: é o que decide por qual caminho ir.
            bool elevated = await Task.Run(() => _autoStart.IsElevatedTaskInstalled);

            if (elevated)
            {
                if (await _autoStart.RequestElevatedTaskAsync(install: value))
                {
                    // A tarefa saiu: nenhuma forma de início sobra, e o modo elevado também acaba.
                    Write(
                        s => s with { General = s.General with { StartWithWindows = value, StartElevated = value } },
                        nameof(StartWithWindows));
                }
            }
            else
            {
                _autoStart.SetRunKey(value);
                Write(s => s with { General = s.General with { StartWithWindows = value } }, nameof(StartWithWindows));
            }
        }
        finally
        {
            _startupBusy = false;
        }

        // Recusado ou não, a tela volta a mostrar o que o sistema tem de verdade.
        await RefreshStartupAsync();
    }

    /// <summary>
    /// Alterna entre a entrada comum e a tarefa elevada: sai de uma e entra na outra.
    /// Manter as duas faria o programa ser aberto duas vezes no logon.
    /// <para>
    /// A ordem importa na volta: a entrada comum só é recriada DEPOIS de a tarefa ter
    /// saído de verdade. Recriá-la antes de saber (a elevação é assíncrona e pode ser
    /// recusada) deixava as duas ativas.
    /// </para>
    /// </summary>
    private async Task SetStartElevatedAsync(bool value)
    {
        if (_startupBusy)
        {
            Notify(nameof(StartElevated));
            return;
        }

        _startupBusy = true;

        try
        {
            bool autoStartWasOn = StartWithWindows;

            if (await _autoStart.RequestElevatedTaskAsync(install: value))
            {
                if (value)
                {
                    // O processo elevado já tira a entrada comum; repetir aqui, no processo
                    // do usuário, cobre o caso de a elevação ter sido por outra conta.
                    _autoStart.SetRunKey(false);
                }
                else if (autoStartWasOn)
                {
                    _autoStart.SetRunKey(true);
                }

                Write(
                    s => s with { General = s.General with { StartElevated = value, StartWithWindows = value || autoStartWasOn } },
                    nameof(StartElevated));
            }
        }
        finally
        {
            _startupBusy = false;
        }

        await RefreshStartupAsync();
    }

    public Option<ThemeMode> Theme
    {
        get => Find(Themes, Read(s => s.General.Theme));
        set => Write(s => s with { General = s.General with { Theme = value.Value } });
    }

    public static IReadOnlyList<Option<ThemeMode>> Themes { get; } =
    [
        new(ThemeMode.Sistema, "Acompanhar o Windows"),
        new(ThemeMode.Escuro, "Escuro"),
        new(ThemeMode.Claro, "Claro"),
    ];

    // ==================== Captura ====================

    public Option<CaptureMode> DefaultMode
    {
        get => Find(Modes, Read(s => s.Capture.DefaultMode));
        set => Write(s => s with { Capture = s.Capture with { DefaultMode = value.Value } });
    }

    public static IReadOnlyList<Option<CaptureMode>> Modes { get; } =
    [
        new(CaptureMode.Regiao, "Região"),
        new(CaptureMode.Janela, "Janela"),
        new(CaptureMode.Monitor, "Monitor"),
        new(CaptureMode.TelaInteira, "Tudo"),
    ];

    public double VeilOpacity
    {
        get => Math.Round(Read(s => s.Capture.VeilOpacity) * 100);
        set => Write(s => s with { Capture = s.Capture with { VeilOpacity = value / 100 } });
    }

    public bool ShowMagnifier
    {
        get => Read(s => s.Capture.ShowMagnifier);
        set => Write(s => s with { Capture = s.Capture with { ShowMagnifier = value } });
    }

    public double MagnifierZoom
    {
        get => Read(s => s.Capture.MagnifierZoom);
        set => Write(s => s with { Capture = s.Capture with { MagnifierZoom = (int)value } });
    }

    public bool ShowCrosshair
    {
        get => Read(s => s.Capture.ShowCrosshair);
        set => Write(s => s with { Capture = s.Capture with { ShowCrosshair = value } });
    }

    public bool ShowDimensions
    {
        get => Read(s => s.Capture.ShowDimensions);
        set => Write(s => s with { Capture = s.Capture with { ShowDimensions = value } });
    }

    public bool IncludeCursor
    {
        get => Read(s => s.Capture.IncludeCursor);
        set => Write(s => s with { Capture = s.Capture with { IncludeCursor = value } });
    }

    /// <summary>Quanto a captura com atraso espera, em segundos.</summary>
    public double CaptureDelaySeconds
    {
        get => Math.Round(CaptureDelay.From(Read(s => s.Capture)).TotalSeconds);
        set => Write(s => s with { Capture = s.Capture with { DelayBeforeCaptureMs = (int)Math.Round(value) * 1000 } });
    }

    public bool PlaySound
    {
        get => Read(s => s.Capture.PlaySound);
        set
        {
            Write(s => s with { Capture = s.Capture with { PlaySound = value } });

            // Quem acabou de ligar um som quer ouvi-lo, e nao tirar uma captura para isso.
            if (value)
            {
                _sound.Preview();
            }
        }
    }

    public bool ShowToast
    {
        get => Read(s => s.Capture.ShowToast);
        set => Write(s => s with { Capture = s.Capture with { ShowToast = value } });
    }

    public double ToastSeconds
    {
        get => Read(s => s.Capture.ToastSeconds);
        set => Write(s => s with { Capture = s.Capture with { ToastSeconds = Math.Round(value) } });
    }

    // ==================== Salvamento ====================

    public string Folder
    {
        get => CaptureFolderResolver.ResolveRoot(_settings.Current, _paths);
        set => Write(s => s with { Save = s.Save with { Folder = value } });
    }

    public Option<DateSubfolder> DateSubfolder
    {
        get => Find(DateSubfolders, Read(s => s.Save.DateSubfolder));
        set => Write(s => s with { Save = s.Save with { DateSubfolder = value.Value } });
    }

    public static IReadOnlyList<Option<DateSubfolder>> DateSubfolders { get; } =
    [
        new(Core.Configuration.DateSubfolder.Nenhuma, "Tudo na mesma pasta"),
        new(Core.Configuration.DateSubfolder.Ano, "Uma pasta por ano"),
        new(Core.Configuration.DateSubfolder.AnoMes, "Ano e mês"),
        new(Core.Configuration.DateSubfolder.AnoMesDia, "Ano, mês e dia"),
    ];

    public Option<ImageFormat> Format
    {
        get => Find(Formats, Read(s => s.Save.Format));
        set => Write(s => s with { Save = s.Save with { Format = value.Value } });
    }

    public static IReadOnlyList<Option<ImageFormat>> Formats { get; } =
    [
        new(ImageFormat.Png, "PNG — sem perda"),
        new(ImageFormat.Jpeg, "JPEG — arquivo menor"),
    ];

    /// <summary>A qualidade só faz sentido em JPEG.</summary>
    public bool JpegQualityEnabled => Read(s => s.Save.Format) == ImageFormat.Jpeg;

    public double JpegQuality
    {
        get => Read(s => s.Save.JpegQuality);
        set => Write(s => s with { Save = s.Save with { JpegQuality = (int)value } });
    }

    public string NameTemplate
    {
        get => Read(s => s.Save.NameTemplate);
        set => Write(s => s with { Save = s.Save with { NameTemplate = value } });
    }

    /// <summary>
    /// Como o nome do próximo arquivo vai ficar. É a diferença entre o usuário entender
    /// os marcadores na hora e ter que capturar para descobrir.
    /// </summary>
    public string NamePreview
    {
        get
        {
            AppSettings current = _settings.Current;
            var context = new FileNameContext(
                When: DateTime.Now,
                AppName: "chrome",
                WindowTitle: "Exemplo",
                MonitorName: "DISPLAY1",
                Width: 1280,
                Height: 720,
                Mode: "regiao",
                Counter: 1);

            return FileNameTemplate.Render(current.Save.NameTemplate, context)
                   + ImageWriter.ExtensionOf(current.Save.Format);
        }
    }

    public Option<NameCollision> OnNameCollision
    {
        get => Find(Collisions, Read(s => s.Save.OnNameCollision));
        set => Write(s => s with { Save = s.Save with { OnNameCollision = value.Value } });
    }

    public static IReadOnlyList<Option<NameCollision>> Collisions { get; } =
    [
        new(NameCollision.SufixoNumerico, "Acrescentar _2, _3…"),
        new(NameCollision.Milissegundos, "Acrescentar os milissegundos"),
        new(NameCollision.Sobrescrever, "Sobrescrever"),
    ];

    public bool OpenFolderAfterSave
    {
        get => Read(s => s.Save.OpenFolderAfterSave);
        set => Write(s => s with { Save = s.Save with { OpenFolderAfterSave = value } });
    }

    // ==================== Área de transferência ====================

    public bool CopyAutomatically
    {
        get => Read(s => s.Clipboard.CopyAutomatically);
        set => Write(s => s with { Clipboard = s.Clipboard with { CopyAutomatically = value } });
    }

    public Option<ClipboardContent> ClipboardContent
    {
        get => Find(Contents, Read(s => s.Clipboard.Content));
        set => Write(s => s with { Clipboard = s.Clipboard with { Content = value.Value } });
    }

    public static IReadOnlyList<Option<ClipboardContent>> Contents { get; } =
    [
        new(Core.Configuration.ClipboardContent.ImagemECaminho, "Imagem, e o caminho só em terminal e IDE"),
        new(Core.Configuration.ClipboardContent.ImagemECaminhoParaTodos, "Imagem e caminho para todos (o destino escolhe)"),
        new(Core.Configuration.ClipboardContent.Imagem, "Só a imagem"),
        new(Core.Configuration.ClipboardContent.Caminho, "Só o caminho"),
    ];

    /// <summary>
    /// A lista de programas que recebem o caminho, escrita como se lê: separada por
    /// vírgula. Aceita também ponto e vírgula, quebra de linha e o <c>.exe</c> no fim.
    /// </summary>
    public string TextDestinationsText
    {
        get => string.Join(", ", Read(s => s.Clipboard.TextDestinations));
        set => Write(s => s with { Clipboard = s.Clipboard with { TextDestinations = TextDestination.Parse(value) } });
    }

    /// <summary>Volta a lista de fábrica, para quem apagou demais.</summary>
    public void RestoreTextDestinations()
        => Write(
            s => s with { Clipboard = s.Clipboard with { TextDestinations = TextDestination.Defaults } },
            nameof(TextDestinationsText));

    public Option<PathTextFormat> PathFormat
    {
        get => Find(PathFormats, Read(s => s.Clipboard.PathFormat));
        set => Write(s => s with { Clipboard = s.Clipboard with { PathFormat = value.Value } });
    }

    public static IReadOnlyList<Option<PathTextFormat>> PathFormats { get; } =
    [
        new(PathTextFormat.Windows, "Caminho do Windows"),
        new(PathTextFormat.BarraNormal, "Com barra normal"),
        new(PathTextFormat.Wsl, "Caminho do WSL"),
        new(PathTextFormat.UriFile, "Endereço file://"),
        new(PathTextFormat.Markdown, "Markdown"),
        new(PathTextFormat.Html, "HTML"),
        new(PathTextFormat.SomenteNome, "Só o nome do arquivo"),
    ];

    /// <summary>
    /// O texto EXATO que será colado. Sem isto, escolher entre sete formatos é adivinhar.
    /// </summary>
    public string PathPreview
    {
        get
        {
            AppSettings current = _settings.Current;
            string example = Path.Combine(
                CaptureFolderResolver.ResolveRoot(current, _paths),
                "PrintDev_2026-09-07_143210" + ImageWriter.ExtensionOf(current.Save.Format));

            return PathTextFormatter.Format(example, current.Clipboard);
        }
    }

    public Option<QuoteMode> Quotes
    {
        get => Find(QuoteModes, Read(s => s.Clipboard.Quotes));
        set => Write(s => s with { Clipboard = s.Clipboard with { Quotes = value.Value } });
    }

    public static IReadOnlyList<Option<QuoteMode>> QuoteModes { get; } =
    [
        new(QuoteMode.QuandoTiverEspaco, "Só quando houver espaço"),
        new(QuoteMode.Nunca, "Nunca"),
        new(QuoteMode.Sempre, "Sempre"),
    ];

    public string WslRoot
    {
        get => Read(s => s.Clipboard.WslRoot);
        set => Write(s => s with { Clipboard = s.Clipboard with { WslRoot = value } });
    }

    public bool IncludeFileDrop
    {
        get => Read(s => s.Clipboard.IncludeFileDrop);
        set => Write(s => s with { Clipboard = s.Clipboard with { IncludeFileDrop = value } });
    }

    public bool IncludeHtml
    {
        get => Read(s => s.Clipboard.IncludeHtml);
        set => Write(s => s with { Clipboard = s.Clipboard with { IncludeHtml = value } });
    }

    // ==================== Atalhos ====================

    public string HotkeyCapture
    {
        get => Read(s => s.Hotkeys.Capture);
        set => Write(s => s with { Hotkeys = s.Hotkeys with { Capture = value } });
    }

    public string HotkeyFullScreen
    {
        get => Read(s => s.Hotkeys.FullScreen);
        set => Write(s => s with { Hotkeys = s.Hotkeys with { FullScreen = value } });
    }

    public string HotkeyActiveWindow
    {
        get => Read(s => s.Hotkeys.ActiveWindow);
        set => Write(s => s with { Hotkeys = s.Hotkeys with { ActiveWindow = value } });
    }

    public string HotkeyRepeatLastRegion
    {
        get => Read(s => s.Hotkeys.RepeatLastRegion);
        set => Write(s => s with { Hotkeys = s.Hotkeys with { RepeatLastRegion = value } });
    }

    public string HotkeyPasteAsPath
    {
        get => Read(s => s.Hotkeys.PasteAsPath);
        set => Write(s => s with { Hotkeys = s.Hotkeys with { PasteAsPath = value } });
    }

    public string HotkeyPasteAsImage
    {
        get => Read(s => s.Hotkeys.PasteAsImage);
        set => Write(s => s with { Hotkeys = s.Hotkeys with { PasteAsImage = value } });
    }

    public string HotkeyColorPicker
    {
        get => Read(s => s.Hotkeys.ColorPicker);
        set => Write(s => s with { Hotkeys = s.Hotkeys with { ColorPicker = value } });
    }

    public string HotkeyOcr
    {
        get => Read(s => s.Hotkeys.Ocr);
        set => Write(s => s with { Hotkeys = s.Hotkeys with { Ocr = value } });
    }

    public string HotkeyUndoLastCapture
    {
        get => Read(s => s.Hotkeys.UndoLastCapture);
        set => Write(s => s with { Hotkeys = s.Hotkeys with { UndoLastCapture = value } });
    }

    public string HotkeyDelayedCapture
    {
        get => Read(s => s.Hotkeys.DelayedCapture);
        set => Write(s => s with { Hotkeys = s.Hotkeys with { DelayedCapture = value } });
    }

    public string HotkeySendToCloud
    {
        get => Read(s => s.Hotkeys.SendToCloud);
        set => Write(s => s with { Hotkeys = s.Hotkeys with { SendToCloud = value } });
    }

    // ==================== Histórico e limpeza ====================

    public double HistoryCount
    {
        get => Read(s => s.History.Count);
        set => Write(s => s with { History = s.History with { Count = (int)value } });
    }

    public bool HistoryInTray
    {
        get => Read(s => s.History.ShowInTray);
        set => Write(s => s with { History = s.History with { ShowInTray = value } });
    }

    public bool CleanupEnabled
    {
        get => Read(s => s.Cleanup.Enabled);
        set => Write(s => s with { Cleanup = s.Cleanup with { Enabled = value } });
    }

    public double CleanupKeepDays
    {
        get => Read(s => s.Cleanup.KeepDays);
        set => Write(s => s with { Cleanup = s.Cleanup with { KeepDays = (int)value } });
    }

    public bool CleanupToRecycleBin
    {
        get => Read(s => s.Cleanup.MoveToRecycleBin);
        set => Write(s => s with { Cleanup = s.Cleanup with { MoveToRecycleBin = value } });
    }

    public bool CleanupOnlyOurFiles
    {
        get => Read(s => s.Cleanup.OnlyPrintDevFiles);
        set => Write(s => s with { Cleanup = s.Cleanup with { OnlyPrintDevFiles = value } });
    }

    // ==================== Avançado ====================

    public Option<string> LogLevel
    {
        get => Find(LogLevels, Read(s => s.Advanced.LogLevel));
        set => Write(s => s with { Advanced = s.Advanced with { LogLevel = value.Value } });
    }

    public static IReadOnlyList<Option<string>> LogLevels { get; } =
    [
        new("Information", "Normal"),
        new("Debug", "Detalhado"),
        new("Verbose", "Tudo"),
        new("Warning", "Só avisos"),
        new("Error", "Só erros"),
    ];

    public Option<CompetitorPolicy> CompetitorPolicy
    {
        get => Find(CompetitorPolicies, Read(s => s.Advanced.OnCompetitorDetected));
        set => Write(s => s with { Advanced = s.Advanced with { OnCompetitorDetected = value.Value } });
    }

    public static IReadOnlyList<Option<CompetitorPolicy>> CompetitorPolicies { get; } =
    [
        new(Core.Configuration.CompetitorPolicy.Perguntar, "Avisar quem está com a tecla"),
        new(Core.Configuration.CompetitorPolicy.AssumirAutomaticamente, "Encerrar o outro e assumir"),
        new(Core.Configuration.CompetitorPolicy.SomenteAvisar, "Só registrar no log"),
    ];

    public bool GuardHotkey
    {
        get => Read(s => s.Advanced.GuardHotkey);
        set => Write(s => s with { Advanced = s.Advanced with { GuardHotkey = value } });
    }

    // ==================== Nuvem ====================

    /// <summary>
    /// Se a compilação tem chave de envio. Sem ela o botão existe mas nunca
    /// funcionaria — e mostrar controle que não faz nada é pior que escondê-lo.
    /// </summary>
    public bool CloudConfigured => _cloud.EstaConfigurado;

    public bool CloudEnabled
    {
        get => Read(s => s.Cloud.Enabled);
        set => Write(s => s with { Cloud = s.Cloud with { Enabled = value } });
    }

    public string CloudEndpoint
    {
        get => Read(s => s.Cloud.Endpoint);
        set => Write(s => s with { Cloud = s.Cloud with { Endpoint = value } });
    }

    public bool CloudWarnBeforeSending
    {
        get => Read(s => s.Cloud.WarnBeforeSending);
        set => Write(s => s with { Cloud = s.Cloud with { WarnBeforeSending = value } });
    }

    public bool CloudCopyLinkAfterSending
    {
        get => Read(s => s.Cloud.CopyLinkAfterSending);
        set => Write(s => s with { Cloud = s.Cloud with { CopyLinkAfterSending = value } });
    }

    /// <summary>
    /// O estado do envio em uma frase: ou quantos links estão no ar, ou o motivo de
    /// o botão não funcionar nesta compilação.
    /// </summary>
    public string CloudLinksSummary
    {
        get
        {
            // Sem chave, contar links seria dizer "nenhum" e deixar a pessoa achar que
            // é só clicar. O motivo verdadeiro é outro, e precisa aparecer.
            if (!CloudConfigured)
            {
                return "Esta compilação não tem chave de envio embutida, então o botão não vai funcionar. "
                       + "Aponte o programa para um destino seu no campo abaixo.";
            }

            int quantos = _links.Items.Count;

            return quantos switch
            {
                0 => "Nenhum link ativo no momento.",
                1 => "1 link ativo. Ele expira sozinho em até 48 horas.",
                _ => $"{quantos} links ativos. Eles expiram sozinhos em até 48 horas.",
            };
        }
    }

    // ==================== Atualizações ====================

    public IReadOnlyList<Option<UpdateAction>> UpdateBehaviors { get; } =
    [
        new(UpdateAction.InstalarAoSair, "Baixar e instalar quando eu sair"),
        new(UpdateAction.SomenteAvisar, "Só avisar que existe versão nova"),
        new(UpdateAction.InstalarAutomaticamente, "Instalar assim que der"),
        new(UpdateAction.Desligado, "Não procurar atualizações"),
    ];

    public Option<UpdateAction> UpdateBehavior
    {
        get => Find(UpdateBehaviors, Read(s => s.Updates.Action));
        set => Write(s => s with { Updates = s.Updates with { Action = value.Value } });
    }

    public int UpdateIntervalHours
    {
        get => Read(s => s.Updates.IntervalHours);
        set => Write(s => s with { Updates = s.Updates with { IntervalHours = Math.Clamp(value, 1, 168) } });
    }

    public bool IncludePrereleases
    {
        get => Read(s => s.Updates.IncludePrereleases);
        set => Write(s => s with { Updates = s.Updates with { IncludePrereleases = value } });
    }

    /// <summary>Frase do último resultado, já pronta para a tela.</summary>
    public string UpdateStatus => _updates.Last.Message;

    /// <summary>
    /// Procura agora, ignorando o intervalo e o validador de cache: quem clicou quer
    /// uma resposta, não a resposta guardada de doze horas atrás.
    /// </summary>
    public async Task CheckForUpdatesAsync()
    {
        Notify(nameof(UpdateStatus));
        await _updates.CheckAsync(forcado: true).ConfigureAwait(true);
        Notify(nameof(UpdateStatus));
    }

    // ==================== Sobre ====================

    /// <summary>Pasta onde o arquivo de configurações vive.</summary>
    public string SettingsFolder => _paths.SettingsDirectory;

    /// <summary>Pasta dos logs.</summary>
    public string LogsFolder => _paths.LogsDirectory;

    /// <summary>Versão do programa.</summary>
    public string Version =>
        System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";

    /// <summary>Volta tudo ao padrão de fábrica.</summary>
    public void RestoreDefaults()
    {
        Commit(_ => new AppSettings());
        RefreshAll();
    }

    private T Read<T>(Func<AppSettings, T> read) => read(_settings.Current);

    private void Write(Func<AppSettings, AppSettings> change, [CallerMemberName] string? property = null)
    {
        Commit(change);
        Notify(property);

        // As previas e as dependencias entre campos (a qualidade do JPEG so vale em
        // JPEG) sao recalculadas a cada mudanca. E barato e evita a classe de defeito em
        // que a previa mostra o formato anterior.
        Notify(nameof(NamePreview));
        Notify(nameof(PathPreview));
        Notify(nameof(JpegQualityEnabled));
    }

    /// <summary>
    /// Muda pelo serviço e anota o resultado como "já mostrado". A anotação acontece
    /// DENTRO da função de mudança, que o serviço executa antes de avisar: quando o aviso
    /// chega, o painel já sabe que foi ele.
    /// </summary>
    private void Commit(Func<AppSettings, AppSettings> change)
    {
        _settings.Update(current =>
        {
            AppSettings next = change(current);
            _shown = next;
            return next;
        });
    }

    private static Option<T> Find<T>(IReadOnlyList<Option<T>> options, T value)
        => options.FirstOrDefault(o => EqualityComparer<T>.Default.Equals(o.Value, value)) ?? options[0];

    private void Notify([CallerMemberName] string? property = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));

    /// <summary>Reavisa tudo. Usado quando o arquivo muda por fora.</summary>
    private void RefreshAll() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
}
