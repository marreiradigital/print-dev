using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PrintDev.Core.Capture;
using PrintDev.Core.Screens;

namespace PrintDev.Overlay;

/// <summary>
/// A lupa: um pedaço da tela ampliado, com a grade de pixels e o valor HEX sob o cursor.
/// <para>
/// É dividida em camadas pelo ritmo em que cada uma muda. O quadro e a grade só mudam com
/// a ampliação, e ficam em cache como imagem; os pixels são atualizados no lugar; só as
/// duas linhas de texto são refeitas a cada movimento. Mover a lupa é mudar a posição do
/// conjunto.
/// </para>
/// <para>
/// Nada aqui usa <c>Clip</c> arredondado. O WPF calcula esse recorte no processador, para
/// cada linha da grade, a cada quadro: era quase todo o custo de mirar.
/// </para>
/// </summary>
internal sealed class PixelLoupe : ContainerVisual
{
    /// <summary>Lado da parte ampliada, em unidades independentes de dispositivo.</summary>
    private const double Side = 148;

    /// <summary>
    /// Altura do rodapé. Duas linhas: o HEX com a amostra de cor em cima, e as coordenadas
    /// embaixo.
    /// <para>
    /// Começou como uma linha só, com o HEX à esquerda e as coordenadas à direita, e os
    /// dois se sobrepunham em qualquer valor de seis dígitos. Empilhar é mais honesto do
    /// que ficar apertando fonte até caber.
    /// </para>
    /// </summary>
    private const double Footer = 44;

    /// <summary>Raio dos cantos da moldura.</summary>
    private const double Corner = 8;

    /// <summary>Distância entre o cursor e a lupa.</summary>
    private const double Gap = 24;

    /// <summary>Distância mínima até a borda da tela.</summary>
    private const double Edge = 8;

    /// <summary>Grade de pixels só aparece a partir desta ampliação.</summary>
    private const int GridFromZoom = 6;

    /// <summary>
    /// Cor onde não há tela — o canto do monitor, o buraco entre dois monitores. É o fundo
    /// do próprio quadro, para a área vazia ler como "nada aqui".
    /// </summary>
    private const uint OutsideColor = 0xFF0A0A0C;

    private readonly DrawingVisual _frame = new();

    // Sem suavizar: o pixel como ele e, quadrado. O objetivo da lupa e justamente
    // inspecionar pixel a pixel.
    private readonly SharpVisual _image = new();
    private readonly SharpVisual _grid = new();
    private readonly DrawingVisual _readout = new();

    private readonly Brush _background;
    private readonly Brush _text;
    private readonly Pen _outerPen;
    private readonly Pen _centerPen;
    private readonly Pen _swatchPen;
    private readonly Pen _gridPen;
    private readonly Typeface _mono;

    /// <summary>
    /// O bitmap da lupa, reaproveitado entre os quadros. Criar um recorte novo a cada
    /// movimento do mouse fazia o WPF subir uma textura nova por quadro e deixar todas
    /// para o coletor; este é atualizado no lugar.
    /// </summary>
    private WriteableBitmap? _bitmap;
    private byte[] _pixels = [];
    private (int X, int Y, int Side) _at = (int.MinValue, int.MinValue, 0);
    private int _zoom;
    private double _cachedScale;

    public PixelLoupe(Brush background, Brush text, Pen outer, Pen center, Pen swatch, Typeface mono)
    {
        _background = background;
        _text = text;
        _outerPen = outer;
        _centerPen = center;
        _swatchPen = swatch;
        _mono = mono;

        _gridPen = new Pen(new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)), 1);
        _gridPen.Freeze();

        using (DrawingContext context = _frame.RenderOpen())
        {
            context.DrawRoundedRectangle(_background, _outerPen, new Rect(0, 0, Side, Side + Footer), Corner, Corner);
        }

        Children.Add(_frame);
        Children.Add(_image);
        Children.Add(_grid);
        Children.Add(_readout);
        Hide();
    }

    /// <summary>Tira a lupa da tela.</summary>
    public void Hide() => Opacity = 0;

    /// <summary>Mostra o que está sob o cursor, ao lado dele.</summary>
    /// <param name="frozen">A tela congelada.</param>
    /// <param name="cursor">Onde o cursor está, em pixels físicos.</param>
    /// <param name="zoom">A ampliação.</param>
    /// <param name="local">O mesmo ponto, nas unidades da janela.</param>
    /// <param name="area">O tamanho da janela.</param>
    /// <param name="pixelsPerDip">Escala do monitor, para a nitidez do texto.</param>
    public void Show(
        FrozenScreen frozen,
        (int X, int Y) cursor,
        int zoom,
        Point local,
        Size area,
        double pixelsPerDip)
    {
        if (!frozen.Bounds.Contains(cursor.X, cursor.Y))
        {
            Hide();
            return;
        }

        int source = Math.Max(3, (int)Math.Round(Side / zoom));
        if (source % 2 == 0)
        {
            source++;
        }

        // Escolhe o quadrante com espaco, para a lupa nunca sair da tela.
        double x = local.X + Gap;
        double y = local.Y + Gap;

        if (x + Side > area.Width - Edge)
        {
            x = local.X - Gap - Side;
        }

        if (y + Side + Footer > area.Height - Edge)
        {
            y = local.Y - Gap - Side - Footer;
        }

        Offset = new Vector(
            Math.Round(Math.Clamp(x, Edge, Math.Max(Edge, area.Width - Side - Edge))),
            Math.Round(Math.Clamp(y, Edge, Math.Max(Edge, area.Height - Side - Footer - Edge))));

        // O cache e uma imagem: precisa ser feito na escala do monitor, ou sai borrado.
        if (!_cachedScale.Equals(pixelsPerDip))
        {
            _cachedScale = pixelsPerDip;
            _frame.CacheMode = new BitmapCache(pixelsPerDip) { SnapsToDevicePixels = true };
            _grid.CacheMode = new BitmapCache(pixelsPerDip) { SnapsToDevicePixels = true };
        }

        UpdatePixels(frozen, cursor, source);

        if (_zoom != zoom)
        {
            _zoom = zoom;
            DrawGrid(source);
        }

        DrawReadout(cursor, source, pixelsPerDip);
        Opacity = 1;
    }

    /// <summary>
    /// Atualiza o bitmap para o quadrado em volta do cursor, no lugar.
    /// <para>
    /// O quadrado tem SEMPRE o lado inteiro, mesmo na borda da tela: o que cai fora vem
    /// pintado de vazio. Antes, a borda recortava o quadrado e o pedaço que sobrava era
    /// esticado para encher a lupa — os pixels saíam deformados e a célula destacada
    /// deixava de ser o pixel sob o cursor justamente onde mais se mira.
    /// </para>
    /// </summary>
    private void UpdatePixels(FrozenScreen frozen, (int X, int Y) cursor, int source)
    {
        if (_bitmap is null || _bitmap.PixelWidth != source)
        {
            _bitmap = new WriteableBitmap(source, source, 96, 96, PixelFormats.Bgra32, null);
            _pixels = new byte[source * source * CapturedImage.BytesPerPixel];
            _at = (int.MinValue, int.MinValue, 0);

            using DrawingContext context = _image.RenderOpen();
            context.DrawGeometry(new ImageBrush(_bitmap), null, PixelArea());
        }

        // O seletor tambem redesenha por outros motivos, e nesses quadros a lupa continua
        // exatamente a mesma.
        if (_at == (cursor.X, cursor.Y, source))
        {
            return;
        }

        int half = source / 2;
        frozen.CopyInto(new PixelRect(cursor.X - half, cursor.Y - half, source, source), _pixels, OutsideColor);
        _bitmap.WritePixels(new Int32Rect(0, 0, source, source), _pixels, source * CapturedImage.BytesPerPixel, 0);
        _at = (cursor.X, cursor.Y, source);
    }

    /// <summary>
    /// O quadrado dos pixels: arredondado em cima, junto com a moldura, e reto embaixo, onde
    /// encosta no rodapé. Arredondado nos quatro cantos, um fundo claro mostrava dois
    /// entalhes escuros no meio da lupa.
    /// </summary>
    private static StreamGeometry PixelArea()
    {
        var round = new Size(Corner, Corner);
        var shape = new StreamGeometry();

        using (StreamGeometryContext figure = shape.Open())
        {
            figure.BeginFigure(new Point(0, Side), isFilled: true, isClosed: true);
            figure.LineTo(new Point(0, Corner), isStroked: false, isSmoothJoin: false);
            figure.ArcTo(new Point(Corner, 0), round, 0, false, SweepDirection.Clockwise, isStroked: false, isSmoothJoin: false);
            figure.LineTo(new Point(Side - Corner, 0), isStroked: false, isSmoothJoin: false);
            figure.ArcTo(new Point(Side, Corner), round, 0, false, SweepDirection.Clockwise, isStroked: false, isSmoothJoin: false);
            figure.LineTo(new Point(Side, Side), isStroked: false, isSmoothJoin: false);
        }

        shape.Freeze();
        return shape;
    }

    /// <summary>A grade e a célula do centro, que é o pixel exato sob a ponta do cursor.</summary>
    private void DrawGrid(int source)
    {
        double cell = Side / source;

        // O meio pixel centra a linha na grade da tela. A celula do centro usa as MESMAS
        // contas das linhas, para cair exatamente em cima delas.
        double Line(int index) => Math.Floor(index * cell) + 0.5;

        using DrawingContext context = _grid.RenderOpen();

        if (_zoom >= GridFromZoom)
        {
            for (int index = 1; index < source; index++)
            {
                double offset = Line(index);
                context.DrawLine(_gridPen, new Point(offset, 0), new Point(offset, Side));
                context.DrawLine(_gridPen, new Point(0, offset), new Point(Side, offset));
            }
        }

        int middle = source / 2;
        context.DrawRectangle(null, _centerPen, new Rect(new Point(Line(middle), Line(middle)), new Point(Line(middle + 1), Line(middle + 1))));
    }

    private void DrawReadout((int X, int Y) cursor, int source, double pixelsPerDip)
    {
        // O centro exato do quadrado, em BGRA.
        int half = source / 2;
        int offset = ((half * source) + half) * CapturedImage.BytesPerPixel;
        (byte r, byte g, byte b) = (_pixels[offset + 2], _pixels[offset + 1], _pixels[offset]);

        var swatch = new SolidColorBrush(Color.FromRgb(r, g, b));
        swatch.Freeze();

        using DrawingContext context = _readout.RenderOpen();
        context.DrawRoundedRectangle(swatch, _swatchPen, new Rect(10, Side + 8, 12, 12), 2, 2);
        context.DrawText(Format($"#{r:X2}{g:X2}{b:X2}", 12, pixelsPerDip), new Point(28, Side + 6));
        context.DrawText(Format($"{cursor.X}, {cursor.Y}", 11, pixelsPerDip), new Point(10, Side + 24));
    }

    private FormattedText Format(string text, double size, double pixelsPerDip) => new(
        text,
        CultureInfo.InvariantCulture,
        FlowDirection.LeftToRight,
        _mono,
        size,
        _text,
        pixelsPerDip);
}
