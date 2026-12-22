using System.Globalization;
using System.Windows;
using System.Windows.Media;
using PrintDev.Core.Capture;
using PrintDev.Core.Screens;
using PrintDev.Theme;

namespace PrintDev.Overlay;

/// <summary>
/// Desenha tudo que o seletor mostra por cima da tela congelada: o véu, a moldura da
/// seleção, as alças, o selo de dimensões, a mira e a lupa.
/// <para>
/// É um elemento com desenho próprio, e não uma árvore de formas do WPF, porque tudo
/// aqui é redesenhado a cada movimento do mouse sobre uma área que pode passar de três
/// milhões de pixels. Uma passada de <see cref="DrawingContext"/> é ordens de grandeza
/// mais barata do que atualizar dezenas de objetos com vínculo de dados.
/// </para>
/// <para>
/// O que anda com o mouse fica em visuais separados do véu. O WPF repinta o retângulo
/// inteiro de um visual que mudou, e com tudo junto cada pixel que a mira andava repintava
/// a tela inteira — nos dois monitores, inclusive no que não tinha nada para mostrar.
/// </para>
/// </summary>
public sealed class SelectionLayer : FrameworkElement
{
    /// <summary>Lado das alças quadradas.</summary>
    private const double HandleSize = 8;

    /// <summary>Braço dos colchetes de canto — o elemento-assinatura do produto.</summary>
    private const double BracketArm = 12;

    private readonly MonitorInfo _monitor;
    private readonly FrozenScreen _frozen;
    private readonly SelectionState _state;
    private readonly Func<PixelRect, IntPtr> _anchorMonitor;

    private readonly VisualCollection _visuals;
    private readonly SharpVisual _area = new();
    private readonly SharpVisual _lineAcross = new();
    private readonly SharpVisual _lineDown = new();
    private readonly PixelLoupe _loupe;

    /// <summary>O que está desenhado agora. Igual ao que o estado pede, não há o que fazer.</summary>
    private Scene _drawn;
    private Size _drawnSize;

    /// <summary>
    /// O véu é PRETO PURO, jamais tingido. A pessoa está julgando cor na tela capturada, e um
    /// véu colorido corromperia a percepção dela. Não é congelado porque a opacidade dele é
    /// animada: a tela escurece aos poucos em vez de piscar.
    /// </summary>
    private readonly SolidColorBrush _veil = new(Colors.Black) { Opacity = 0 };

    private readonly Brush _sandwichOuter;
    private readonly Brush _sandwichInner;
    private readonly Brush _accent;
    private readonly Brush _badgeBackground;
    private readonly Brush _badgeText;
    private readonly Pen _outerPen;
    private readonly Pen _accentPen;
    private readonly Pen _innerPen;
    private readonly Pen _handlePen;
    private readonly Pen _crosshairPen;
    private readonly Pen _bracketPen;
    private readonly Typeface _mono;

    /// <param name="monitor">O monitor que esta camada cobre.</param>
    /// <param name="frozen">A tela congelada.</param>
    /// <param name="state">O estado compartilhado do seletor.</param>
    /// <param name="anchorMonitor">
    /// Diz qual monitor é o dono de um retângulo (<see cref="OverlayCoordinator.AnchorMonitor"/>).
    /// O selo de dimensões é desenhado só nele: numa seleção que atravessa monitores, cada
    /// camada desenharia o seu, cada um com o tamanho do pedaço que cabe na sua tela.
    /// </param>
    public SelectionLayer(
        MonitorInfo monitor,
        FrozenScreen frozen,
        SelectionState state,
        Func<PixelRect, IntPtr> anchorMonitor)
    {
        // Antes de qualquer outra coisa: mudar uma propriedade herdada, como a de baixo, ja
        // pergunta ao elemento quantos filhos ele tem.
        _visuals = new VisualCollection(this);

        _monitor = monitor;
        _frozen = frozen;
        _state = state;
        _anchorMonitor = anchorMonitor;

        IsHitTestVisible = false;

        _sandwichOuter = Resolve("Brush.Sandwich.Outer", Color.FromArgb(0x8C, 0x0A, 0x0A, 0x0C));
        _sandwichInner = Resolve("Brush.Sandwich.Inner", Color.FromArgb(0xB3, 0xFF, 0xFF, 0xFF));
        _accent = Resolve("Brush.Accent", Color.FromRgb(0xEC, 0x00, 0x8C));
        _badgeBackground = new SolidColorBrush(Color.FromArgb(0xD1, 0x0A, 0x0A, 0x0C));
        _badgeText = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xF7));
        _badgeBackground.Freeze();
        _badgeText.Freeze();

        _outerPen = FrozenPen(_sandwichOuter, 1);
        _accentPen = FrozenPen(_accent, 1);
        _innerPen = FrozenPen(_sandwichInner, 1);
        _handlePen = FrozenPen(new SolidColorBrush(Color.FromArgb(0x99, 0x0A, 0x0A, 0x0C)), 1);
        _crosshairPen = FrozenPen(new SolidColorBrush(Color.FromArgb(0x59, 0xFF, 0xFF, 0xFF)), 1);

        _bracketPen = new Pen(_sandwichInner, 3) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat };
        _bracketPen.Freeze();

        _mono = new Typeface(
            (FontFamily)(Application.Current?.TryFindResource("Font.Mono") ?? new FontFamily("Consolas")),
            FontStyles.Normal,
            FontWeights.Medium,
            FontStretches.Normal);

        _loupe = new PixelLoupe(_badgeBackground, _badgeText, _outerPen, _accentPen, _handlePen, _mono);
        _visuals.Add(_area);
        _visuals.Add(_lineAcross);
        _visuals.Add(_lineDown);
        _visuals.Add(_loupe);

        _state.VisualChanged += OnVisualChanged;
        Loaded += (_, _) => Motion.Animate(_veil, Brush.OpacityProperty, _state.VeilOpacity, Motion.Quick);
    }

    /// <inheritdoc/>
    protected override int VisualChildrenCount => _visuals.Count;

    /// <inheritdoc/>
    protected override Visual GetVisualChild(int index) => _visuals[index];

    /// <summary>
    /// Solta o estado compartilhado. <b>Obrigatório ao fechar o seletor.</b>
    /// <para>
    /// O estado vive o programa inteiro, e a inscrição no evento dele é uma referência
    /// forte desta camada. Sem soltá-la, cada abertura do seletor deixava as camadas de
    /// todos os monitores presas para sempre — cada uma segurando a tela congelada
    /// inteira, nos bytes e no bitmap nativo. Foram 870 MB depois de 26 capturas, e
    /// cada movimento do mouse ainda redesenhava todas as camadas mortas.
    /// </para>
    /// </summary>
    public void Detach() => _state.VisualChanged -= OnVisualChanged;

    /// <summary>
    /// Pede um redesenho quando o que este monitor mostra mudou.
    /// <para>
    /// Direto, e não por <c>BeginInvoke</c>: o estado só muda na thread de interface, e o
    /// WPF já junta várias invalidações num quadro só. Enfileirar adiava o desenho para
    /// depois do quadro em que o mouse se moveu.
    /// </para>
    /// </summary>
    private void OnVisualChanged(object? sender, EventArgs e)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(InvalidateVisual);
        }
        else if (Describe() != _drawn)
        {
            InvalidateVisual();
        }
    }

    /// <summary>Tudo que decide o desenho deste monitor, e nada além disso.</summary>
    /// <param name="Hole">O pedaço da seleção que cai neste monitor.</param>
    /// <param name="Badge">A seleção inteira, quando é este monitor que mostra o selo.</param>
    /// <param name="Handles">Se as alças aparecem.</param>
    /// <param name="Veiled">Se há véu. No conta-gotas não: escurecer mudaria a cor medida.</param>
    /// <param name="Pointer">Onde está o cursor, se este monitor mostra a mira ou a lupa.</param>
    /// <param name="Lines">Se as linhas-guia aparecem.</param>
    /// <param name="Zoom">A ampliação da lupa. Zero sem lupa.</param>
    private readonly record struct Scene(
        PixelRect Hole,
        PixelRect Badge,
        bool Handles,
        bool Veiled,
        (int X, int Y) Pointer,
        bool Lines,
        int Zoom);

    private Scene Describe()
    {
        bool here = CursorIsHere();

        if (_state.PickingColor)
        {
            return new Scene(PixelRect.Empty, PixelRect.Empty, false, false,
                Pointer: here ? _state.Cursor : default, here && _state.ShowCrosshair, here ? _state.MagnifierZoom : 0);
        }

        // O retangulo inteiro, que e o que sera capturado, e o pedaco dele que cai neste
        // monitor, que e o que esta camada desenha.
        PixelRect whole = _state.Effective;
        PixelRect hole = whole.Intersect(_monitor.Bounds);

        // Com a barra de acoes na tela, as dimensoes vao dentro dela: o selo ficaria
        // exatamente no mesmo lugar. E so um monitor desenha o selo, com o tamanho do
        // recorte inteiro - o mesmo que a barra de acoes mostra e que o arquivo vai ter.
        bool badge = !hole.IsEmpty && _state.ShowDimensions && !_state.ShowsActionBar && OwnsBadge(whole);
        bool lines = here && hole.IsEmpty && _state.ShowCrosshair;
        bool loupe = here && _state.ShowMagnifier && !_state.HasSelection;

        return new Scene(
            hole,
            badge ? whole : PixelRect.Empty,
            Handles: !hole.IsEmpty && !_state.IsDragging && _state.HasSelection,
            Veiled: true,
            Pointer: lines || loupe ? _state.Cursor : default,
            lines,
            loupe ? _state.MagnifierZoom : 0);
    }

    /// <inheritdoc/>
    protected override void OnRender(DrawingContext context)
    {
        // O proprio elemento nao desenha nada: quem desenha sao os visuais dele, e cada um
        // so quando o que ele mostra mudou.
        Size size = RenderSize;

        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        Scene scene = Describe();
        bool resized = size != _drawnSize;
        bool moved = resized || scene.Pointer != _drawn.Pointer || scene.Lines != _drawn.Lines || scene.Zoom != _drawn.Zoom;

        if (resized)
        {
            DrawLines(size);
        }

        if (resized
            || (scene.Hole, scene.Badge, scene.Handles, scene.Veiled) != (_drawn.Hole, _drawn.Badge, _drawn.Handles, _drawn.Veiled))
        {
            DrawArea(scene, new Rect(size));
        }

        if (moved)
        {
            PlacePointer(scene, size);
        }

        _drawn = scene;
        _drawnSize = size;
    }

    /// <summary>O véu, a moldura, as alças e o selo.</summary>
    private void DrawArea(Scene scene, Rect full)
    {
        using DrawingContext context = _area.RenderOpen();

        if (!scene.Veiled)
        {
            return;
        }

        Rect hole = ToLocal(scene.Hole);
        DrawVeil(context, full, scene.Hole, hole);

        if (scene.Hole.IsEmpty)
        {
            return;
        }

        DrawSelectionFrame(context, hole);

        if (!scene.Badge.IsEmpty)
        {
            DrawDimensionBadge(context, scene.Badge, hole, full);
        }

        if (scene.Handles)
        {
            DrawHandles(context, hole);
        }
    }

    /// <summary>
    /// As linhas-guia, de ponta a ponta. São desenhadas uma vez, na origem; mover a mira é
    /// mudar a posição delas.
    /// </summary>
    private void DrawLines(Size size)
    {
        // O meio pixel alinha a linha a grade e evita que ela saia com dois pixels
        // borrados em vez de um nitido.
        using (DrawingContext context = _lineAcross.RenderOpen())
        {
            context.DrawLine(_crosshairPen, new Point(0, 0.5), new Point(size.Width, 0.5));
        }

        using (DrawingContext context = _lineDown.RenderOpen())
        {
            context.DrawLine(_crosshairPen, new Point(0.5, 0), new Point(0.5, size.Height));
        }
    }

    /// <summary>Leva a mira e a lupa até o cursor, ou as esconde.</summary>
    private void PlacePointer(Scene scene, Size size)
    {
        (double x, double y) = ToLocal(scene.Pointer.X, scene.Pointer.Y);

        _lineAcross.Opacity = _lineDown.Opacity = scene.Lines ? 1 : 0;

        if (scene.Lines)
        {
            _lineAcross.Offset = new Vector(0, Math.Floor(y));
            _lineDown.Offset = new Vector(Math.Floor(x), 0);
        }

        if (scene.Zoom > 0)
        {
            _loupe.Show(_frozen, scene.Pointer, scene.Zoom, new Point(x, y), size, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }
        else
        {
            _loupe.Hide();
        }
    }

    /// <summary>
    /// Escurece a tela e abre um furo na área selecionada.
    /// <para>
    /// O furo é feito com <b>uma única forma</b> de regra par-ímpar, e não com quatro
    /// retângulos em volta. Quatro retângulos deixam costura visível entre eles em
    /// frações de pixel, e custam quatro vezes mais a cada quadro do arrasto.
    /// </para>
    /// </summary>
    private void DrawVeil(DrawingContext context, Rect full, PixelRect effective, Rect hole)
    {
        if (effective.IsEmpty)
        {
            context.DrawRectangle(_veil, pen: null, full);
            return;
        }

        var geometry = new StreamGeometry { FillRule = FillRule.EvenOdd };

        using (StreamGeometryContext figure = geometry.Open())
        {
            AddRectangle(figure, full);
            AddRectangle(figure, hole);
        }

        geometry.Freeze();
        context.DrawGeometry(_veil, pen: null, geometry);
    }

    private static void AddRectangle(StreamGeometryContext figure, Rect rect)
    {
        figure.BeginFigure(rect.TopLeft, isFilled: true, isClosed: true);
        figure.LineTo(rect.TopRight, isStroked: false, isSmoothJoin: false);
        figure.LineTo(rect.BottomRight, isStroked: false, isSmoothJoin: false);
        figure.LineTo(rect.BottomLeft, isStroked: false, isSmoothJoin: false);
    }

    /// <summary>
    /// Desenha a moldura da seleção como um sanduíche de três linhas de um pixel:
    /// escura por fora, magenta no meio, clara por dentro.
    /// <para>
    /// A cor sozinha nunca garante contraste contra um fundo arbitrário — e o fundo aqui
    /// é literalmente qualquer coisa que estivesse na tela. A sequência escuro, cor,
    /// claro sempre deixa pelo menos uma das três visível, seja qual for o pixel embaixo.
    /// O magenta então não precisa vencer o fundo: ele só precisa dizer de quem é a
    /// seleção.
    /// </para>
    /// </summary>
    private void DrawSelectionFrame(DrawingContext context, Rect hole)
    {
        context.DrawRectangle(null, _outerPen, Inflate(hole, 1.5));
        context.DrawRectangle(null, _accentPen, Inflate(hole, 0.5));
        context.DrawRectangle(null, _innerPen, Inflate(hole, -0.5));
    }

    /// <summary>
    /// Alças: colchetes de corte nos quatro cantos, quadrados nos meios das arestas.
    /// Os colchetes são a assinatura do produto e aparecem só onde significam alguma
    /// coisa — aqui, "esta área é recortável".
    /// </summary>
    private void DrawHandles(DrawingContext context, Rect hole)
    {
        if (hole.Width < 24 || hole.Height < 24)
        {
            return;
        }

        double arm = Math.Min(BracketArm, Math.Min(hole.Width, hole.Height) / 3);

        DrawBracket(context, hole.Left, hole.Top, arm, arm);
        DrawBracket(context, hole.Right, hole.Top, -arm, arm);
        DrawBracket(context, hole.Right, hole.Bottom, -arm, -arm);
        DrawBracket(context, hole.Left, hole.Bottom, arm, -arm);

        DrawSquareHandle(context, hole.Left + (hole.Width / 2), hole.Top);
        DrawSquareHandle(context, hole.Left + (hole.Width / 2), hole.Bottom);
        DrawSquareHandle(context, hole.Left, hole.Top + (hole.Height / 2));
        DrawSquareHandle(context, hole.Right, hole.Top + (hole.Height / 2));
    }

    private void DrawBracket(DrawingContext context, double x, double y, double armX, double armY)
    {
        context.DrawLine(_bracketPen, new Point(x, y), new Point(x + armX, y));
        context.DrawLine(_bracketPen, new Point(x, y), new Point(x, y + armY));
    }

    private void DrawSquareHandle(DrawingContext context, double centerX, double centerY)
    {
        var rect = new Rect(
            centerX - (HandleSize / 2),
            centerY - (HandleSize / 2),
            HandleSize,
            HandleSize);

        context.DrawRectangle(_sandwichInner, _handlePen, rect);
    }

    /// <summary>
    /// Badge com as dimensões, em fonte mono para os números não fazerem a caixa tremer
    /// enquanto o usuário arrasta.
    /// <para>
    /// A posição segue uma cascata: abaixo da seleção, acima se não couber, dentro se
    /// não couber em lugar nenhum. É o caso da seleção colada no topo da tela, que sem
    /// isso empurraria o badge para fora do monitor.
    /// </para>
    /// </summary>
    private void DrawDimensionBadge(DrawingContext context, PixelRect whole, Rect hole, Rect full)
    {
        // O multiplicador tipografico, e nao a letra x: e a diferenca entre parecer
        // desenhado e parecer digitado com pressa.
        string label = $"{whole.Width} × {whole.Height}";
        FormattedText text = Format(label, 11.5);

        const double padX = 8;
        const double padY = 4;
        const double gap = 8;
        double boxWidth = text.Width + (padX * 2);
        double boxHeight = text.Height + (padY * 2);

        double x = Math.Min(hole.Right - boxWidth, full.Width - boxWidth - 4);
        x = Math.Max(x, 4);

        double y = hole.Bottom + gap;
        if (y + boxHeight > full.Height - 4)
        {
            y = hole.Top - gap - boxHeight;
        }

        if (y < 4)
        {
            // Nem acima nem abaixo: cai para dentro da propria selecao.
            y = hole.Bottom - boxHeight - gap;
            y = Math.Max(y, hole.Top + gap);
        }

        var box = new Rect(x, y, boxWidth, boxHeight);
        context.DrawRoundedRectangle(_badgeBackground, null, box, 4, 4);
        context.DrawText(text, new Point(x + padX, y + padY));
    }

    private FormattedText Format(string text, double size) => new(
        text,
        CultureInfo.InvariantCulture,
        FlowDirection.LeftToRight,
        _mono,
        size,
        _badgeText,
        VisualTreeHelper.GetDpi(this).PixelsPerDip);

    /// <summary>Se este monitor é o que desenha o selo de dimensões desta seleção.</summary>
    private bool OwnsBadge(PixelRect whole)
    {
        IntPtr owner = _anchorMonitor(whole);
        return owner != IntPtr.Zero && owner == _monitor.Handle;
    }

    private bool CursorIsHere() => _monitor.Bounds.Contains(_state.Cursor.X, _state.Cursor.Y);

    /// <summary>Converte um retângulo físico para as coordenadas locais desta janela.</summary>
    private Rect ToLocal(PixelRect rect)
    {
        if (rect.IsEmpty)
        {
            return Rect.Empty;
        }

        (double left, double top) = ToLocal(rect.Left, rect.Top);
        return new Rect(left, top, rect.Width / _monitor.ScaleX, rect.Height / _monitor.ScaleY);
    }

    private (double X, double Y) ToLocal(int physicalX, int physicalY)
        => _monitor.ToDeviceIndependent(physicalX, physicalY);

    private static Rect Inflate(Rect rect, double amount)
    {
        double width = Math.Max(0, rect.Width + (amount * 2));
        double height = Math.Max(0, rect.Height + (amount * 2));
        return new Rect(rect.X - amount, rect.Y - amount, width, height);
    }

    private static Brush Resolve(string key, Color fallback)
    {
        if (Application.Current?.TryFindResource(key) is Brush brush)
        {
            return brush;
        }

        var solid = new SolidColorBrush(fallback);
        solid.Freeze();
        return solid;
    }

    private static Pen FrozenPen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness);
        pen.Freeze();
        return pen;
    }
}
