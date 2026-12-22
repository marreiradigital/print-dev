using System.Windows.Media;
using PrintDev.Core.Capture;
using PrintDev.Core.Configuration;
using PrintDev.Core.Runtime;
using PrintDev.Core.Screens;
using Serilog;

namespace PrintDev.Overlay;

/// <summary>O que o usuário escolheu no seletor.</summary>
/// <param name="Region">Retângulo escolhido, em pixels físicos.</param>
/// <param name="Frozen">A tela congelada no instante em que o seletor abriu.</param>
/// <param name="Mode">Modo usado, para o nome do arquivo.</param>
/// <param name="Action">O que fazer com o recorte. Só muda pela barra do modo de ajuste.</param>
public sealed record OverlayResult(
    PixelRect Region,
    FrozenScreen Frozen,
    CaptureMode Mode,
    OverlayAction Action = OverlayAction.Capturar);

/// <summary>O destino escolhido na barra de ações do modo de ajuste.</summary>
public enum OverlayAction
{
    /// <summary>O caminho normal: grava, copia (se a cópia automática estiver ligada) e avisa.</summary>
    Capturar,

    /// <summary>
    /// O botão Copiar da barra de ações: grava, copia e avisa — sempre. Quem clicou em
    /// "Copiar" quer copiar, esteja a cópia automática ligada ou não, e não quer o editor
    /// mesmo que a ação depois da captura seja anotar.
    /// </summary>
    Copiar,

    /// <summary>Abre o editor de anotação com o recorte.</summary>
    Anotar,

    /// <summary>Fixa o recorte na tela, sempre por cima, sem gravar.</summary>
    Fixar,

    /// <summary>Reconhece o texto do recorte e copia.</summary>
    Texto,

    /// <summary>Grava, copia e envia para a nuvem.</summary>
    Nuvem,
}

/// <summary>
/// Abre o seletor de área e devolve o recorte escolhido.
/// <para>
/// Cria <b>uma janela por monitor</b>, e não uma janela gigante cobrindo tudo. Uma
/// janela só teria dois problemas insolúveis: seria escalada pelo fator de um único
/// monitor, deformando lupa, badge e barra no outro; e pintaria por cima dos buracos do
/// desktop virtual, que nesta máquina existem de verdade porque as duas telas têm alturas
/// diferentes.
/// </para>
/// </summary>
public sealed class OverlayCoordinator
{
    private readonly ILogger _log;

    private TaskCompletionSource<OverlayResult?>? _completion;
    private TaskCompletionSource<Color?>? _colorCompletion;
    private readonly List<OverlayWindow> _windows = [];

    /// <summary>Os monitores que têm janela do seletor agora.</summary>
    private IReadOnlyList<MonitorInfo> _monitors = [];

    private IReadOnlyList<WindowTarget> _targets = [];
    private FrozenScreen? _frozen;
    private (int X, int Y) _anchor;
    private bool _hintsShown;

    /// <summary>Se o seletor já foi aquecido nesta sessão.</summary>
    private bool _warmed;

    /// <summary>A alça pega no começo do arrasto, no modo de ajuste.</summary>
    private SelectionGrip _grip;

    /// <summary>A seleção como estava quando o arrasto começou.</summary>
    private PixelRect _gripStart;

    public OverlayCoordinator(ILogger log)
    {
        _log = log.ForContext<OverlayCoordinator>();

        // Os dois vivem o programa inteiro: esta inscricao nao prende janela nenhuma.
        // E ela que reposiciona a barra de acoes a cada mudanca da selecao.
        State.VisualChanged += (_, _) =>
        {
            foreach (OverlayWindow window in _windows)
            {
                window.SyncActionBar();
                window.SyncToolbar();
                window.SyncHints();
            }
        };
    }

    /// <summary>Estado compartilhado por todas as janelas do seletor.</summary>
    internal SelectionState State { get; } = new();

    /// <summary>
    /// Verdadeiro enquanto o seletor ou o conta-gotas está na tela. É o que quem escuta os
    /// atalhos globais consulta para ignorar os que não fazem sentido com o overlay aberto.
    /// </summary>
    public bool IsOpen => _completion is not null || _colorCompletion is not null;

    /// <summary>
    /// Mostra o seletor e espera a escolha. Devolve <see langword="null"/> se o usuário
    /// cancelar — e também, na hora, se o seletor ou o conta-gotas já estiver aberto: só
    /// quem abriu primeiro recebe a escolha.
    /// </summary>
    /// <param name="settings">As configurações em vigor.</param>
    /// <param name="allowActions">
    /// Se a barra de ações do modo de ajuste aparece. Falso quando quem abriu já sabe o
    /// destino, como o reconhecimento de texto.
    /// </param>
    public Task<OverlayResult?> ShowAsync(AppSettings settings, bool allowActions = true)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (IsOpen)
        {
            // Apertar a tecla de novo com o seletor (ou o conta-gotas) aberto não pode abrir
            // um segundo conjunto de janelas, e também não pode devolver a MESMA tarefa do
            // primeiro: dois a esperar o mesmo resultado entregam a captura duas vezes.
            _log.Debug("O seletor já está aberto; ignorando.");
            return Task.FromResult<OverlayResult?>(null);
        }

        // O tempo de cada etapa vai para o log de depuracao: e o caminho entre apertar a
        // tecla e ver a tela escurecer, e e por ele que se sabe onde cortar.
        var clock = System.Diagnostics.Stopwatch.StartNew();

        IReadOnlyList<MonitorInfo> monitors = VirtualDesktop.Enumerate();
        if (monitors.Count == 0)
        {
            _log.Warning("Nenhum monitor encontrado.");
            return Task.FromResult<OverlayResult?>(null);
        }

        // 1. Congelar a tela ANTES de qualquer janela nossa aparecer. Sem isso o seletor
        //    se captura, e o que o usuario recorta nao e o que ele estava vendo.
        //    O ponteiro so entra quando quem abriu quer a imagem: no reconhecimento de texto
        //    (sem barra de acoes) ele viraria letra no meio da frase.
        _frozen = GdiScreenCapture.FreezeAllMonitors(monitors, settings.Capture.IncludeCursor && allowActions);
        long frozenAt = clock.ElapsedMilliseconds;

        // 2. Fotografar as janelas tambem antes: com o overlay na tela, perguntar quem
        //    esta sob o cursor devolveria sempre o proprio overlay.
        _targets = WindowEnumerator.Snapshot(_frozen.Bounds);
        long targetsAt = clock.ElapsedMilliseconds;

        ResetState(settings);
        State.ActionsAllowed = allowActions;

        _completion = new TaskCompletionSource<OverlayResult?>(TaskCreationOptions.RunContinuationsAsynchronously);

        MonitorInfo? active = VirtualDesktop.MonitorUnderCursor(monitors);
        _monitors = monitors;

        foreach (MonitorInfo monitor in monitors)
        {
            var window = new OverlayWindow(monitor, _frozen, this);
            _windows.Add(window);
            window.Show();
        }

        long windowsAt = clock.ElapsedMilliseconds;

        // Só a janela do monitor sob o cursor recebe foco: é ela que vai processar o
        // teclado, e ativar todas faria as janelas brigarem entre si pelo primeiro plano.
        OverlayWindow? focused = _windows.FirstOrDefault(w => w.Monitor.Handle == active?.Handle);
        focused?.TakeFocus();

        if (focused is not null)
        {
            focused.ContentRendered += (_, _) => _log.Debug(
                "Seletor na tela em {Total} ms: congelar {Congelar} ms, janelas-alvo {Alvos} ms, criar {Criar} ms, primeiro quadro {Quadro} ms",
                clock.ElapsedMilliseconds,
                frozenAt,
                targetsAt - frozenAt,
                windowsAt - targetsAt,
                clock.ElapsedMilliseconds - windowsAt);
        }

        _log.Debug("Seletor aberto em {Quantidade} monitor(es)", _windows.Count);
        return _completion.Task;
    }

    /// <summary>
    /// Abre uma janela do seletor fora da tela, deixa desenhar um quadro e fecha.
    /// <para>
    /// A primeira abertura da sessão pagava sozinha o que só acontece uma vez: ler o
    /// XAML da janela, compilar o código dela e criar o dispositivo Direct3D. Medido —
    /// 354 ms até a tela escurecer, contra 145 ms nas aberturas seguintes. Aquecer logo
    /// depois de subir tira esse custo do primeiro PrtSc do dia.
    /// </para>
    /// <para>
    /// A memória que isso ocupa é a mesma que o primeiro PrtSc ocuparia de qualquer
    /// jeito; aqui ela só é ocupada mais cedo.
    /// </para>
    /// </summary>
    public void Warm()
    {
        if (_warmed || IsOpen)
        {
            return;
        }

        _warmed = true;

        // Longe de qualquer monitor: a janela existe e desenha, mas ninguem a ve. Do
        // tamanho do monitor principal, porque e preparar superficies e texturas desse
        // tamanho que pesa no primeiro quadro; uma janela minuscula so aquecia metade.
        PixelRect primary = VirtualDesktop.Enumerate().FirstOrDefault(m => m.IsPrimary)?.Bounds
                            ?? new PixelRect(0, 0, 1920, 1080);
        var offscreen = new PixelRect(-32000, -32000, primary.Width, primary.Height);
        var monitor = new MonitorInfo(IntPtr.Zero, "aquecimento", offscreen, offscreen, 96, 96, false);
        var clock = System.Diagnostics.Stopwatch.StartNew();

        // O cursor "dentro" da janela faz a camada desenhar a mira e a lupa, com o HEX em
        // fonte mono: e o primeiro uso de cada fonte que pesa no primeiro quadro. Nenhum
        // seletor esta aberto, e a abertura de verdade redefine tudo isto.
        State.Cursor = (offscreen.Left + (offscreen.Width / 2), offscreen.Top + (offscreen.Height / 2));
        State.ShowMagnifier = true;
        State.PickingColor = false;

        var window = new OverlayWindow(monitor, FrozenScreen.Blank(offscreen), this) { ShowActivated = false };
        window.ShowToolbar();
        window.ContentRendered += (_, _) =>
        {
            window.CloseOverlay();
            _log.Debug("Seletor aquecido em {Ms} ms", clock.ElapsedMilliseconds);
            WorkingSet.ReleaseSoon();
        };

        window.Show();
    }

    /// <summary>
    /// Abre o conta-gotas e devolve a cor escolhida.
    /// <para>
    /// Reaproveita as mesmas janelas do seletor: a tela já é congelada, a lupa já lê o
    /// pixel e a coordenada já está certa em qualquer monitor. Um overlay separado só
    /// para isso seria uma segunda implementação das mesmas contas.
    /// </para>
    /// </summary>
    public Task<Color?> PickColorAsync(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (IsOpen)
        {
            return Task.FromResult<Color?>(null);
        }

        IReadOnlyList<MonitorInfo> monitors = VirtualDesktop.Enumerate();
        if (monitors.Count == 0)
        {
            return Task.FromResult<Color?>(null);
        }

        _frozen = GdiScreenCapture.FreezeAllMonitors(monitors);
        _targets = [];

        ResetState(settings);
        State.PickingColor = true;
        State.ShowMagnifier = true;
        State.ShowHints = false;

        _colorCompletion = new TaskCompletionSource<Color?>(TaskCreationOptions.RunContinuationsAsynchronously);

        MonitorInfo? active = VirtualDesktop.MonitorUnderCursor(monitors);
        _monitors = monitors;

        foreach (MonitorInfo monitor in monitors)
        {
            var window = new OverlayWindow(monitor, _frozen, this);
            _windows.Add(window);
            window.Show();
        }

        _windows.FirstOrDefault(w => w.Monitor.Handle == active?.Handle)?.TakeFocus();
        _log.Debug("Conta-gotas aberto");

        return _colorCompletion.Task;
    }

    /// <summary>Lê a cor sob o cursor e fecha o conta-gotas.</summary>
    internal void ConfirmColor()
    {
        if (_colorCompletion is null || _frozen is null)
        {
            return;
        }

        // Onde o botão foi apertado, e não onde o cursor está agora: o clique chega
        // atrasado e o cursor já andou. Veja VirtualDesktop.MessagePosition.
        (int x, int y) = VirtualDesktop.MessagePosition();
        Color color = ReadColor(x, y);

        Close();
        _colorCompletion.TrySetResult(color);
        _colorCompletion = null;
        State.PickingColor = false;
    }

    private Color ReadColor(int x, int y) => _frozen?.ReadPixel(x, y) ?? Colors.Black;

    private void ResetState(AppSettings settings)
    {
        State.Selection = PixelRect.Empty;
        State.HoveredWindow = PixelRect.Empty;
        State.HasSelection = false;
        State.IsDragging = false;
        State.Mode = settings.Capture.DefaultMode;
        State.VeilOpacity = settings.Capture.VeilOpacity;
        State.ShowCrosshair = settings.Capture.ShowCrosshair;
        State.ShowDimensions = settings.Capture.ShowDimensions;
        State.ShowMagnifier = settings.Capture.ShowMagnifier;
        State.MagnifierZoom = settings.Capture.MagnifierZoom;
        State.CloudAllowed = settings.Cloud.Enabled;
        State.Cursor = VirtualDesktop.CursorPosition();
        State.PickingColor = false;
        State.Adjusting = false;
        State.ActionsAllowed = false;
        _grip = SelectionGrip.None;

        // As dicas aparecem uma vez por sessao: na segunda captura elas ja seriam ruido.
        State.ShowHints = !_hintsShown;
        _hintsShown = true;

        UpdateHover();
    }

    /// <summary>O ponteiro se moveu. A posição vem sempre do Windows, nunca do evento.</summary>
    internal void PointerMoved() => PointerAt(VirtualDesktop.CursorPosition());

    /// <summary>Atualiza a seleção e o destaque para o cursor neste ponto.</summary>
    private void PointerAt((int X, int Y) position)
    {
        (int x, int y) = position;
        State.Cursor = (x, y);

        if (State.IsDragging && _grip != SelectionGrip.None)
        {
            // Modo de ajuste: a alca pega no comeco decide o que o arrasto muda.
            State.Selection = SelectionGrips.Drag(
                _gripStart, _grip, x - _anchor.X, y - _anchor.Y, _frozen?.Bounds ?? PixelRect.Empty);
        }
        else if (State.IsDragging)
        {
            State.Selection = PixelRect
                .FromPoints(_anchor.X, _anchor.Y, x, y)
                .Intersect(_frozen?.Bounds ?? PixelRect.Empty);
            State.HasSelection = true;
        }
        else
        {
            UpdateHover();
        }
    }

    /// <summary>Começou o arrasto.</summary>
    internal void DragStarted()
    {
        // Onde o botao foi apertado, e nao onde o cursor esta agora: veja MessagePosition.
        _anchor = VirtualDesktop.MessagePosition();
        State.Cursor = _anchor;
        _gripStart = State.Selection;
        _grip = State.Adjusting && State.HasSelection
            ? SelectionGrips.HitTest(State.Selection, _anchor.X, _anchor.Y, GripTolerance(_anchor.X, _anchor.Y))
            : SelectionGrip.None;
        State.IsDragging = true;
        State.ShowHints = false;
        _log.Debug(
            "Arrasto iniciado em {X},{Y}; ajuste={Ajuste} alca={Alca} selecao={Selecao}",
            _anchor.X, _anchor.Y, State.Adjusting, _grip, State.Selection);
    }

    /// <summary>
    /// Terminou o arrasto. Um arrasto curto demais é tratado como clique — é o gesto de
    /// quem quer a janela inteira e não uma região.
    /// </summary>
    internal void DragEnded()
    {
        if (!State.IsDragging)
        {
            return;
        }

        // A selecao termina onde o botao foi solto. A ultima posicao antes de soltar pode
        // nao ter chegado como movimento, e o cursor ja pode ter andado depois dela.
        (int x, int y) = VirtualDesktop.MessagePosition();
        PointerAt((x, y));
        State.IsDragging = false;

        const int clickThreshold = 5;
        bool wasClick = Math.Abs(x - _anchor.X) < clickThreshold && Math.Abs(y - _anchor.Y) < clickThreshold;
        _log.Debug("Arrasto terminou em {X},{Y}; selecao {Selecao}", x, y, State.Selection);

        if (_grip != SelectionGrip.None)
        {
            // Terminou de mover ou redimensionar: continua no modo de ajuste.
            _grip = SelectionGrip.None;
            return;
        }

        if (State.Adjusting)
        {
            // No modo de ajuste, arrastar fora faz outra selecao, e clicar fora nao
            // desfaz a que existia. Nada e capturado sem confirmar.
            if (wasClick)
            {
                State.Selection = _gripStart;
                State.HasSelection = !_gripStart.IsEmpty;
            }

            return;
        }

        if (!wasClick && !State.Selection.IsEmpty
            && (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Shift) != 0)
        {
            // Shift ao soltar: a selecao fica na tela, com alcas, ate confirmar. Sem o
            // Shift continua como sempre foi - soltar captura na hora.
            State.Adjusting = true;
            State.ShowHints = false;
            _log.Debug("Modo de ajuste em {Selecao}", State.Selection);
            return;
        }

        if (wasClick)
        {
            State.HasSelection = false;
            UpdateHover();

            // No modo Região nada fica destacado antes do arrasto, e por isso o clique
            // não pode confiar no destaque: capturaria um retângulo vazio, que vira
            // cancelamento. Quem clica sem arrastar quer a janela sob o cursor.
            PixelRect target = State.Mode == CaptureMode.Regiao
                ? WindowOrMonitorAt(x, y)
                : State.HoveredWindow;

            Confirm(target);
            return;
        }

        Confirm(State.Selection);
    }

    /// <summary>Troca o modo de seleção.</summary>
    internal void SetMode(CaptureMode mode)
    {
        State.Adjusting = false;
        State.Mode = mode;
        State.HasSelection = false;
        State.Selection = PixelRect.Empty;
        UpdateHover();
    }

    /// <summary>Avança para o próximo modo, na ordem da barra.</summary>
    internal void CycleMode()
    {
        CaptureMode next = State.Mode switch
        {
            CaptureMode.Regiao => CaptureMode.Janela,
            CaptureMode.Janela => CaptureMode.Monitor,
            CaptureMode.Monitor => CaptureMode.TelaInteira,
            _ => CaptureMode.Regiao,
        };

        SetMode(next);
        foreach (OverlayWindow window in _windows)
        {
            window.SyncMode(next);
        }
    }

    /// <summary>Confirma a seleção que estiver em vigor.</summary>
    internal void ConfirmCurrent() => Confirm(State.Effective);

    /// <summary>Confirma a seleção com o destino escolhido na barra de ações.</summary>
    internal void ConfirmWith(OverlayAction action) => Confirm(State.Effective, action);

    /// <summary>
    /// Duplo clique dentro da seleção, no modo de ajuste, confirma. Devolve se confirmou.
    /// </summary>
    internal bool ConfirmByDoubleClick()
    {
        (int x, int y) = VirtualDesktop.MessagePosition();

        if (!State.Adjusting || !State.HasSelection || !State.Selection.Contains(x, y))
        {
            return false;
        }

        ConfirmCurrent();
        return true;
    }

    /// <summary>
    /// A alça sob o cursor, para a janela escolher o ponteiro. Durante um arrasto vale a
    /// que foi pega no começo, mesmo que o cursor já tenha saído de cima dela.
    /// </summary>
    internal SelectionGrip GripUnderCursor()
    {
        if (State.IsDragging)
        {
            return _grip;
        }

        if (!State.Adjusting || !State.HasSelection)
        {
            return SelectionGrip.None;
        }

        (int x, int y) = State.Cursor;
        return SelectionGrips.HitTest(State.Selection, x, y, GripTolerance(x, y));
    }

    /// <summary>
    /// O monitor onde a barra de ações aparece: o do canto inferior direito da seleção,
    /// que é onde a mão está ao terminar o arrasto.
    /// </summary>
    internal IntPtr ActionBarMonitor() => AnchorMonitor(State.Selection);

    /// <summary>
    /// O monitor dono de um retângulo, que mostra o que existe uma vez só por seleção:
    /// a barra de ações e o selo de dimensões. <see cref="IntPtr.Zero"/> se nenhum monitor
    /// do seletor contiver nenhum dos pontos, o que inclui o seletor fechado.
    /// </summary>
    internal IntPtr AnchorMonitor(PixelRect rect)
        => VirtualDesktop.AnchorMonitor(_monitors, rect, State.Cursor)?.Handle ?? IntPtr.Zero;

    /// <summary>
    /// Folga para pegar uma alça, em pixels físicos: seis unidades de tela no monitor do
    /// ponto, para a alça ser igualmente fácil de pegar em qualquer escala.
    /// </summary>
    private int GripTolerance(int x, int y)
    {
        double scale = _windows.Select(w => w.Monitor).FirstOrDefault(m => m.Bounds.Contains(x, y))?.ScaleX ?? 1;
        return (int)Math.Round(6 * scale);
    }

    /// <summary>
    /// Fecha o seletor devolvendo o recorte. Um retângulo vazio conta como cancelamento.
    /// </summary>
    internal void Confirm(PixelRect region, OverlayAction action = OverlayAction.Capturar)
    {
        if (_completion is null || _frozen is null)
        {
            return;
        }

        PixelRect clipped = region.Intersect(_frozen.Bounds);

        if (clipped.IsEmpty)
        {
            Cancel();
            return;
        }

        CaptureMode mode = State.Mode;
        FrozenScreen frozen = _frozen;
        TaskCompletionSource<OverlayResult?> completion = _completion;
        _completion = null;

        Close();
        completion.TrySetResult(new OverlayResult(clipped, frozen, mode, action));
    }

    /// <summary>
    /// Fecha o seletor, ou o conta-gotas, sem capturar nada. Conclui e limpa o que estiver
    /// aberto: deixar uma das duas tarefas pendurada travaria aquele recurso até reiniciar
    /// o programa, porque <see cref="IsOpen"/> continuaria verdadeiro.
    /// </summary>
    internal void Cancel()
    {
        TaskCompletionSource<OverlayResult?>? selector = _completion;
        TaskCompletionSource<Color?>? picker = _colorCompletion;

        if (selector is null && picker is null)
        {
            return;
        }

        // Limpar antes de fechar: se fechar uma janela falhar, o seletor não fica preso
        // num estado "aberto" que ninguém mais consegue encerrar.
        _completion = null;
        _colorCompletion = null;
        State.PickingColor = false;

        Close();
        selector?.TrySetResult(null);
        picker?.TrySetResult(null);
        _log.Debug("Seletor cancelado");
    }

    /// <summary>
    /// Esc com uma seleção feita apenas a limpa; sem seleção, fecha. Assim o usuário
    /// pode refazer o recorte sem precisar reabrir o seletor.
    /// </summary>
    internal void EscapePressed()
    {
        if (State.HasSelection)
        {
            // Esc no meio do arrasto também encerra o arrasto. Limpar só a seleção deixava
            // IsDragging ligado: no próximo movimento do mouse a seleção era recalculada a
            // partir da âncora e voltava, e soltar o botão ainda capturava.
            State.IsDragging = false;
            _grip = SelectionGrip.None;

            State.Adjusting = false;
            State.HasSelection = false;
            State.Selection = PixelRect.Empty;
            UpdateHover();
            return;
        }

        Cancel();
    }

    /// <summary>Move a seleção sem mudar o tamanho.</summary>
    internal void NudgeSelection(int dx, int dy)
    {
        if (!State.HasSelection || _frozen is null)
        {
            return;
        }

        State.Selection = State.Selection.Offset(dx, dy).ClampInside(_frozen.Bounds);
    }

    /// <summary>Redimensiona pelo canto inferior direito.</summary>
    internal void ResizeSelection(int dw, int dh)
    {
        if (!State.HasSelection || _frozen is null)
        {
            return;
        }

        State.Selection = State.Selection.ResizeWithin(dw, dh, _frozen.Bounds);
    }

    /// <summary>Ajusta a ampliação da lupa.</summary>
    internal void ZoomMagnifier(int delta) => State.MagnifierZoom += delta;

    /// <summary>
    /// Recalcula o que fica destacado quando não há arrasto, conforme o modo.
    /// </summary>
    private void UpdateHover()
    {
        if (_frozen is null)
        {
            return;
        }

        (int x, int y) = State.Cursor;

        State.HoveredWindow = State.Mode switch
        {
            CaptureMode.TelaInteira => _frozen.Bounds,
            CaptureMode.Monitor => MonitorRectAt(x, y),
            CaptureMode.Janela => WindowOrMonitorAt(x, y),

            // No modo Regiao nada fica destacado antes do arrasto: um retangulo pulando
            // de janela em janela enquanto a pessoa mira e distracao pura. O clique
            // simples ainda captura a janela sob o cursor (veja DragEnded).
            _ => PixelRect.Empty,
        };
    }

    /// <summary>
    /// A janela mais à frente sob o ponto e, se ele estiver sobre a área de trabalho, o
    /// monitor dele.
    /// </summary>
    private PixelRect WindowOrMonitorAt(int x, int y)
        => WindowEnumerator.HitTest(_targets, x, y)?.Bounds ?? MonitorRectAt(x, y);

    private PixelRect MonitorRectAt(int x, int y)
    {
        MonitorInfo? monitor = _windows
            .Select(w => w.Monitor)
            .FirstOrDefault(m => m.Bounds.Contains(x, y));

        return monitor?.Bounds ?? _frozen?.Bounds ?? PixelRect.Empty;
    }

    private void Close()
    {
        foreach (OverlayWindow window in _windows)
        {
            window.CloseOverlay();
        }

        _windows.Clear();
        _monitors = [];
        _targets = [];

        // Quem chamou ja recebeu a sua referencia no resultado e recorta a partir dela.
        // Guardar outra aqui segurava a tela inteira congelada ate a proxima captura,
        // que pode ser daqui a horas.
        _frozen = null;

        // Cancelar nao mostra aviso nenhum, entao e aqui que a tela congelada volta ao
        // sistema. Quando houve captura, o aviso que vem em seguida adia este pedido.
        WorkingSet.ReleaseSoon();
    }
}
