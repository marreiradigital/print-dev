using System.IO;
using PrintDev.Core.Configuration;
using PrintDev.Core.Infrastructure;

namespace PrintDev.Tests.Configuration;

/// <summary>
/// A atualização chega sozinha e lê o arquivo que a versão anterior deixou. O que muda aqui
/// muda no computador de alguém que não pediu nada.
/// </summary>
public sealed class SettingsMigratorTests
{
    [Fact]
    public void Html_ligado_quando_nao_fazia_nada_volta_desligado()
    {
        AppSettings old = From(1) with { Clipboard = new ClipboardSettings { IncludeHtml = true, IncludeFileDrop = true } };

        AppSettings now = SettingsMigrator.Migrate(old, out bool migrated);

        Assert.True(migrated);
        Assert.False(now.Clipboard.IncludeHtml);
        Assert.Equal(old with { SchemaVersion = 2, Clipboard = old.Clipboard with { IncludeHtml = false } }, now);
    }

    /// <summary>Ligado já na versão em que vale, foi escolha: não se mexe.</summary>
    [Fact]
    public void Html_ligado_na_versao_atual_continua()
    {
        AppSettings chosen = From(2) with { Clipboard = new ClipboardSettings { IncludeHtml = true } };

        Assert.Same(chosen, SettingsMigrator.Migrate(chosen, out bool migrated));
        Assert.False(migrated);
    }

    [Fact]
    public void O_cursor_na_captura_continua_como_estava()
    {
        AppSettings old = From(1) with { Capture = new CaptureSettings { IncludeCursor = true, VeilOpacity = 0.9 } };

        AppSettings now = SettingsMigrator.Migrate(old, out _);

        Assert.Equal(old.Capture, now.Capture);
    }

    [Fact]
    public void Arquivo_de_uma_versao_futura_nao_e_rebaixado()
    {
        AppSettings future = From(99) with { Clipboard = new ClipboardSettings { IncludeHtml = true } };

        Assert.Same(future, SettingsMigrator.Migrate(future, out bool migrated));
        Assert.False(migrated);
    }

    /// <summary>
    /// O caminho inteiro, com um arquivo como a 0.1.6 o deixava: a versão antiga, as duas
    /// chaves que saíram e o atraso em zero.
    /// </summary>
    [Fact]
    public void Arquivo_da_versao_anterior_e_lido_migrado_e_regravado()
    {
        string root = Directory.CreateTempSubdirectory("printdev-migrar-").FullName;

        try
        {
            var paths = new AppPaths(Path.Combine(root, "R"), Path.Combine(root, "L"), Path.Combine(root, "I"));
            paths.EnsureCreated();
            File.WriteAllText(paths.SettingsFile, """
                {
                  "versaoDoSchema": 1,
                  "geral": { "tema": "claro", "mostrarBoasVindas": true },
                  "captura": { "atrasoAntesDeCapturarMs": 0, "incluirCursor": true },
                  "areaDeTransferencia": { "incluirHtml": true, "incluirArquivo": true },
                  "atalhos": { "abrirSeletor": "Ctrl+Alt+PrtSc" },
                  "avancado": { "diasDeLog": 7 }
                }
                """);

            using (var service = new JsonSettingsService(paths, Serilog.Core.Logger.None))
            {
                service.Load();

                Assert.Equal(ThemeMode.Claro, service.Current.General.Theme);
                Assert.True(service.Current.Capture.IncludeCursor);
                Assert.True(service.Current.Clipboard.IncludeFileDrop);
                Assert.False(service.Current.Clipboard.IncludeHtml);
            }

            string written = File.ReadAllText(paths.SettingsFile);
            Assert.Contains("\"versaoDoSchema\": 2", written, StringComparison.Ordinal);
            Assert.DoesNotContain("mostrarBoasVindas", written, StringComparison.Ordinal);
            Assert.DoesNotContain("diasDeLog", written, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static AppSettings From(int version) => new() { SchemaVersion = version };
}
