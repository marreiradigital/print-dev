using System.Reflection;
using PrintDev.Core.Configuration;
using PrintDev.Core.Hotkeys;

namespace PrintDev.Tests.Hotkeys;

public class HotkeyParserTests
{
    private const uint VkPrintScreen = 0x2C;
    private const uint VkS = 0x53;

    [Fact]
    public void PrtSc_sozinho()
    {
        Assert.True(HotkeyParser.TryParse("PrtSc", out HotkeyDefinition hotkey, out string? erro));

        Assert.Null(erro);
        Assert.Equal(HotkeyModifiers.None, hotkey.Modifiers);
        Assert.Equal(VkPrintScreen, hotkey.VirtualKey);
    }

    [Theory]
    [InlineData("PrtSc")]
    [InlineData("PrintScreen")]
    [InlineData("printscreen")]
    [InlineData("Print")]
    [InlineData("Snapshot")]
    [InlineData("  prtsc  ")]
    public void Aceita_as_grafias_usuais_da_tecla_print_screen(string texto)
    {
        Assert.True(HotkeyParser.TryParse(texto, out HotkeyDefinition hotkey, out _));
        Assert.Equal(VkPrintScreen, hotkey.VirtualKey);
    }

    [Fact]
    public void Modificadores_combinam()
    {
        Assert.True(HotkeyParser.TryParse("Ctrl+Shift+PrtSc", out HotkeyDefinition hotkey, out _));

        Assert.Equal(HotkeyModifiers.Control | HotkeyModifiers.Shift, hotkey.Modifiers);
        Assert.Equal(VkPrintScreen, hotkey.VirtualKey);
    }

    [Theory]
    [InlineData("ctrl+alt+p")]
    [InlineData("CONTROL+ALT+P")]
    [InlineData("Controle + Alt + P")]
    public void Nome_do_modificador_nao_diferencia_maiusculas_nem_espaco(string texto)
    {
        Assert.True(HotkeyParser.TryParse(texto, out HotkeyDefinition hotkey, out _));

        Assert.Equal(HotkeyModifiers.Control | HotkeyModifiers.Alt, hotkey.Modifiers);
        Assert.Equal('P', (char)hotkey.VirtualKey);
    }

    [Fact]
    public void Ida_e_volta_devolve_a_forma_canonica()
    {
        // A ordem de saida e sempre Ctrl, Alt, Shift, Win - independente de como foi
        // escrito. E o que faz o arquivo de configuracoes parar de mudar sozinho.
        Assert.True(HotkeyParser.TryParse("Shift+Win+Alt+Ctrl+F5", out HotkeyDefinition hotkey, out _));

        Assert.Equal("Ctrl+Alt+Shift+Win+F5", HotkeyParser.Format(hotkey));
    }

    [Theory]
    [InlineData("Ctrl+PrtSc")]
    [InlineData("Alt+F4")]
    [InlineData("Ctrl+Shift+V")]
    [InlineData("Alt+Win+Espaco")]
    public void Formatar_o_que_foi_lido_devolve_o_mesmo_texto(string texto)
    {
        Assert.True(HotkeyParser.TryParse(texto, out HotkeyDefinition hotkey, out _));
        Assert.Equal(texto, HotkeyParser.Format(hotkey));
    }

    [Fact]
    public void Vazio_significa_sem_atalho_e_nao_e_erro()
    {
        Assert.True(HotkeyParser.TryParse("", out HotkeyDefinition hotkey, out string? erro));

        Assert.Null(erro);
        Assert.False(hotkey.IsSet);
        Assert.Equal(string.Empty, HotkeyParser.Format(hotkey));
    }

    [Fact]
    public void So_modificador_nao_e_atalho()
    {
        Assert.False(HotkeyParser.TryParse("Ctrl+Shift", out _, out string? erro));
        Assert.Contains("tecla principal", erro);
    }

    [Fact]
    public void Duas_teclas_principais_e_recusado()
    {
        Assert.False(HotkeyParser.TryParse("Ctrl+A+B", out _, out string? erro));
        Assert.Contains("mais de uma tecla", erro);
    }

    [Fact]
    public void Tecla_inexistente_e_recusada_com_o_nome_no_erro()
    {
        Assert.False(HotkeyParser.TryParse("Ctrl+Banana", out _, out string? erro));
        Assert.Contains("Banana", erro);
    }

    [Fact]
    public void Combinacao_reservada_pelo_windows_e_recusada_com_motivo()
    {
        // O Windows nunca entrega Win+Shift+S a aplicacao nenhuma. Recusar aqui, com
        // explicacao, evita o usuario configurar algo que nunca vai funcionar.
        Assert.False(HotkeyParser.TryParse("Win+Shift+S", out _, out string? erro));
        Assert.Contains("Ferramenta de Captura", erro);
    }

    [Theory]
    [InlineData("Win+L")]
    [InlineData("Ctrl+Alt+Delete")]
    [InlineData("Win+Tab")]
    public void As_demais_combinacoes_do_sistema_tambem_sao_recusadas(string texto)
    {
        Assert.False(HotkeyParser.TryParse(texto, out _, out string? erro));
        Assert.False(string.IsNullOrWhiteSpace(erro));
    }

    [Fact]
    public void Shift_mais_S_sozinho_continua_valido()
    {
        // A reserva e da COMBINACAO, nao da tecla: recusar o S inteiro por causa do
        // Win+Shift+S seria tirar do usuario uma tecla perfeitamente utilizavel.
        Assert.True(HotkeyParser.TryParse("Ctrl+Shift+S", out HotkeyDefinition hotkey, out _));
        Assert.Equal(VkS, hotkey.VirtualKey);
    }

    // ==================== Tecla comum sozinha não é atalho global ====================

    [Theory]
    [InlineData("Enter")]
    [InlineData("Espaco")]
    [InlineData("Space")]
    [InlineData("A")]
    [InlineData("5")]
    [InlineData("Esquerda")]
    [InlineData("Baixo")]
    [InlineData("Esc")]
    [InlineData("Tab")]
    [InlineData("Delete")]
    [InlineData("Backspace")]
    [InlineData("Home")]
    [InlineData("PageUp")]
    [InlineData("CapsLock")]
    public void Tecla_comum_sozinha_e_recusada_com_o_motivo(string texto)
    {
        // Atalho global e engolido pelo Windows antes de chegar a qualquer programa: uma
        // tecla de digitacao sozinha tomaria essa tecla de todos os outros.
        Assert.False(HotkeyParser.TryParse(texto, out HotkeyDefinition hotkey, out string? erro));

        Assert.False(hotkey.IsSet);
        Assert.Contains("Ctrl, Alt ou Win", erro);
    }

    [Theory]
    [InlineData("Shift+A")]
    [InlineData("Shift+Enter")]
    [InlineData("Shift+Espaco")]
    [InlineData("Shift+Esquerda")]
    public void So_com_Shift_tambem_nao_basta(string texto)
    {
        // Shift e como se digita a letra maiuscula, e como se seleciona texto com as setas.
        Assert.False(HotkeyParser.TryParse(texto, out _, out string? erro));
        Assert.Contains("Ctrl, Alt ou Win", erro);
    }

    [Theory]
    [InlineData("PrtSc")]
    [InlineData("Pause")]
    [InlineData("Insert")]
    [InlineData("F1")]
    [InlineData("F12")]
    [InlineData("F24")]
    [InlineData("Shift+PrtSc")]
    public void Teclas_que_nao_servem_para_digitar_podem_ir_sozinhas(string texto)
    {
        Assert.True(HotkeyParser.TryParse(texto, out HotkeyDefinition hotkey, out string? erro));

        Assert.Null(erro);
        Assert.True(hotkey.IsSet);
    }

    [Theory]
    [InlineData("Ctrl+A")]
    [InlineData("Alt+Enter")]
    [InlineData("Win+Espaco")]
    [InlineData("Ctrl+Esquerda")]
    [InlineData("Ctrl+Shift+Enter")]
    public void Com_Ctrl_Alt_ou_Win_qualquer_tecla_vale(string texto)
    {
        Assert.True(HotkeyParser.TryParse(texto, out HotkeyDefinition hotkey, out _));
        Assert.True(hotkey.IsSet);
    }

    [Fact]
    public void Os_atalhos_padrao_do_programa_continuam_validos()
    {
        // A regra nova nao pode recusar o que o proprio programa entrega de fabrica, nem dar
        // a mesma combinacao a duas acoes.
        var padrao = new HotkeySettings();
        var vistos = new Dictionary<HotkeyDefinition, string>();

        // Por reflexao: uma lista escrita a mao deixa de fora, sem avisar, o proximo atalho.
        foreach (PropertyInfo atalho in HotkeySettingsProperties.All)
        {
            string texto = (string)atalho.GetValue(padrao)!;

            Assert.True(HotkeyParser.TryParse(texto, out HotkeyDefinition hotkey, out string? erro), $"{texto}: {erro}");
            Assert.True(vistos.TryAdd(hotkey, atalho.Name), $"{atalho.Name} e {vistos.GetValueOrDefault(hotkey)} usam {texto}");
        }
    }

    [Fact]
    public void Toda_acao_tem_um_atalho_nas_configuracoes()
        => Assert.Equal(Enum.GetValues<HotkeyAction>().Length, HotkeySettingsProperties.All.Count);

    [Fact]
    public void Combinacao_reservada_com_modificador_continua_recusada_pelo_motivo_dela()
    {
        // Win+Tab tem modificador: o motivo que o usuario le tem que ser o do Windows, e
        // nao o da regra de modificador.
        Assert.False(HotkeyParser.TryParse("Win+Tab", out _, out string? erro));
        Assert.Contains("visão de tarefas", erro);
    }

    [Fact]
    public void NoRepeat_e_sempre_acrescentado_no_registro()
    {
        // Sem NoRepeat, segurar a tecla abriria um seletor atras do outro.
        HotkeyParser.TryParse("PrtSc", out HotkeyDefinition hotkey, out _);

        Assert.Equal((uint)HotkeyModifiers.NoRepeat, hotkey.ModifiersForRegistration);
        Assert.False(hotkey.Modifiers.HasFlag(HotkeyModifiers.NoRepeat));
    }

    [Theory]
    [InlineData(0x70, "F1")]
    [InlineData(0x87, "F24")]
    [InlineData(0x41, "A")]
    [InlineData(0x39, "9")]
    [InlineData(0x2C, "PrtSc")]
    public void Nome_da_tecla_para_exibicao(uint tecla, string esperado)
    {
        Assert.Equal(esperado, HotkeyParser.NameOf(tecla));
    }

    [Theory]
    [InlineData(HotkeyModifiers.Control, "Ctrl+…")]
    [InlineData(HotkeyModifiers.Control | HotkeyModifiers.Shift, "Ctrl+Shift+…")]
    [InlineData(HotkeyModifiers.Windows | HotkeyModifiers.Alt, "Alt+Win+…")]
    [InlineData(HotkeyModifiers.None, "")]
    public void Atalho_pela_metade_mostra_os_modificadores_na_ordem_canonica(HotkeyModifiers modifiers, string expected)
    {
        // E o que o campo de gravacao mostra enquanto a pessoa ainda segura os
        // modificadores. A ordem e a mesma do atalho completo, para nao trocar de lugar
        // quando a tecla final chega.
        Assert.Equal(expected, HotkeyParser.FormatPartial(modifiers));
    }
}
