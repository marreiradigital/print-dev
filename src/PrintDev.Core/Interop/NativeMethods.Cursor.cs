using System.Runtime.InteropServices;

namespace PrintDev.Core.Interop;

/// <summary>Assinaturas usadas para desenhar o ponteiro do mouse na captura.</summary>
internal static partial class NativeMethods
{
    /// <summary>O ponteiro está visível.</summary>
    internal const int CURSOR_SHOWING = 0x00000001;

    /// <summary>Desenha imagem e máscara, como o Windows faz na tela.</summary>
    internal const int DI_NORMAL = 0x0003;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetCursorInfo(ref CURSORINFO info);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetIconInfo(IntPtr icon, out ICONINFO info);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DrawIconEx(
        IntPtr hdc, int left, int top, IntPtr icon, int width, int height, uint step, IntPtr brush, int flags);
}

/// <summary>O ponteiro como está agora: visível ou não, qual desenho e onde.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct CURSORINFO
{
    /// <summary>Tamanho da estrutura. O Windows recusa a chamada se estiver errado.</summary>
    public int Size;

    public int Flags;
    public IntPtr Cursor;
    public POINT Position;
}

/// <summary>
/// O que há dentro de um ícone ou ponteiro. Os dois bitmaps são <b>cópias</b> criadas pela
/// chamada, e quem chamou precisa apagá-los.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ICONINFO
{
    [MarshalAs(UnmanagedType.Bool)]
    public bool IsIcon;

    public int HotspotX;
    public int HotspotY;
    public IntPtr Mask;
    public IntPtr Color;
}
