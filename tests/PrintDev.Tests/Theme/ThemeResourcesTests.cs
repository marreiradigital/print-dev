using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace PrintDev.Tests.Theme;

/// <summary>
/// Confere os dicionários do tema lendo os arquivos, sem abrir janela.
/// <para>
/// Recurso é referenciado por <b>texto</b>, e o compilador não confere nenhum: chave
/// escrita errada só aparece quando a tela abre, e às vezes nem aí — um
/// <c>DynamicResource</c> que não existe é ignorado em silêncio e a cor simplesmente não
/// vem.
/// </para>
/// </summary>
public sealed partial class ThemeResourcesTests
{
    private static readonly string App = Path.Combine(RepositoryRoot(), "src", "PrintDev.App");

    [Fact]
    public void Os_dois_temas_declaram_as_mesmas_chaves()
    {
        SortedSet<string> dark = Keys(Path.Combine(App, "Theme", "Tokens.Dark.xaml"));
        SortedSet<string> light = Keys(Path.Combine(App, "Theme", "Tokens.Light.xaml"));

        Assert.Equal(dark, light);
    }

    [Fact]
    public void Toda_chave_usada_existe()
    {
        HashSet<string> shared = [.. ThemeFiles().Append(Path.Combine(App, "App.xaml")).SelectMany(Keys)];

        List<string> missing =
        [
            .. from file in Sources()
               let own = file.EndsWith(".xaml", StringComparison.Ordinal) ? Keys(file) : []
               from key in References(file)
               where !shared.Contains(key) && !own.Contains(key)
               select $"{Path.GetFileName(file)}: {key}",
        ];

        Assert.Empty(missing);
    }

    /// <summary>
    /// Os arquivos de <c>Theme/Controls</c> são carregados antes de o conjunto entrar no
    /// aplicativo, e um não enxerga o outro por <c>StaticResource</c>. Compila, e lança
    /// exceção na primeira vez que o template é montado.
    /// </summary>
    [Fact]
    public void Dicionario_de_controles_nao_usa_StaticResource_de_um_irmao()
    {
        string[] siblings = Directory.GetFiles(Path.Combine(App, "Theme", "Controls"), "*.xaml");

        List<string> crossed =
        [
            .. from file in siblings
               let own = Keys(file)
               let others = siblings.Where(s => s != file).SelectMany(Keys).ToHashSet()
               from Match match in StaticReference().Matches(File.ReadAllText(file))
               let key = match.Groups[1].Value
               where !own.Contains(key) && others.Contains(key)
               select $"{Path.GetFileName(file)}: {key} (use DynamicResource)",
        ];

        Assert.Empty(crossed);
    }

    /// <summary>
    /// Com a tecla de acesso ligada, o WPF tira o primeiro "_" do texto e sublinha a letra
    /// seguinte: <c>PrintDev_2026.png</c> aparecia no menu como <c>PrintDev2026.png</c>. O
    /// programa não usa tecla de acesso em lugar nenhum.
    /// </summary>
    [Fact]
    public void Nenhum_modelo_come_o_sublinhado_dos_nomes()
        => Assert.DoesNotContain(ThemeFiles(), file => File.ReadAllText(file).Contains("RecognizesAccessKey=\"True\"", StringComparison.Ordinal));

    /// <summary>
    /// O anel mostra onde o teclado está. Ligado a <c>IsKeyboardFocused</c> ele acende também
    /// com o clique do mouse e fica aceso: o nome engana, a propriedade só diz quem recebe as
    /// teclas. Quem sabe a diferença é <c>Chrome.FocusedByKeyboard</c>.
    /// </summary>
    [Fact]
    public void Anel_de_foco_so_acende_pelo_teclado()
    {
        List<string> wrong =
        [
            .. from file in Sources().Concat(ThemeFiles())
               where RingOnAnyFocus().IsMatch(File.ReadAllText(file))
               select Path.GetFileName(file),
        ];

        Assert.Empty(wrong);
    }

    /// <summary>
    /// Token declarado e não usado é pior que número solto: finge uma regra que o código
    /// não segue.
    /// </summary>
    [Fact]
    public void Nenhum_token_sobra_sem_uso()
    {
        HashSet<string> used = [.. Sources().Concat(ThemeFiles()).SelectMany(References)];

        List<string> dead =
        [
            .. from file in ThemeFiles()
               from key in Keys(file)
               where !used.Contains(key)
               select $"{Path.GetFileName(file)}: {key}",
        ];

        Assert.True(dead.Count == 0, "Sem uso: " + string.Join(", ", dead));
    }

    private static IEnumerable<string> ThemeFiles()
        => Directory.EnumerateFiles(Path.Combine(App, "Theme"), "*.xaml", SearchOption.AllDirectories);

    private static IEnumerable<string> Sources()
        => new[] { "*.xaml", "*.cs" }
            .SelectMany(p => Directory.EnumerateFiles(App, p, SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    private static SortedSet<string> Keys(string file)
        => new(KeyDeclaration().Matches(File.ReadAllText(file)).Select(m => m.Groups[1].Value), StringComparer.Ordinal);

    private static IEnumerable<string> References(string file)
    {
        string text = File.ReadAllText(file);
        Regex pattern = file.EndsWith(".xaml", StringComparison.Ordinal) ? AnyReference() : CodeReference();
        return pattern.Matches(text).Select(m => m.Groups[1].Value);
    }

    private static string RepositoryRoot([CallerFilePath] string here = "")
    {
        DirectoryInfo? folder = new FileInfo(here).Directory;

        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "PrintDev.sln")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new DirectoryNotFoundException("Não achei a raiz do repositório.");
    }

    // Chave de texto; as de {x:Static} e {x:Type} nao tem nome para conferir.
    [GeneratedRegex("x:Key=\"([^\"{]+)\"")]
    private static partial Regex KeyDeclaration();

    [GeneratedRegex(@"\{(?:Static|Dynamic)Resource ([^}\s]+)\}")]
    private static partial Regex AnyReference();

    [GeneratedRegex(@"\{StaticResource ([^}\s]+)\}")]
    private static partial Regex StaticReference();

    [GeneratedRegex(@"Property=""Is(?:Keyboard)?Focus(?:ed|Within)"" Value=""True"">\s*<Setter TargetName=""Ring""")]
    private static partial Regex RingOnAnyFocus();

    // No codigo as chaves aparecem como texto, e todas seguem o formato Grupo.Nome.
    [GeneratedRegex("\"((?:Brush|Color|Type|Font|Icon|Button|Input|Toggle|Scroll|Shadow|Nav|Pad|Gap|Size|Radius|Row|Preview)\\.[A-Za-z0-9.]+)\"")]
    private static partial Regex CodeReference();
}
