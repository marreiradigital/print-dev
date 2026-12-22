namespace PrintDev.Core.Configuration;

/// <summary>
/// Traz um arquivo de configurações antigo para o esquema atual.
/// <para>
/// Uma versão por degrau, sempre em cadeia: um arquivo da primeira passa por todas até a
/// de hoje.
/// </para>
/// </summary>
public static class SettingsMigrator
{
    /// <summary>Aplica as migrações necessárias, em cadeia.</summary>
    /// <param name="settings">Configurações lidas do arquivo.</param>
    /// <param name="migrated">
    /// <see langword="true"/> quando algo mudou e vale regravar o arquivo.
    /// </param>
    public static AppSettings Migrate(AppSettings settings, out bool migrated)
    {
        ArgumentNullException.ThrowIfNull(settings);

        migrated = false;
        AppSettings current = settings;

        // Arquivo de uma versao FUTURA: nao rebaixar nem apagar nada. As chaves
        // desconhecidas ja estao guardadas em Extras e voltam intactas na regravacao.
        if (current.SchemaVersion > AppSettings.CurrentSchemaVersion)
        {
            return current;
        }

        // Versao ausente ou zero: arquivo escrito a mao. Assume a versao 1 e segue.
        if (current.SchemaVersion < 1)
        {
            current = current with { SchemaVersion = 1 };
            migrated = true;
        }

        if (current.SchemaVersion == 1)
        {
            current = From1To2(current);
            migrated = true;
        }

        return current;
    }

    /// <summary>
    /// Desliga "publicar também como HTML", que até a 0.1.6 existia no painel e nenhum código
    /// lia. Quem o ligou não viu efeito e pode tê-lo esquecido ligado; passando a valer
    /// sozinho numa atualização automática, o <c>Ctrl+V</c> dessa pessoa começaria a colar
    /// imagem quebrada em campo de texto rico, sem ela ter mexido em nada.
    /// <para>
    /// As outras opções que passaram a valer na mesma versão ficam como estão: elas fazem
    /// exatamente o que o rótulo diz.
    /// </para>
    /// </summary>
    private static AppSettings From1To2(AppSettings settings) => settings with
    {
        SchemaVersion = 2,
        Clipboard = settings.Clipboard with { IncludeHtml = false },
    };
}
