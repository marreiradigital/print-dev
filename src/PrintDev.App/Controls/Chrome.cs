using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PrintDev.Controls;

/// <summary>
/// O que os controles do programa têm a mais que os do WPF: um ícone ao lado do rótulo, a
/// cor da camada de estado e saber se o foco chegou pelo teclado.
/// <para>
/// São propriedades anexadas, e não uma classe nova de botão, para o rótulo continuar sendo
/// texto puro em <c>Content</c>: é dele que o leitor de tela tira o nome do botão, e é ele
/// que o código troca quando a ação muda. E porque servem igual a um botão, a um item do
/// trilho de navegação e a uma ferramenta do editor.
/// </para>
/// </summary>
public static class Chrome
{
    /// <summary>O ícone, à esquerda do rótulo. Nulo não ocupa espaço nenhum.</summary>
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.RegisterAttached(
            "Icon",
            typeof(Geometry),
            typeof(Chrome),
            new FrameworkPropertyMetadata(null));

    /// <summary>Lado do ícone na tela.</summary>
    public static readonly DependencyProperty IconSizeProperty =
        DependencyProperty.RegisterAttached(
            "IconSize",
            typeof(double),
            typeof(Chrome),
            new FrameworkPropertyMetadata(16d));

    /// <summary>
    /// A cor que cobre o controle quando o mouse passa por cima. A opacidade dela é que é
    /// animada: pincel vindo de dicionário é congelado, e animar a cor dele lança exceção.
    /// </summary>
    public static readonly DependencyProperty StateBrushProperty =
        DependencyProperty.RegisterAttached(
            "StateBrush",
            typeof(Brush),
            typeof(Chrome),
            new FrameworkPropertyMetadata(null));

    private static readonly DependencyPropertyKey FocusedByKeyboardKey =
        DependencyProperty.RegisterAttachedReadOnly(
            "FocusedByKeyboard",
            typeof(bool),
            typeof(Chrome),
            new FrameworkPropertyMetadata(false));

    /// <summary>
    /// O foco está aqui e chegou pelo teclado: é quando o anel precisa aparecer.
    /// <para>
    /// <c>IsKeyboardFocused</c> não serve, apesar do nome: ele diz quem recebe as teclas, e um
    /// clique de mouse também dá isso. Com ele, todo botão clicado ficava com o anel aceso.
    /// </para>
    /// </summary>
    public static readonly DependencyProperty FocusedByKeyboardProperty = FocusedByKeyboardKey.DependencyProperty;

    static Chrome()
    {
        EventManager.RegisterClassHandler(typeof(Control), Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnGotFocus));
        EventManager.RegisterClassHandler(typeof(Control), Keyboard.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnLostFocus));
    }

    public static Geometry? GetIcon(DependencyObject element) => (Geometry?)element.GetValue(IconProperty);

    public static void SetIcon(DependencyObject element, Geometry? value) => element.SetValue(IconProperty, value);

    public static double GetIconSize(DependencyObject element) => (double)element.GetValue(IconSizeProperty);

    public static void SetIconSize(DependencyObject element, double value) => element.SetValue(IconSizeProperty, value);

    public static Brush? GetStateBrush(DependencyObject element) => (Brush?)element.GetValue(StateBrushProperty);

    public static void SetStateBrush(DependencyObject element, Brush? value) => element.SetValue(StateBrushProperty, value);

    public static bool GetFocusedByKeyboard(DependencyObject element) => (bool)element.GetValue(FocusedByKeyboardProperty);

    // Os dois eventos sobem pela arvore, e o tratador de classe roda em cada controle do
    // caminho: so interessa o que ganhou ou perdeu o foco, e nao os pais dele.
    private static void OnGotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is Control control && ReferenceEquals(control, e.NewFocus))
        {
            control.SetValue(FocusedByKeyboardKey, InputManager.Current.MostRecentInputDevice is KeyboardDevice);
        }
    }

    private static void OnLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is Control control && ReferenceEquals(control, e.OldFocus))
        {
            control.ClearValue(FocusedByKeyboardKey);
        }
    }
}
