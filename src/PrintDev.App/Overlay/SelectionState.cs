using System.ComponentModel;
using System.Runtime.CompilerServices;
using PrintDev.Core.Configuration;
using PrintDev.Core.Screens;

namespace PrintDev.Overlay;

/// <summary>
/// O estado do seletor, compartilhado por todas as janelas do overlay.
/// <para>
/// Existe <b>um só</b> destes, e todas as coordenadas aqui estão em <b>pixels físicos do
/// desktop virtual</b>. Cada janela desenha a interseção do retângulo com o próprio
/// monitor, então a moldura corta sozinha na borda da tela e simplesmente não é
/// desenhada nos buracos do desktop. Nenhuma janela é dona do retângulo — é isso que faz
/// arrastar de um monitor para o outro funcionar sem nenhum caso especial.
/// </para>
/// </summary>
public sealed class SelectionState : INotifyPropertyChanged
{
    private PixelRect _selection;
    private PixelRect _hoveredWindow;
    private (int X, int Y) _cursor;
    private bool _isDragging;
    private bool _hasSelection;
    private CaptureMode _mode = CaptureMode.Regiao;
    private int _magnifierZoom = 10;
    private bool _showMagnifier = true;
    private bool _showHints = true;
    private bool _pickingColor;
    private bool _adjusting;
    private bool _actionsAllowed;
    private bool _cloudAllowed = true;
    private double _veilOpacity = 0.55;
    private bool _showCrosshair = true;
    private bool _showDimensions = true;

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Disparado quando qualquer coisa que afeta o desenho muda.</summary>
    public event EventHandler? VisualChanged;

    /// <summary>Retângulo selecionado, em pixels físicos.</summary>
    public PixelRect Selection
    {
        get => _selection;
        set => Set(ref _selection, value);
    }

    /// <summary>Retângulo da janela sob o cursor, no modo Janela.</summary>
    public PixelRect HoveredWindow
    {
        get => _hoveredWindow;
        set => Set(ref _hoveredWindow, value);
    }

    /// <summary>Posição do cursor, em pixels físicos.</summary>
    public (int X, int Y) Cursor
    {
        get => _cursor;
        set => Set(ref _cursor, value);
    }

    /// <summary>Verdadeiro enquanto o botão do mouse está pressionado arrastando.</summary>
    public bool IsDragging
    {
        get => _isDragging;
        set => Set(ref _isDragging, value);
    }

    /// <summary>Verdadeiro quando já existe um retângulo escolhido.</summary>
    public bool HasSelection
    {
        get => _hasSelection;
        set => Set(ref _hasSelection, value);
    }

    /// <summary>Modo de seleção em vigor.</summary>
    public CaptureMode Mode
    {
        get => _mode;
        set => Set(ref _mode, value);
    }

    /// <summary>Ampliação da lupa.</summary>
    public int MagnifierZoom
    {
        get => _magnifierZoom;
        set => Set(ref _magnifierZoom, Math.Clamp(value, 2, 32));
    }

    /// <summary>Se a lupa aparece.</summary>
    public bool ShowMagnifier
    {
        get => _showMagnifier;
        set => Set(ref _showMagnifier, value);
    }

    /// <summary>Quanto a tela escurece em volta da seleção, de zero a um.</summary>
    public double VeilOpacity
    {
        get => _veilOpacity;
        set => Set(ref _veilOpacity, Math.Clamp(value, 0, 0.95));
    }

    /// <summary>Se as linhas-guia de ponta a ponta aparecem enquanto a pessoa mira.</summary>
    public bool ShowCrosshair
    {
        get => _showCrosshair;
        set => Set(ref _showCrosshair, value);
    }

    /// <summary>Se o selo com largura e altura acompanha a seleção.</summary>
    public bool ShowDimensions
    {
        get => _showDimensions;
        set => Set(ref _showDimensions, value);
    }

    /// <summary>
    /// Modo conta-gotas: sem véu e sem seleção, só a lupa. O véu falsearia justamente o
    /// que se está tentando medir — a cor real do pixel.
    /// </summary>
    public bool PickingColor
    {
        get => _pickingColor;
        set => Set(ref _pickingColor, value);
    }

    /// <summary>
    /// Modo de ajuste: a seleção ficou na tela depois de soltar o mouse com Shift, com
    /// alças para mover e redimensionar, e só é capturada ao confirmar.
    /// </summary>
    public bool Adjusting
    {
        get => _adjusting;
        set => Set(ref _adjusting, value);
    }

    /// <summary>
    /// Se a barra de ações (Copiar, Anotar, Fixar, Texto, Nuvem) vale nesta abertura. No
    /// reconhecimento de texto ela não aparece: o destino já foi escolhido pelo atalho.
    /// </summary>
    public bool ActionsAllowed
    {
        get => _actionsAllowed;
        set => Set(ref _actionsAllowed, value);
    }

    /// <summary>Se a barra de ações oferece o envio para a nuvem.</summary>
    public bool CloudAllowed
    {
        get => _cloudAllowed;
        set => Set(ref _cloudAllowed, value);
    }

    /// <summary>A barra de ações está na tela agora.</summary>
    public bool ShowsActionBar => Adjusting && ActionsAllowed && HasSelection && !IsDragging;

    /// <summary>Se a faixa de dicas de teclado aparece.</summary>
    public bool ShowHints
    {
        get => _showHints;
        set => Set(ref _showHints, value);
    }

    /// <summary>
    /// O retângulo que seria capturado agora — o selecionado, ou o destacado pelo modo
    /// em vigor quando ainda não há seleção.
    /// </summary>
    public PixelRect Effective => HasSelection ? Selection : HoveredWindow;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? property = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));

        // Um evento so para redesenhar: as janelas nao precisam saber QUAL propriedade
        // mudou, e assinar uma por uma seria ruido puro.
        VisualChanged?.Invoke(this, EventArgs.Empty);
    }
}
