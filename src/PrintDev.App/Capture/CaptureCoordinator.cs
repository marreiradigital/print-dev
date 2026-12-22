using System.IO;
using PrintDev.Annotation;
using PrintDev.Core.Annotation;
using PrintDev.Core.Capture;
using PrintDev.Core.Clipboard;
using PrintDev.Core.Configuration;
using PrintDev.Core.History;
using PrintDev.Core.Hotkeys;
using PrintDev.Core.Ocr;
using PrintDev.Core.Picker;
using PrintDev.Pin;
using PrintDev.Core.Runtime;
using PrintDev.Notifications;
using PrintDev.Overlay;
using PrintDev.Core.Screens;
using PrintDev.Core.Storage;
using Serilog;

namespace PrintDev.Capture;

/// <summary>
/// Recebe a ação de um atalho e a leva até uma captura gravada e publicada.
/// <para>
/// É o ponto onde as peças se encontram: descobrir o que capturar, congelar os pixels,
/// gravar o arquivo e publicar na área de transferência — nessa ordem, que não é
/// negociável.
/// </para>
/// </summary>
public sealed class CaptureCoordinator
{
    private readonly CapturePipeline _pipeline;
    private readonly OverlayCoordinator _overlay;
    private readonly ClipboardWriter _clipboard;
    private readonly CaptureHistory _history;
    private readonly WindowsOcrService _ocr;
    private readonly ToastHost _toasts;
    private readonly HotkeyMessageWindow _messageWindow;
    private readonly ISettingsService _settings;
    private readonly CaptureUndoService _undo;
    private readonly CaptureCountdown _countdown;
    private readonly CaptureSound _sound;
    private readonly LastRegionStore _regions;
    private readonly ILogger _log;

    private LastCapture? _last;
    private RememberedRegion? _lastRegion;

    /// <summary>
    /// O que se guarda da captura mais recente, para os atalhos de colagem forçada e de
    /// envio.
    /// <para>
    /// Os pixels só ficam quando o arquivo NÃO chegou ao disco. Com o arquivo salvo, a
    /// imagem volta dele no instante em que a pessoa pede — guardá-la aqui seria segurar
    /// uma tela cheia em memória por horas por causa de um atalho que talvez nunca venha.
    /// </para>
    /// </summary>
    private sealed record LastCapture(string? Path, CapturedImage? Unsaved, PixelRect Bounds);

    public CaptureCoordinator(
        CapturePipeline pipeline,
        OverlayCoordinator overlay,
        ClipboardWriter clipboard,
        CaptureHistory history,
        WindowsOcrService ocr,
        ToastHost toasts,
        HotkeyMessageWindow messageWindow,
        ISettingsService settings,
        CaptureUndoService undo,
        CaptureCountdown countdown,
        CaptureSound sound,
        LastRegionStore regions,
        ILogger log)
    {
        _pipeline = pipeline;
        _overlay = overlay;
        _clipboard = clipboard;
        _history = history;
        _ocr = ocr;
        _toasts = toasts;
        _messageWindow = messageWindow;
        _settings = settings;
        _undo = undo;
        _countdown = countdown;
        _sound = sound;
        _regions = regions;
        _log = log.ForContext<CaptureCoordinator>();

        if (settings.Current.Capture.RememberLastRegion)
        {
            _lastRegion = regions.Read();
        }

        // Desfeita de onde for - aviso, atalho ou bandeja -, a captura deixa de ser a
        // "ultima": os atalhos de colagem forcada republicariam um arquivo na Lixeira.
        _undo.Undone += (_, item) =>
        {
            if (_last is { } last && string.Equals(last.Path, item.Path, StringComparison.OrdinalIgnoreCase))
            {
                _last = null;
            }
        };
    }

    /// <summary>Executa a ação pedida por um atalho.</summary>
    public CaptureResult? Execute(HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.PasteAsPath:
                RepublishAndPaste(ClipboardContent.Caminho);
                return null;

            case HotkeyAction.PasteAsImage:
                RepublishAndPaste(ClipboardContent.Imagem);
                return null;

            // Desfazer não captura nada, então sai antes de congelar a tela.
            case HotkeyAction.UndoLastCapture:
                UndoLast();
                return null;

            // Enviar também não captura: age sobre o que já existe.
            case HotkeyAction.SendToCloud:
                SendLastToCloud();
                return null;
        }

        // Com o seletor ou o conta-gotas na tela, outro atalho de captura fotografaria a
        // tela escurecida pelo proprio seletor (tela cheia, janela ativa, repetir regiao)
        // ou abriria um segundo seletor. Quem abriu primeiro decide.
        if (_overlay.IsOpen)
        {
            _log.Debug("Seletor aberto; atalho {Acao} ignorado.", action);
            return null;
        }

        if (action == HotkeyAction.DelayedCapture)
        {
            // A mesma combinacao que comecou a contagem desiste dela.
            if (_countdown.IsRunning)
            {
                _countdown.Cancel();
            }
            else
            {
                CaptureAfter(CaptureDelay.From(_settings.Current.Capture));
            }

            return null;
        }

        // Outro atalho de captura no meio da contagem quer dizer "agora".
        _countdown.Clear();

        // A janela em primeiro plano precisa ser lida ANTES de qualquer coisa nossa
        // aparecer na tela, senao o nome que vai para o arquivo e o do proprio Print Dev.
        ActiveWindowInfo active = ActiveWindowInfo.Current();

        if (action == HotkeyAction.Capture)
        {
            // O seletor e assincrono por natureza: ele fica na tela ate o usuario
            // escolher. Nada pode bloquear a thread de interface enquanto isso.
            _ = SelectRegionAsync(active);
            return null;
        }

        return action switch
        {
            HotkeyAction.FullScreen => CaptureCurrentMonitor(active, "monitor"),
            HotkeyAction.ActiveWindow => CaptureActiveWindow(active),
            HotkeyAction.RepeatLastRegion => RepeatLastRegion(active),
            HotkeyAction.ColorPicker => StartColorPicker(),
            HotkeyAction.Ocr => StartOcr(),
            _ => NotYet(action),
        };
    }

    /// <summary>
    /// Conta na tela e abre o seletor no fim.
    /// <para>
    /// É como se captura um menu aberto ou uma dica: o que some quando se aperta uma tecla.
    /// A contagem dá tempo de abri-lo de novo, e a tela é congelada com ele lá.
    /// </para>
    /// </summary>
    /// <param name="delay">Quanto esperar. Zero abre o seletor na hora.</param>
    public void CaptureAfter(TimeSpan delay)
    {
        if (delay <= TimeSpan.Zero)
        {
            Execute(HotkeyAction.Capture);
            return;
        }

        if (!_overlay.IsOpen)
        {
            _countdown.Start(delay, () => Execute(HotkeyAction.Capture));
        }
    }

    /// <summary>
    /// Manda a captura mais recente para a nuvem.
    /// <para>
    /// O aviso da captura vive poucos segundos. Sem este atalho, quem o perdeu
    /// precisaria recapturar a mesma tela só para poder enviar.
    /// </para>
    /// </summary>
    private void SendLastToCloud()
    {
        // O aviso nasce onde a captura aconteceu; sem essa informação, no monitor
        // onde o cursor está -- que é para onde a pessoa olha ao apertar o atalho.
        (int x, int y) = VirtualDesktop.CursorPosition();
        PixelRect perto = _last?.Bounds ?? new PixelRect(x, y, 1, 1);

        _toasts.SendToCloud(_history.Latest, perto);
    }

    /// <summary>
    /// Desfaz a captura mais recente pelo atalho global.
    /// <para>
    /// É a saída para capturar por engano: o aviso na tela não rouba o foco — e não deve
    /// —, então nenhuma tecla chega até ele. Sem este atalho, arrepender-se só tinha
    /// conserto pelo mouse, dentro dos poucos segundos em que o aviso fica visível.
    /// </para>
    /// </summary>
    private void UndoLast()
    {
        UndoOutcome resultado = _undo.UndoLast();

        if (!resultado.Success)
        {
            _log.Warning("Desfazer pelo atalho não deu certo: {Motivo}", resultado.Message);
            return;
        }

        // A captura em si sai de _last pelo evento Undone. A regiao tambem: quem desfez
        // pelo atalho errou o recorte, e repeti-lo seria repetir o erro.
        RememberRegion(PixelRect.Empty);
    }

    private void RememberRegion(PixelRect area)
    {
        RememberedRegion? region = area.IsEmpty ? null : RememberedRegion.Of(area, VirtualDesktop.Enumerate());
        _lastRegion = region;

        // Fora da thread de interface: e um arquivo minusculo, mas a captura nao espera nem
        // por ele.
        if (_settings.Current.Capture.RememberLastRegion)
        {
            Task.Run(() => _regions.Write(region));
        }
    }

    /// <summary>
    /// Abre o seletor de área e grava o que o usuário escolher.
    /// </summary>
    private async Task SelectRegionAsync(ActiveWindowInfo active)
    {
        try
        {
            OverlayResult? chosen = await _overlay.ShowAsync(_settings.Current).ConfigureAwait(true);

            if (chosen is null)
            {
                return;
            }

            // O recorte sai da imagem CONGELADA, e nao de uma nova captura: e o que
            // garante que o usuario receba exatamente o que viu selecionado, mesmo que a
            // tela tenha mudado enquanto ele mirava.
            RememberRegion(chosen.Region);
            _sound.Play();
            CapturedImage cropped = chosen.Frozen.Crop(chosen.Region);

            switch (chosen.Action)
            {
                case OverlayAction.Copiar:
                    Deliver(cropped, ModeName(chosen.Mode), active, publish: true);
                    return;

                case OverlayAction.Anotar:
                    Annotate(cropped, active);
                    return;

                case OverlayAction.Fixar:
                    // Fixar e para olhar enquanto se trabalha: nao grava nem mexe na area
                    // de transferencia. Quem quiser o arquivo usa Copiar.
                    new PinnedWindow(cropped, cropped.Bounds).Show();
                    _log.Debug("Recorte fixado na tela");
                    return;

                case OverlayAction.Texto:
                    await CopyTextFromAsync(cropped).ConfigureAwait(true);
                    return;

                case OverlayAction.Nuvem:
                    // Grava e copia como qualquer captura, e o aviso que acabou de nascer
                    // e o que mostra o envio e o link.
                    Deliver(cropped, ModeName(chosen.Mode), active);
                    _toasts.SendToCloud(_history.Latest, cropped.Bounds);
                    return;
            }

            if (_settings.Current.Save.PostCaptureAction == PostCaptureAction.Anotar)
            {
                // O editor JA grava e publica ao terminar; entregar antes salvaria duas
                // vezes e deixaria um arquivo sem as marcas no meio do caminho.
                Annotate(cropped, active);
                return;
            }

            Deliver(cropped, ModeName(chosen.Mode), active);
        }
        catch (Exception exception)
        {
            _log.Error(exception, "Falha no seletor de área");
        }
    }

    private static string ModeName(CaptureMode mode) => mode switch
    {
        CaptureMode.Janela => "janela",
        CaptureMode.Monitor => "monitor",
        CaptureMode.TelaInteira => "telaInteira",
        _ => "regiao",
    };

    /// <summary>
    /// Repete o último recorte, na mesma posição.
    /// <para>
    /// Serve para acompanhar algo que muda dentro da mesma área — um erro no terminal,
    /// uma compilação, um contador. Sem isso, cada repetição obriga a mirar o retângulo
    /// de novo, e ele nunca sai igual.
    /// </para>
    /// <para>
    /// Sem o que repetir, abre o seletor: a área escolhida nele já serve para a próxima.
    /// Acontece na primeira vez, e quando o monitor em que a área estava saiu do lugar —
    /// tirar o notebook da base basta. Capturar as mesmas coordenadas pegaria outra tela.
    /// </para>
    /// </summary>
    private CaptureResult? RepeatLastRegion(ActiveWindowInfo active)
    {
        if (_lastRegion is { } last && last.StillFits(VirtualDesktop.Enumerate()))
        {
            return Guarded(() => GdiScreenCapture.CaptureRect(last.Area, IncludeCursor), "repetida", active);
        }

        _log.Information(
            "Sem região para repetir ({Motivo}); abrindo o seletor",
            _lastRegion is null ? "nenhuma ainda" : "os monitores mudaram");
        _ = SelectRegionAsync(active);
        return null;
    }

    /// <summary>Abre o conta-gotas e copia a cor escolhida.</summary>
    private CaptureResult? StartColorPicker()
    {
        _ = PickColorAsync();
        return null;
    }

    private async Task PickColorAsync()
    {
        try
        {
            System.Windows.Media.Color? picked =
                await _overlay.PickColorAsync(_settings.Current).ConfigureAwait(true);

            if (picked is not { } color)
            {
                return;
            }

            string text = ColorFormatter.Format(color.R, color.G, color.B, _settings.Current.Color);

            _clipboard.Write(
                _messageWindow.Handle,
                new ClipboardPayload(Image: null, Text: text));

            _log.Information("Cor copiada: {Cor}", text);
        }
        catch (Exception exception)
        {
            _log.Error(exception, "Falha no conta-gotas");
        }
    }

    /// <summary>
    /// Recorta uma área e copia o texto reconhecido nela.
    /// <para>
    /// O caso de uso é copiar a mensagem de erro que está numa imagem — print de log,
    /// captura de terminal de outra máquina, foto de tela mandada por alguém — para
    /// colar num prompt ou numa busca. Redigitar um rastreamento de pilha à mão é
    /// exatamente o trabalho que este atalho apaga.
    /// </para>
    /// </summary>
    private CaptureResult? StartOcr()
    {
        _ = RecognizeTextAsync();
        return null;
    }

    private async Task RecognizeTextAsync()
    {
        try
        {
            // Sem barra de acoes: o destino ja foi escolhido pelo atalho de texto.
            OverlayResult? chosen = await _overlay.ShowAsync(_settings.Current, allowActions: false).ConfigureAwait(true);

            if (chosen is null)
            {
                return;
            }

            _sound.Play();
            await CopyTextFromAsync(chosen.Frozen.Crop(chosen.Region)).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _log.Error(exception, "Falha ao reconhecer texto");
        }
    }

    /// <summary>
    /// Reconhece o texto de um recorte e copia. Serve ao atalho de texto e ao botão Texto
    /// da barra do modo de ajuste.
    /// </summary>
    private async Task CopyTextFromAsync(CapturedImage cropped)
    {
        try
        {
            OcrResult result = await _ocr.RecognizeAsync(cropped).ConfigureAwait(true);

            if (!result.HasText)
            {
                // Sem texto reconhecido, a captura NAO e descartada: o usuario ainda quer
                // a imagem que acabou de recortar. Perder o trabalho dele porque o
                // reconhecimento nao achou nada seria o pior desfecho possivel.
                _log.Information("Nenhum texto reconhecido; entregando a imagem. {Erro}", result.Error);
                Deliver(cropped, "ocr", ActiveWindowInfo.Unknown);
                return;
            }

            _clipboard.Write(_messageWindow.Handle, new ClipboardPayload(Image: null, Text: result.Text));
            _log.Information("Texto copiado da captura ({Caracteres} caracteres)", result.Text.Length);
        }
        catch (Exception exception)
        {
            _log.Error(exception, "Falha ao reconhecer texto");
        }
    }

    /// <summary>Fixa uma captura de disco na tela, sempre por cima.</summary>
    public void PinFile(string path)
    {
        CapturedImage? image = CapturedImage.FromFile(path);

        if (image is null)
        {
            _log.Warning("Não consegui abrir {Arquivo} para fixar", path);
            return;
        }

        new PinnedWindow(image).Show();
        _log.Debug("Captura fixada na tela");
    }

    /// <summary>Captura todos os monitores num quadro só.</summary>
    public CaptureResult? CaptureEverything()
    {
        ActiveWindowInfo active = ActiveWindowInfo.Current();
        IReadOnlyList<MonitorInfo> monitors = VirtualDesktop.Enumerate();

        return Guarded(() => GdiScreenCapture.CaptureAllMonitors(monitors, IncludeCursor), "telaInteira", active);
    }

    private CaptureResult? CaptureCurrentMonitor(ActiveWindowInfo active, string mode)
    {
        IReadOnlyList<MonitorInfo> monitors = VirtualDesktop.Enumerate();
        MonitorInfo? monitor = VirtualDesktop.MonitorUnderCursor(monitors);

        if (monitor is null)
        {
            _log.Warning("Nenhum monitor encontrado sob o cursor.");
            return null;
        }

        return Guarded(() => GdiScreenCapture.CaptureRect(monitor.Bounds, IncludeCursor), mode, active);
    }

    private CaptureResult? CaptureActiveWindow(ActiveWindowInfo active)
    {
        if (active.Bounds.IsEmpty)
        {
            _log.Warning("Não consegui descobrir o retângulo da janela em primeiro plano.");
            return null;
        }

        // A janela pode estar parcialmente fora da tela: capturar so o que existe.
        PixelRect visible = active.Bounds.Intersect(VirtualDesktop.BoundingBox());
        if (visible.IsEmpty)
        {
            _log.Warning("A janela em primeiro plano está fora da área visível.");
            return null;
        }

        return Guarded(() => GdiScreenCapture.CaptureRect(visible, IncludeCursor), "janela", active);
    }

    /// <summary>Se o ponteiro do mouse entra na imagem.</summary>
    private bool IncludeCursor => _settings.Current.Capture.IncludeCursor;

    private CaptureResult? Guarded(Func<CapturedImage> capture, string mode, ActiveWindowInfo active)
    {
        try
        {
            CapturedImage image = capture();
            _sound.Play();
            return Deliver(image, mode, active);
        }
        catch (Exception exception)
        {
            // Falha de captura nunca pode derrubar o programa: o usuario aperta a tecla
            // de novo e a vida segue. O motivo fica no log.
            _log.Error(exception, "Falha ao capturar ({Modo})", mode);
            return null;
        }
    }

    /// <summary>
    /// Grava a captura e a publica na área de transferência. Todo caminho de captura
    /// termina aqui, para o comportamento ser o mesmo venha de onde vier.
    /// </summary>
    /// <param name="near">
    /// Onde a captura está na tela, para o aviso. Nulo usa os limites da própria imagem,
    /// que só valem quando ela veio da tela — a imagem relida de um arquivo começa em 0,0.
    /// </param>
    /// <param name="publish">
    /// Forçar (ou não) a cópia. Nulo segue a cópia automática das configurações; um
    /// "Copiar" clicado de propósito passa verdadeiro.
    /// </param>
    private CaptureResult Deliver(CapturedImage image, string mode, ActiveWindowInfo active, PixelRect? near = null, bool? publish = null)
        => Finish(_pipeline.Save(image, mode, active), publish: publish ?? _settings.Current.Clipboard.CopyAutomatically, near);

    /// <summary>
    /// O que vem depois de a captura estar no disco: área de transferência, histórico,
    /// aviso. Separado da gravação para o "Salvar" do editor, que grava sem copiar.
    /// </summary>
    private CaptureResult Finish(CaptureResult result, bool publish, PixelRect? near = null)
    {
        CapturedImage image = result.Image;
        PixelRect where = near ?? image.Bounds;
        _last = new LastCapture(result.SavedPath, result.Saved ? null : image, where);

        ClipboardPayload? payload = publish
            ? ClipboardPayload.ForCapture(image, result.SavedPath, result.Png, _settings.Current.Clipboard, _settings.Current.Clipboard.Content)
            : null;

        bool copied = payload is null || Publish(payload);

        _history.Add(image, result.SavedPath);

        CaptureHistoryItem? item = _history.Latest;
        if (item is not null)
        {
            _toasts.Show(item, where, copied);
        }

        if (!copied)
        {
            // Sem isto, o proximo Ctrl+V colaria a captura anterior. O aviso ja diz que
            // nao foi copiada e mostra o desfecho da nova tentativa.
            _clipboard.RetrySoon(_messageWindow.Handle, payload!, ok =>
            {
                if (ok)
                {
                    LogPublished(payload!);
                }

                if (item is not null)
                {
                    _toasts.ShowCopyRetried(item, ok);
                }
            });
        }

        if (result.SavedPath is not null && _settings.Current.Save.OpenFolderAfterSave)
        {
            ShellOpen.Folder(Path.GetDirectoryName(result.SavedPath)!);
        }

        return result;
    }

    /// <summary>
    /// Abre o editor de anotação com a imagem indicada e entrega o resultado.
    /// </summary>
    /// <param name="image">A imagem a anotar.</param>
    /// <param name="active">A janela em primeiro plano quando a captura aconteceu.</param>
    /// <param name="sourcePath">
    /// O arquivo de onde a imagem veio, quando o editor foi aberto pelo aviso. É ele que
    /// o "Salvar" regrava.
    /// </param>
    public void Annotate(CapturedImage image, ActiveWindowInfo? active = null, string? sourcePath = null)
    {
        ArgumentNullException.ThrowIfNull(image);

        try
        {
            var window = new AnnotationWindow(image, _settings.Current.Annotation);

            if (window.ShowDialog() != true || window.Result is not { } edited)
            {
                return;
            }

            // Imagem relida de um arquivo comeca em 0,0, e o aviso dela iria para o monitor
            // que contem esse ponto. Vale o monitor de onde a pessoa esta: o do cursor.
            PixelRect? near = sourcePath is null ? null : CursorSpot();

            if (window.ShouldSave)
            {
                // Salvar grava e NAO mexe na area de transferencia: quem quis so o arquivo
                // pode ter outra coisa copiada que nao quer perder. Aberto a partir de um
                // arquivo, regrava o proprio arquivo, salvo se a configuracao pedir um novo.
                bool overwrite = sourcePath is not null && !_settings.Current.Annotation.SaveAsNewFile;

                Finish(
                    overwrite
                        ? _pipeline.SaveOver(edited, sourcePath!)
                        : _pipeline.Save(edited, "anotada", active ?? ActiveWindowInfo.Unknown),
                    publish: false,
                    near);
                return;
            }

            // Copiar segue o MESMO caminho de qualquer captura: grava, publica e avisa.
            // Um caminho separado aqui produziria comportamento diferente para a mesma
            // acao, e e assim que nascem as inconsistencias. Publica sempre: o botao se
            // chama Copiar, e a copia automatica desligada nao pode anula-lo.
            Deliver(edited, "anotada", active ?? ActiveWindowInfo.Unknown, near, publish: true);
        }
        catch (Exception exception)
        {
            _log.Error(exception, "Falha no editor de anotação");
        }
        finally
        {
            // O editor segura a imagem inteira, o bitmap dela e a lista de marcas.
            WorkingSet.ReleaseSoon();
        }
    }

    /// <summary>Um ponto onde o cursor está, para posicionar o aviso.</summary>
    private static PixelRect CursorSpot()
    {
        (int x, int y) = VirtualDesktop.CursorPosition();
        return new PixelRect(x, y, 1, 1);
    }

    /// <summary>Abre o editor com uma captura que já está em disco.</summary>
    public void AnnotateFile(string path)
    {
        CapturedImage? image = CapturedImage.FromFile(path);

        if (image is null)
        {
            _log.Warning("Não consegui abrir {Arquivo} para anotar", path);
            return;
        }

        Annotate(image, sourcePath: path);
    }

    /// <summary>
    /// Publica a captura na área de transferência num formato só, sem os extras.
    /// </summary>
    /// <param name="image">Os pixels. Nulo publica só o que não é imagem.</param>
    /// <param name="savedPath">Onde o arquivo está, se chegou ao disco.</param>
    /// <param name="png">O PNG já codificado, quando houver; senão é codificado aqui.</param>
    /// <param name="content">O que publicar.</param>
    private bool Publish(CapturedImage? image, string? savedPath, ReadOnlyMemory<byte> png, ClipboardContent content)
        => Publish(ClipboardPayload.ForCapture(image, savedPath, png, _settings.Current.Clipboard, content, extras: false));

    private bool Publish(ClipboardPayload payload)
    {
        bool published = _clipboard.Write(_messageWindow.Handle, payload);

        if (published)
        {
            LogPublished(payload);
        }

        return published;
    }

    private void LogPublished(ClipboardPayload payload)
        => _log.Information(
            "Publicado na área de transferência: imagem={Imagem} texto={Texto} caminhoSoParaTerminalEIde={SobDemanda} arquivo={Arquivo} html={Html}",
            payload.Image is not null,
            payload.Text is not null,
            payload.TextOnlyFor is not null,
            payload.IncludeFileDrop,
            payload.Html is not null);

    /// <summary>
    /// Republica a última captura num formato só e manda colar.
    /// <para>
    /// É o escape para quando o comportamento automático não é o desejado: colar a
    /// imagem num editor de texto que preferiria o caminho, ou o contrário.
    /// </para>
    /// </summary>
    private void RepublishAndPaste(ClipboardContent content)
    {
        if (_last is not { } last)
        {
            _log.Information("Nada para colar: nenhuma captura nesta sessão ainda.");
            return;
        }

        CapturedImage? image = last.Unsaved;
        ReadOnlyMemory<byte> png = default;

        // A imagem so e lida do disco quando o pedido e de imagem: colar o caminho nao
        // precisa de um pixel sequer.
        if (image is null && content == ClipboardContent.Imagem && last.Path is not null)
        {
            image = CapturedImage.FromFile(last.Path, out png);

            if (image is null)
            {
                _log.Warning("Não consegui reler {Arquivo} para colar como imagem", last.Path);
                return;
            }
        }

        bool published = Publish(image, last.Path, png, content);

        // A imagem relida e o lixo da publicacao nao tem por que esperar o proximo uso.
        WorkingSet.ReleaseSoon();

        if (!published)
        {
            return;
        }

        _ = PasteWhenReleasedAsync(content);
    }

    /// <summary>Manda colar quando a pessoa soltar as teclas do atalho.</summary>
    private async Task PasteWhenReleasedAsync(ClipboardContent content)
    {
        try
        {
            await PasteSender.SendPasteAsync().ConfigureAwait(true);
            _log.Debug("Colagem forçada como {Conteudo}", content);
        }
        catch (Exception exception)
        {
            _log.Error(exception, "Falha ao mandar colar");
        }
    }

    private CaptureResult? NotYet(HotkeyAction action)
    {
        _log.Information("A ação {Acao} ainda não está implementada.", action);
        return null;
    }
}
