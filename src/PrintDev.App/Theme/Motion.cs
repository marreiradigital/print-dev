using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace PrintDev.Theme;

/// <summary>
/// O movimento da interface: durações, curva e a decisão de mover ou não.
/// <para>
/// Fonte única para as animações iniciadas em código. As de dentro de um
/// <c>Storyboard</c> num template repetem os números à mão, porque a árvore de tempo de um
/// template precisa ser congelável e não aceita recurso dinâmico. A exceção é o que anda de
/// um lugar a outro, que usa <see cref="Travel"/>.
/// </para>
/// <para>
/// A regra é a mesma em toda parte: <b>entrar desacelera, sair é mais rápido que entrar</b>,
/// e nada passa de um quarto de segundo. Quem captura a tela está no meio de outra coisa;
/// animação longa, aqui, é espera.
/// </para>
/// </summary>
public static class Motion
{
    /// <summary>Resposta a um gesto: passar o mouse, apertar.</summary>
    public static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(120);

    /// <summary>Algo que aparece ou muda de lugar.</summary>
    public static readonly TimeSpan Enter = TimeSpan.FromMilliseconds(220);

    /// <summary>Algo que sai de cena.</summary>
    public static readonly TimeSpan Exit = TimeSpan.FromMilliseconds(140);

    /// <summary>Sai rápido e chega devagar, como tudo que tem peso. Nunca linear.</summary>
    public static IEasingFunction Decelerate { get; } = Frozen(new QuinticEase { EasingMode = EasingMode.EaseOut });

    /// <summary>
    /// Se a interface pode se mover.
    /// <para>
    /// Segue <i>Efeitos de animação</i> das configurações de acessibilidade do Windows. Quem
    /// desligou aquilo costuma ter um motivo físico para isso, e o programa não tem por que
    /// perguntar de novo.
    /// </para>
    /// </summary>
    public static bool Enabled => SystemParameters.ClientAreaAnimation;

    /// <summary>
    /// Duração de um deslocamento dentro de um template. Sem movimento permitido é zero, e a
    /// peça aparece já no lugar.
    /// <para>
    /// O template a lê uma vez, ao ser montado: mudar a opção do Windows vale para estas
    /// peças na próxima vez que o programa abrir. As transições que só mudam a opacidade
    /// continuam: o que faz mal a quem desliga as animações é o que se desloca.
    /// </para>
    /// </summary>
    public static Duration Travel => Enabled ? TimeSpan.FromMilliseconds(180) : TimeSpan.Zero;

    /// <summary>
    /// Leva uma propriedade até um valor. Sem movimento permitido, ela assume o valor na
    /// hora — e <paramref name="done"/> roda do mesmo jeito, para quem fecha uma janela no
    /// fim da animação não ficar com ela aberta.
    /// </summary>
    /// <param name="target">Elemento, transformação ou pincel não congelado.</param>
    /// <param name="property">A propriedade, sempre um número.</param>
    /// <param name="to">O valor de chegada.</param>
    /// <param name="duration">Quanto dura.</param>
    /// <param name="from">De onde partir. Nulo parte do valor de agora, mesmo no meio de outra animação.</param>
    /// <param name="done">Chamado ao chegar.</param>
    public static void Animate(
        IAnimatable target,
        DependencyProperty property,
        double to,
        TimeSpan duration,
        double? from = null,
        Action? done = null)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (!Enabled)
        {
            target.BeginAnimation(property, null);
            ((DependencyObject)target).SetValue(property, to);
            done?.Invoke();
            return;
        }

        var animation = new DoubleAnimation
        {
            From = from,
            To = to,
            Duration = duration,
            EasingFunction = Decelerate,
        };

        if (done is not null)
        {
            animation.Completed += (_, _) => done();
        }

        target.BeginAnimation(property, animation);
    }

    private static EasingFunctionBase Frozen(EasingFunctionBase easing)
    {
        easing.Freeze();
        return easing;
    }
}
