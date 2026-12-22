using PrintDev.Core.Screens;

namespace PrintDev.Tests.Screens;

public sealed class CornerStackTests
{
    /// <summary>Área útil de um monitor à direita do principal, com a barra embaixo.</summary>
    private static readonly PixelRect Area = PixelRect.FromBounds(1920, 171, 3286, 891);

    [Fact]
    public void O_primeiro_fica_no_canto_com_a_margem_dos_dois_lados()
    {
        PixelRect only = Assert.Single(CornerStack.Arrange(Area, margin: 24, gap: 8, [(470, 128)]));

        Assert.Equal(Area.Right - 24, only.Right);
        Assert.Equal(Area.Bottom - 24, only.Bottom);
        Assert.Equal((470, 128), (only.Width, only.Height));
    }

    /// <summary>
    /// O defeito que isto conserta: a posição era a altura do próprio aviso vezes o lugar
    /// dele na pilha, e um aviso de duas linhas ficava por cima do vizinho.
    /// </summary>
    [Fact]
    public void Alturas_diferentes_nao_se_sobrepoem_e_mantem_o_mesmo_espaco()
    {
        IReadOnlyList<PixelRect> placed = CornerStack.Arrange(Area, 24, 8, [(470, 148), (470, 128), (470, 168)]);

        for (int i = 1; i < placed.Count; i++)
        {
            Assert.Equal(placed[i - 1].Top - 8, placed[i].Bottom);
        }
    }

    [Fact]
    public void Larguras_diferentes_encostam_na_mesma_borda()
        => Assert.All(CornerStack.Arrange(Area, 24, 8, [(470, 128), (300, 60)]), r => Assert.Equal(Area.Right - 24, r.Right));

    [Fact]
    public void Sem_avisos_nao_ha_lugares()
        => Assert.Empty(CornerStack.Arrange(Area, 24, 8, []));
}
