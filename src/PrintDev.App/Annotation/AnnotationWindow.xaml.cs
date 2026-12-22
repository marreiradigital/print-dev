using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PrintDev.Controls;
using PrintDev.Core.Annotation;
using PrintDev.Core.Capture;
using PrintDev.Core.Configuration;

namespace PrintDev.Annotation;

/// <summary>
/// Editor de anotação: setas, formas, texto, numeração de passos e a ferramenta de
/// esconder.
/// </summary>
public partial class AnnotationWindow : Window
{
    private readonly AnnotationCanvas _canvas;
    private readonly double _textSize;
    private readonly double _mediumStroke;
    private Point _textAt;

    internal AnnotationWindow(CapturedImage image, AnnotationSettings settings)
    {
        InitializeComponent();
        WindowFrame.Attach(this, MaximizeButton);

        _textSize = settings.FontSize;
        _mediumStroke = Math.Clamp(settings.Thickness, 1, 20);

        _canvas = new AnnotationCanvas(image)
        {
            Color = ParseColor(settings.Color),
            Thickness = _mediumStroke,
            RedactionStyle = settings.RedactionStyle,
            RedactionStrength = settings.RedactionStrength,
        };

        if (TryFindResource("Font.Sans") is FontFamily family)
        {
            _canvas.UseTypeface(new Typeface(family, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal));
        }

        CanvasHost.Children.Add(_canvas);

        _canvas.ItemsChanged += (_, _) => RefreshButtons();
        _canvas.TextRequested += (_, at) => BeginText(at);

        WireTools();
        WireColors();
        WireActions();
        SetupRedactStyles(settings.RedactionStyle);
        RefreshButtons();
    }

    /// <summary>A imagem final, com as marcas aplicadas. Nula se o usuário desistiu.</summary>
    internal CapturedImage? Result { get; private set; }

    /// <summary>Verdadeiro quando o usuário pediu para salvar, e não só copiar.</summary>
    internal bool ShouldSave { get; private set; }

    private void WireTools()
    {
        Bind(ToolArrow, AnnotationTool.Arrow);
        Bind(ToolRectangle, AnnotationTool.Rectangle);
        Bind(ToolEllipse, AnnotationTool.Ellipse);
        Bind(ToolPen, AnnotationTool.Pen);
        Bind(ToolHighlight, AnnotationTool.Highlight);
        Bind(ToolText, AnnotationTool.Text);
        Bind(ToolStep, AnnotationTool.Step);
        Bind(ToolRedact, AnnotationTool.Redact);
        Bind(ToolCrop, AnnotationTool.Crop);

        void Bind(RadioButton button, AnnotationTool tool)
        {
            // Um grupo so: escolher uma ferramenta desmarca a anterior.
            button.GroupName = "ferramenta";
            button.Checked += (_, _) =>
            {
                _canvas.Tool = tool;

                // As opcoes de cor nao servem para a ferramenta de esconder, e as dela
                // nao servem para as outras. Mostrar as duas o tempo todo poluiria a
                // barra com controles que nao fazem nada.
                bool redacting = tool == AnnotationTool.Redact;
                bool cropping = tool == AnnotationTool.Crop;
                ColorOptions.Visibility = redacting || cropping ? Visibility.Collapsed : Visibility.Visible;
                RedactOptions.Visibility = redacting ? Visibility.Visible : Visibility.Collapsed;
                CropHint.Visibility = cropping ? Visibility.Visible : Visibility.Collapsed;
            };
        }
    }

    private void WireColors()
    {
        foreach (RadioButton swatch in new[] { ColorRed, ColorAmber, ColorGreen, ColorBlue, ColorMagenta, ColorWhite })
        {
            // A cor do traco e a da bolinha: escrita num lugar so.
            Color color = ((SolidColorBrush)swatch.Background).Color;
            swatch.IsChecked = color == _canvas.Color;
            swatch.Checked += (_, _) => _canvas.Color = color;
        }

        // O medio e a espessura das configuracoes, e as outras duas partem dela. Com valores
        // fixos, a barra abria marcando "Fino" e desenhava com a das configuracoes, que
        // nao era nenhuma das tres.
        MediumStroke.IsChecked = true;
        ThinStroke.Checked += (_, _) => _canvas.Thickness = Math.Max(1, Math.Round(_mediumStroke * 2 / 3));
        MediumStroke.Checked += (_, _) => _canvas.Thickness = _mediumStroke;
        ThickStroke.Checked += (_, _) => _canvas.Thickness = Math.Round(_mediumStroke * 7 / 3);
    }

    private void WireActions()
    {
        UndoButton.Click += (_, _) => _canvas.Undo();
        RedoButton.Click += (_, _) => _canvas.Redo();
        CloseButton.Click += (_, _) => Close();

        CopyButton.Click += (_, _) => Finish(save: false);
        SaveButton.Click += (_, _) => Finish(save: true);

        TextEntry.KeyDown += OnTextEntryKey;
        TextEntry.LostFocus += (_, _) => CommitText();
    }

    private void SetupRedactStyles(RedactionStyle current)
    {
        var options = new[]
        {
            (RedactionStyle.Pixelar, "Pixelar"),
            (RedactionStyle.Tarja, "Tarja sólida"),
            (RedactionStyle.Desfocar, "Desfocar"),
        };

        foreach ((RedactionStyle style, string label) in options)
        {
            RedactStyle.Items.Add(new ComboBoxItem { Content = label, Tag = style });
        }

        RedactStyle.SelectedIndex = Array.FindIndex(options, o => o.Item1 == current) is var index and >= 0
            ? index
            : 0;

        RedactStyle.SelectionChanged += (_, _) =>
        {
            if (RedactStyle.SelectedItem is ComboBoxItem { Tag: RedactionStyle style })
            {
                _canvas.RedactionStyle = style;
            }
        };
    }

    /// <inheritdoc/>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);

        if (TextEntry.Visibility == Visibility.Visible)
        {
            return;
        }

        bool control = (Keyboard.Modifiers & ModifierKeys.Control) != 0;

        switch (e.Key)
        {
            // Com a lista de estilos aberta, Esc fecha a lista - e nao o editor.
            case Key.Escape when RedactStyle.IsDropDownOpen:
                return;

            case Key.Escape:
                Close();
                break;

            case Key.Z when control:
                _canvas.Undo();
                break;

            case Key.Y when control:
                _canvas.Redo();
                break;

            case Key.Enter when control:
                Finish(save: false);
                break;

            case Key.S when control:
                Finish(save: true);
                break;

            case Key.D1: ToolArrow.IsChecked = true; break;
            case Key.D2: ToolRectangle.IsChecked = true; break;
            case Key.D3: ToolEllipse.IsChecked = true; break;
            case Key.D4: ToolPen.IsChecked = true; break;
            case Key.D5: ToolHighlight.IsChecked = true; break;
            case Key.D6: ToolText.IsChecked = true; break;
            case Key.D7: ToolStep.IsChecked = true; break;
            case Key.D8: ToolRedact.IsChecked = true; break;
            case Key.D9: ToolCrop.IsChecked = true; break;

            default:
                return;
        }

        e.Handled = true;
    }

    /// <summary>
    /// Fecha — mas, havendo marcas, só na segunda vez.
    /// <para>
    /// A pergunta mora aqui, e não em cada botão, porque há várias portas de saída: Esc, o
    /// X, <c>Alt+F4</c> e o fechar da barra de tarefas. A que ficasse de fora jogaria o
    /// trabalho fora em silêncio.
    /// </para>
    /// </summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);

        // Com resposta, a pessoa mandou copiar ou salvar: nada se perde.
        if (DialogResult is not null)
        {
            return;
        }

        // Texto ainda no campo tambem e trabalho. O X nao toma o foco do campo, e sem isto
        // o que estava escrito sumia sem chegar a virar marca.
        CommitText();

        if (!_canvas.HasMarks || DateTime.UtcNow - _closeWarnedAt < TimeSpan.FromSeconds(3))
        {
            return;
        }

        e.Cancel = true;
        _closeWarnedAt = DateTime.UtcNow;
        TitleText.Text = "Fechar de novo descarta as marcas";
        TitleText.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Warning");

        var restore = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        restore.Tick += (_, _) =>
        {
            restore.Stop();
            TitleText.Text = "Anotar";
            TitleText.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text.Primary");
        };
        restore.Start();
    }

    private DateTime _closeWarnedAt = DateTime.MinValue;

    /// <summary>Abre o campo de texto no ponto clicado.</summary>
    private void BeginText(Point at)
    {
        _textAt = at;

        // O campo aparece onde o texto vai ficar, e nao num canto: escrever longe do
        // lugar em que o texto entra obriga a imaginar o resultado. O ponto vem em pixels
        // da imagem; na tela ele e escalado e deslocado pelo preenchimento e pela
        // centralizacao da area da imagem, que e a mesma celula onde o campo mora.
        double scale = _canvas.DisplayScale;
        Point onArea = _canvas.TranslatePoint(new Point(at.X * scale, at.Y * scale), ImageArea);

        // Clique perto da borda direita ou de baixo nao pode jogar o campo para fora.
        double left = Math.Clamp(onArea.X, 0, Math.Max(0, ImageArea.ActualWidth - TextEntry.Width));
        double top = Math.Clamp(onArea.Y, 0, Math.Max(0, ImageArea.ActualHeight - 40));

        TextEntry.Text = string.Empty;
        TextEntry.Margin = new Thickness(left, top, 0, 0);

        TextEntry.Visibility = Visibility.Visible;
        TextEntry.Focus();
    }

    private void OnTextEntryKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitText();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            TextEntry.Text = string.Empty;
            TextEntry.Visibility = Visibility.Collapsed;
            e.Handled = true;
        }
    }

    private void CommitText()
    {
        if (TextEntry.Visibility != Visibility.Visible)
        {
            return;
        }

        string text = TextEntry.Text;
        TextEntry.Visibility = Visibility.Collapsed;

        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        // O tamanho das configuracoes vale na espessura media; fino e grosso o acompanham.
        double size = Math.Max(14, _textSize * _canvas.Thickness / _mediumStroke);

        _canvas.Add(new TextAnnotation(_textAt, text, size)
        {
            Color = _canvas.Color,
            Thickness = _canvas.Thickness,
        });
    }

    private void Finish(bool save)
    {
        Result = _canvas.Export();
        ShouldSave = save;
        DialogResult = true;
    }

    private void RefreshButtons()
    {
        UndoButton.IsEnabled = _canvas.CanUndo;
        RedoButton.IsEnabled = _canvas.CanRedo;
    }

    private static Color ParseColor(string hex)
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }
        catch (Exception)
        {
            return Color.FromRgb(0xFF, 0x3B, 0x30);
        }
    }
}
