using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PrintDev.Controls;
using PrintDev.Core.History;
using PrintDev.Core.Screens;
using PrintDev.Theme;

namespace PrintDev.Notifications;

/// <summary>
/// Um aviso de captura. Aparece no canto inferior direito do monitor onde a captura
/// aconteceu e some sozinho.
/// </summary>
public partial class ToastWindow : Window
{
    /// <summary>
    /// Largura do cartão, em unidades independentes de dispositivo. A janela é maior: em
    /// volta do cartão há a folga da sombra.
    /// <para>
    /// Mora aqui e não no XAML porque o empilhamento precisa do mesmo número para
    /// calcular a posição em pixels físicos. Dois lugares com o valor escrito à mão é
    /// como um deles fica para trás na primeira vez que a largura muda.
    /// </para>
    /// </summary>
    internal const double CardWidth = 470;

    /// <summary>
    /// Quanto o aviso desliza ao entrar e ao sair. Precisa caber na folga da sombra à
    /// direita: passando dela, a janela cortaria o cartão numa linha reta.
    /// </summary>
    private const double SlideDistance = 16;

    /// <summary>
    /// Quadros por segundo da barra de tempo. Ela anda menos de quatro pixels por quadro
    /// assim, o que o olho não distingue de sessenta, e custa metade.
    /// </summary>
    private const int CountdownFrameRate = 30;

    /// <summary>Quanto "Copiado" fica na tela antes de o aviso sair.</summary>
    private static readonly TimeSpan CopiedFeedback = TimeSpan.FromMilliseconds(1000);

    /// <summary>
    /// Tempo mínimo entre a pergunta do envio aparecer e uma resposta valer: um clique
    /// duplo em "Nuvem" não pode perguntar e responder de uma vez só.
    /// </summary>
    private static readonly TimeSpan ConfirmationGuard = TimeSpan.FromMilliseconds(600);

    /// <summary>Andamento do deslize até o lugar novo na pilha, de zero a um.</summary>
    private static readonly DependencyProperty GlideProperty =
        DependencyProperty.Register(
            "Glide",
            typeof(double),
            typeof(ToastWindow),
            new PropertyMetadata(1d, (d, e) => ((ToastWindow)d).OnGlide((double)e.NewValue)));

    private readonly DispatcherTimer _timer;
    private readonly Thickness _shadowRoom;
    private IntPtr _handle;
    private bool _entered;
    private bool _dismissing;

    /// <summary>
    /// O aviso está esperando algo — o envio terminar, a confirmação, a leitura de uma
    /// falha — e não pode sumir sozinho. Passar o mouse por cima e sair recomeçava a
    /// contagem e derrubava o aviso no meio do envio.
    /// </summary>
    private bool _hold;

    private (int Left, int Top) _from;
    private (int Left, int Top) _to;
    private (int Left, int Top) _at;

    private Point? _pressedAt;
    private bool _dragging;
    private DateTime _confirmationAskedAt;

    internal ToastWindow(CaptureHistoryItem item, TimeSpan lifetime, bool showCloud)
    {
        InitializeComponent();

        _shadowRoom = (Thickness)FindResource("Pad.ShadowRoom");
        Width = CardWidth + _shadowRoom.Left + _shadowRoom.Right;
        Item = item;

        Thumbnail.Source = item.Thumbnail;
        FileName.Text = item.DisplayName;
        Dimensions.Text = $"{item.Width} × {item.Height}";

        // Sem arquivo em disco nao ha o que anotar, fixar, enviar nem caminho para copiar.
        // Desfazer continua valendo: sobra tirar do historico e devolver a area de
        // transferencia. Quatro botoes mortos em volta dele so atrapalhariam.
        Visibility whenSaved = item.Path is null ? Visibility.Collapsed : Visibility.Visible;
        FileName.Visibility = whenSaved;
        AnnotateButton.Visibility = whenSaved;
        PinButton.Visibility = whenSaved;
        CopyPathButton.Visibility = whenSaved;
        CloudButton.Visibility = showCloud ? whenSaved : Visibility.Collapsed;
        ThumbnailFrame.IsHitTestVisible = item.Path is not null;

        ShowOutcome();

        AnnotateButton.Click += (_, _) => Raise(ToastAction.Annotate);
        PinButton.Click += (_, _) => Raise(ToastAction.Pin);
        CopyPathButton.Click += (_, _) => Raise(ToastAction.CopyPath);
        UndoButton.Click += (_, _) => Raise(ToastAction.Undo);
        CloudButton.Click += (_, _) => Raise(ToastAction.Cloud);
        ConfirmSendButton.Click += (_, _) => Raise(ToastAction.Cloud);
        CancelSendButton.Click += (_, _) => CancelCloudConfirmation();
        CloseButton.Click += (_, _) => Dismiss();
        LinkText.MouseLeftButtonUp += (_, _) => Raise(ToastAction.OpenLink);

        // Abrir sai pela miniatura, e nao por um botao proprio: o aviso ja carrega os
        // botoes que cabem, e o clique na imagem e o gesto que a pessoa ja tenta. O
        // mesmo lugar aceita arrastar, que solta o arquivo onde a pessoa largar.
        ThumbnailFrame.MouseLeftButtonDown += OnThumbnailPressed;
        ThumbnailFrame.MouseMove += OnThumbnailMoved;
        ThumbnailFrame.MouseLeftButtonUp += OnThumbnailReleased;

        Card.SizeChanged += (_, e) => ClipToRoundedCorners(e.NewSize);

        _timer = new DispatcherTimer { Interval = lifetime };
        _timer.Tick += (_, _) => Dismiss();
    }

    /// <summary>A captura que este aviso representa.</summary>
    internal CaptureHistoryItem Item { get; }

    /// <summary>O link do envio, depois que ele deu certo.</summary>
    internal string? Link { get; private set; }

    /// <summary>Se o aviso do primeiro envio já foi mostrado neste aviso.</summary>
    internal bool CloudConfirmationAsked { get; private set; }

    /// <summary>A pergunta já está na tela há tempo de ser lida.</summary>
    internal bool CloudConfirmationReady
        => CloudConfirmationAsked && DateTime.UtcNow - _confirmationAskedAt >= ConfirmationGuard;

    /// <summary>Disparado quando o usuário escolhe uma ação.</summary>
    internal event EventHandler<ToastAction>? ActionChosen;

    /// <summary>
    /// Começou a sair. Vem antes de <see cref="Window.Closed"/> para a pilha se fechar
    /// junto com a saída, e não depois dela.
    /// </summary>
    internal event EventHandler? Leaving;

    /// <summary>Mudou de altura na tela — uma mensagem que quebrou em duas linhas.</summary>
    internal event EventHandler? Resized;

    /// <summary>Altura do cartão, sem a folga da sombra, para o empilhamento.</summary>
    internal double CardHeight => Math.Max(0, ActualHeight - _shadowRoom.Top - _shadowRoom.Bottom);

    /// <summary>Esperando uma resposta: não sai da tela para dar lugar a outro aviso.</summary>
    internal bool IsHeld => _hold;

    /// <summary>
    /// No meio de um envio para a nuvem, ou da pergunta antes dele. A resposta aparece neste
    /// aviso, então nenhuma outra ação o tira da tela.
    /// </summary>
    internal bool AwaitsCloud { get; private set; }

    /// <summary>Onde a captura deste aviso aconteceu: decide o monitor em que ele fica.</summary>
    internal PixelRect Near { get; set; }

    // ==================== Entrar, mudar de lugar e sair ====================

    /// <summary>
    /// Entra em cena, já no lugar dado por <see cref="Place"/>. A janela é mostrada antes,
    /// ainda invisível: só mostrada ela sabe a altura que tem, e a posição depende dela.
    /// </summary>
    internal void Enter()
    {
        _entered = true;
        Announce();

        Motion.Animate(Root, OpacityProperty, 1, Motion.Enter);
        Motion.Animate(Slide, TranslateTransform.XProperty, 0, Motion.Enter, from: SlideDistance);

        if (!IsMouseOver)
        {
            StartCountdown();
        }
    }

    /// <summary>
    /// Põe o cartão no lugar indicado, em pixels físicos.
    /// </summary>
    /// <param name="card">O lugar do cartão, sem contar a folga da sombra.</param>
    /// <param name="scaleX">Escala horizontal do monitor.</param>
    /// <param name="scaleY">Escala vertical do monitor.</param>
    /// <param name="glide">
    /// Se desliza até lá. Quem acabou de mudar de altura não desliza: a borda de baixo dele
    /// passaria do lugar e voltaria.
    /// </param>
    internal void Place(PixelRect card, double scaleX, double scaleY, bool glide)
    {
        if (_dismissing)
        {
            return;
        }

        (int Left, int Top) target = (
            card.Left - (int)Math.Round(_shadowRoom.Left * scaleX),
            card.Top - (int)Math.Round(_shadowRoom.Top * scaleY));

        if (!_entered)
        {
            _from = _to = _at = target;
            WindowPlacement.MoveTo(_handle, target.Left, target.Top);
            return;
        }

        if (target == _to)
        {
            return;
        }

        _from = _at;
        _to = target;

        if (glide && Motion.Enabled)
        {
            Motion.Animate(this, GlideProperty, 1, Motion.Enter, from: 0);
            return;
        }

        BeginAnimation(GlideProperty, null);
        OnGlide(1);
    }

    private void OnGlide(double progress)
    {
        _at = (
            _from.Left + (int)Math.Round((_to.Left - _from.Left) * progress),
            _from.Top + (int)Math.Round((_to.Top - _from.Top) * progress));

        WindowPlacement.SlideTo(_handle, _at.Left, _at.Top);
    }

    /// <summary>Some com o aviso.</summary>
    internal void Dismiss()
    {
        if (_dismissing)
        {
            return;
        }

        _dismissing = true;
        _timer.Stop();
        Leaving?.Invoke(this, EventArgs.Empty);

        Motion.Animate(Slide, TranslateTransform.XProperty, SlideDistance, Motion.Exit);
        Motion.Animate(Root, OpacityProperty, 0, Motion.Exit, done: Close);
    }

    /// <inheritdoc/>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        _handle = new WindowInteropHelper(this).Handle;
        WindowPlacement.NeverActivate(_handle);
    }

    /// <inheritdoc/>
    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);

        if (_entered && !_dismissing && sizeInfo.HeightChanged)
        {
            Resized?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Corta o conteúdo no canto do cartão. A barra de tempo encosta na borda de baixo e,
    /// sem isto, sairia pelos cantos arredondados.
    /// </summary>
    private void ClipToRoundedCorners(Size size)
    {
        double radius = Math.Max(0, Root.CornerRadius.BottomLeft - Root.BorderThickness.Left);
        var clip = new RectangleGeometry(new Rect(size), radius, radius);
        clip.Freeze();
        Card.Clip = clip;
    }

    // ==================== Contagem do tempo ====================

    private void StartCountdown()
    {
        if (_hold || _dismissing)
        {
            return;
        }

        _timer.Stop();
        _timer.Start();

        // Sem animacao no Windows nao ha barra: parada, ela nao diria nada.
        if (!Motion.Enabled)
        {
            return;
        }

        Motion.Animate(Countdown, OpacityProperty, 1, Motion.Quick);

        // Linear de proposito: a barra mede tempo, e com curva ela mentiria.
        var shrink = new DoubleAnimation(1, 0, _timer.Interval);
        Timeline.SetDesiredFrameRate(shrink, CountdownFrameRate);
        CountdownScale.BeginAnimation(ScaleTransform.ScaleXProperty, shrink);
    }

    /// <summary>Para a contagem com a barra cheia: ela recomeça do zero, e a barra diz isso.</summary>
    private void PauseCountdown()
    {
        _timer.Stop();
        Motion.Animate(CountdownScale, ScaleTransform.ScaleXProperty, 1, Motion.Quick);
    }

    /// <summary>Segura o aviso até algo acontecer. Sem prazo, não há barra.</summary>
    private void Hold()
    {
        _hold = true;
        _timer.Stop();
        Motion.Animate(Countdown, OpacityProperty, 0, Motion.Quick);
    }

    /// <summary>Volta a contar, com o tempo indicado para ler o que apareceu.</summary>
    private void Release(TimeSpan lifetime)
    {
        _hold = false;
        _timer.Interval = lifetime;

        if (!IsMouseOver)
        {
            StartCountdown();
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);

        // Passar o mouse por cima segura o aviso: quem foi ler o nome do arquivo nao
        // pode ver o aviso fugir no meio da leitura.
        if (!_hold && !_dismissing)
        {
            PauseCountdown();
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);

        if (!_dragging)
        {
            StartCountdown();
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        Dismiss();
    }

    // ==================== O que o aviso diz ====================

    private void SetStatus(string icon, string brush, string headline)
    {
        StatusIcon.SetResourceReference(Controls.Icon.DataProperty, icon);
        StatusIcon.SetResourceReference(Controls.Icon.ForegroundProperty, brush);
        Headline.Text = headline;

        if (_entered)
        {
            Announce();
        }

        bool waiting = icon == "Icon.Spinner" && Motion.Enabled;
        DoubleAnimation? spin = waiting
            ? new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(900)) { RepeatBehavior = RepeatBehavior.Forever }
            : null;
        StatusSpin.BeginAnimation(RotateTransform.AngleProperty, spin);
    }

    /// <summary>
    /// Avisa o leitor de tela do que está escrito. Quem usa um não vê o aviso aparecer, e ele
    /// nunca recebe o foco: sem isto não haveria sinal nenhum. Antes de a janela estar na
    /// tela o anúncio se perde, e por isso o primeiro sai ao entrar em cena.
    /// </summary>
    private void Announce()
    {
        if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            UIElementAutomationPeer.CreatePeerForElement(Headline)
                ?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    /// <summary>O desfecho normal: a captura está salva, ou pelo menos copiada.</summary>
    private void ShowOutcome()
    {
        if (Item.Path is null)
        {
            SetStatus("Icon.Warning", "Brush.Warning", "Captura copiada (não deu para salvar)");
        }
        else
        {
            SetStatus("Icon.Success", "Brush.Success", "Captura salva");
        }
    }

    /// <summary>
    /// Troca o aviso por uma mensagem de falha, em vez de sumir.
    /// <para>
    /// Ação que falha em silêncio é pior que ação que não existe: a pessoa fica achando
    /// que deu certo. O aviso para de contar o tempo e só sai quando fecharem. Os botões
    /// continuam valendo — a captura está no mesmo lugar —, inclusive o que falhou, para
    /// tentar de novo.
    /// </para>
    /// </summary>
    internal void ShowFailure(string message)
    {
        Hold();
        SetStatus("Icon.Error", "Brush.Danger", message);
    }

    /// <summary>
    /// Diz que a captura foi salva mas não chegou à área de transferência.
    /// <para>
    /// "Captura salva" sozinho fazia a pessoa colar e receber a captura anterior sem saber
    /// por quê. O aviso para de contar o tempo enquanto o programa tenta de novo.
    /// </para>
    /// </summary>
    internal void ShowNotCopied()
    {
        Hold();
        SetStatus(
            "Icon.Warning",
            "Brush.Warning",
            Item.Path is null
                ? "Não deu para salvar nem copiar: a área de transferência estava ocupada"
                : "Salva, mas não copiada: a área de transferência estava ocupada");
    }

    /// <summary>Desfecho da nova tentativa de copiar.</summary>
    internal void ShowCopyRetried(bool copied, TimeSpan lifetime)
    {
        if (!copied)
        {
            SetStatus("Icon.Warning", "Brush.Warning", "Salva, mas não copiada: copie de novo em Capturas recentes, na bandeja");
        }
        else if (Item.Path is null)
        {
            ShowOutcome();
        }
        else
        {
            SetStatus("Icon.Success", "Brush.Success", "Captura salva e copiada");
        }

        Release(lifetime);
    }

    /// <summary>
    /// Confirma no próprio botão que o caminho foi copiado, e sai em seguida.
    /// <para>
    /// O aviso sumia no clique, sem dizer nada: dava para colar e só então descobrir se
    /// tinha funcionado.
    /// </para>
    /// </summary>
    internal void ShowPathCopied()
    {
        // O temporizador se repete: religado num aviso que ja esta saindo, ele bateria para
        // sempre e prenderia a janela fechada na memoria.
        if (_dismissing)
        {
            return;
        }

        Hold();

        // Largura presa: "Copiado" e mais curto, e nem o vizinho nem o icone podem andar.
        CopyPathButton.MinWidth = CopyPathButton.ActualWidth;
        CopyPathButton.HorizontalContentAlignment = HorizontalAlignment.Left;
        CopyPathButton.Content = "Copiado";
        CopyPathButton.SetResourceReference(Chrome.IconProperty, "Icon.Check");
        CopyPathButton.SetResourceReference(ForegroundProperty, "Brush.Success");

        // Sai mesmo com o mouse em cima: ele esta em cima, porque acabou de clicar.
        _timer.Interval = CopiedFeedback;
        _timer.Start();
    }

    /// <summary>
    /// Segura o aviso na tela enquanto o envio acontece.
    /// <para>
    /// Sem isto o aviso sumiria no meio do envio e o link chegaria sem ninguém para
    /// ver — a pessoa clicou e ficou sem resposta.
    /// </para>
    /// </summary>
    internal void ShowSending()
    {
        Hold();
        ShowConfirmation(false);
        SetStatus("Icon.Spinner", "Brush.Accent.Text", "Enviando para a nuvem…");

        AwaitsCloud = true;
        CloudButton.IsEnabled = false;
        UndoButton.IsEnabled = false;

        // No fim do envio o link vai para a area de transferencia, por cima do caminho que
        // fosse copiado agora.
        CopyPathButton.IsEnabled = false;
    }

    /// <summary>
    /// Pergunta a confirmação do primeiro envio dentro do próprio aviso.
    /// <para>
    /// Uma caixa de diálogo aqui roubaria o foco de quem está digitando — que é
    /// exatamente o que este aviso existe para não fazer.
    /// </para>
    /// </summary>
    internal void AskCloudConfirmation()
    {
        Hold();
        CloudConfirmationAsked = true;
        AwaitsCloud = true;
        _confirmationAskedAt = DateTime.UtcNow;

        SetStatus("Icon.CloudUpload", "Brush.Accent.Text", "A imagem vai sair da sua máquina");
        Detail.Text = "Link público de 48 horas, para quem tiver o endereço.";
        ShowConfirmation(true);
    }

    private void CancelCloudConfirmation()
    {
        if (!CloudConfirmationReady)
        {
            return;
        }

        CloudConfirmationAsked = false;
        AwaitsCloud = false;
        ShowConfirmation(false);
        ShowOutcome();
        Release(_timer.Interval);
    }

    private void ShowConfirmation(bool asking)
    {
        Visibility question = asking ? Visibility.Visible : Visibility.Collapsed;
        Visibility rest = asking ? Visibility.Collapsed : Visibility.Visible;

        Confirmation.Visibility = question;
        Detail.Visibility = question;
        Actions.Visibility = rest;
        FileName.Visibility = Item.Path is null ? Visibility.Collapsed : rest;
        Dimensions.Visibility = rest;
    }

    /// <summary>Mostra o desfecho do envio e reinicia a contagem, com folga para ler.</summary>
    /// <param name="message">O que aconteceu.</param>
    /// <param name="link">O endereço, quando deu certo. Nulo numa falha.</param>
    /// <param name="lifetime">Quanto o aviso ainda fica.</param>
    internal void ShowCloudResult(string message, string? link, TimeSpan lifetime)
    {
        bool sent = link is not null;
        Link = link;

        ShowConfirmation(false);
        SetStatus(sent ? "Icon.Link" : "Icon.Error", sent ? "Brush.Success" : "Brush.Danger", message);

        // O endereco no lugar do nome do arquivo: e o que a pessoa vai colar agora.
        LinkText.Text = link ?? string.Empty;
        LinkText.Visibility = sent ? Visibility.Visible : Visibility.Collapsed;

        if (sent)
        {
            FileName.Visibility = Visibility.Collapsed;
        }

        AwaitsCloud = false;
        CloudButton.IsEnabled = !sent;
        UndoButton.IsEnabled = true;
        CopyPathButton.IsEnabled = true;

        Release(lifetime);
    }

    /// <summary>
    /// Quem trata a ação decide se o aviso some. É o que permite manter o aviso na tela
    /// com a mensagem de erro quando desfazer não dá certo.
    /// <para>
    /// De saída ele não aceita mais nada: ainda está visível por um instante, e o segundo
    /// clique de um clique duplo fixava a captura duas vezes, ou abria dois editores.
    /// </para>
    /// </summary>
    private void Raise(ToastAction action)
    {
        if (!_dismissing)
        {
            ActionChosen?.Invoke(this, action);
        }
    }

    // ==================== Miniatura ====================

    private void OnThumbnailPressed(object sender, MouseButtonEventArgs e)
    {
        _pressedAt = e.GetPosition(ThumbnailFrame);
        ThumbnailFrame.CaptureMouse();
        e.Handled = true;
    }

    private void OnThumbnailReleased(object sender, MouseButtonEventArgs e)
    {
        bool wasClick = _pressedAt is not null && !_dragging;
        _pressedAt = null;
        ThumbnailFrame.ReleaseMouseCapture();
        e.Handled = true;

        if (wasClick)
        {
            Raise(ToastAction.Open);
        }
    }

    /// <summary>
    /// Arrastar a miniatura solta a captura como arquivo onde a pessoa largar: o campo de
    /// upload de um issue, um chat no navegador, uma pasta do Explorador.
    /// <para>
    /// O tempo do aviso para durante o arrasto. O arrasto roda um laço de mensagens
    /// próprio, e o temporizador continuaria batendo dentro dele: o aviso fecharia a
    /// janela de onde o arquivo está saindo, no meio do caminho.
    /// </para>
    /// </summary>
    private void OnThumbnailMoved(object sender, MouseEventArgs e)
    {
        if (_pressedAt is not { } start || _dragging || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        Point now = e.GetPosition(ThumbnailFrame);
        if (Math.Abs(now.X - start.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(now.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        if (Item.Path is not { } path || !System.IO.File.Exists(path))
        {
            return;
        }

        _dragging = true;
        PauseCountdown();
        ThumbnailFrame.ReleaseMouseCapture();

        try
        {
            var data = new DataObject();
            data.SetFileDropList([path]);
            DragDropEffects effect = DragDrop.DoDragDrop(ThumbnailFrame, data, DragDropEffects.Copy);
            Serilog.Log.Debug("Miniatura arrastada: {Efeito}", effect);
        }
        finally
        {
            _dragging = false;
            _pressedAt = null;

            if (!IsMouseOver)
            {
                StartCountdown();
            }
        }
    }
}

/// <summary>O que o usuário escolheu no aviso.</summary>
internal enum ToastAction
{
    /// <summary>Abrir o editor de anotação com esta captura.</summary>
    Annotate,

    /// <summary>Fixar a captura na tela, sempre por cima.</summary>
    Pin,

    /// <summary>Copiar só o caminho, em texto.</summary>
    CopyPath,

    /// <summary>Abrir a imagem no programa associado.</summary>
    Open,

    /// <summary>Mandar o arquivo para a Lixeira e limpar a área de transferência.</summary>
    Undo,

    /// <summary>Publicar no serviço temporário e copiar o link.</summary>
    Cloud,

    /// <summary>Abrir no navegador o link que o envio devolveu.</summary>
    OpenLink,
}
