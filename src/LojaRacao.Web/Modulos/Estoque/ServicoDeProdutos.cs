using LojaRacao.Web.Dados;
using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace LojaRacao.Web.Modulos.Estoque;

/// <summary>Dados do cadastro, como a pessoa digita: mínimo e peso em unidades ou quilos.</summary>
public record DadosDoProduto(
    string Nome, string Categoria, string Unidade, decimal Preco, decimal Minimo, decimal? PesoKg, long? GranelId, bool Ativo);

public class ServicoDeProdutos(LojaContexto db, LojaAtual atual, Auditor auditor)
{
    private static readonly string[] CategoriasIniciais = ["Cães", "Gatos", "Aves", "Higiene", "Acessórios"];

    public Task<List<Produto>> AtivosAsync() =>
        db.Produtos.AsNoTracking().Where(p => p.Ativo).OrderBy(p => p.Nome).ToListAsync();

    /// <summary>Nulo quando não existe ou é de outra loja.</summary>
    public Task<Produto?> ObterAsync(long id) => db.Produtos.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id);

    public async Task<List<string>> CategoriasAsync() =>
        [.. (await db.Produtos.Select(p => p.Categoria).Distinct().ToListAsync())
            .Union(CategoriasIniciais, StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCulture)];

    public async Task<Resultado> CriarAsync(DadosDoProduto dados) => (await db.EmTransacaoAsync(async () =>
    {
        var produto = new Produto { Nome = "", Categoria = "", Unidade = dados.Unidade };
        if (dados.Unidade is not (Unidades.Unidade or Unidades.Quilo))
            return Resultado.Falha("Escolha se o produto é vendido por unidade ou por quilo.");
        if (await PreencherAsync(produto, dados) is { } erro) return Resultado.Falha(erro);

        db.Produtos.Add(produto);
        await db.SaveChangesAsync();
        auditor.Registrar("Cadastrou produto", "produto", produto.Id, depois: Resumo(produto));
        return Resultado.Sucesso;
    }))!;

    /// <summary>A unidade não muda depois do cadastro: os saldos e movimentos antigos perderiam o sentido.</summary>
    public Task<Resultado?> AlterarAsync(long id, DadosDoProduto dados) => db.EmTransacaoAsync(async () =>
    {
        var produto = await db.Produtos
            .FromSql($"SELECT * FROM produto WHERE loja_id = {atual.Id} AND id = {id} FOR NO KEY UPDATE").SingleOrDefaultAsync();
        if (produto is null) return null;

        var antes = Resumo(produto);
        if (await PreencherAsync(produto, dados) is { } erro) return Resultado.Falha(erro);
        auditor.Registrar("Alterou produto", "produto", id, antes, Resumo(produto));
        return Resultado.Sucesso;
    });

    private async Task<string?> PreencherAsync(Produto produto, DadosDoProduto dados)
    {
        if (string.IsNullOrWhiteSpace(dados.Nome)) return "Informe o nome.";
        if (string.IsNullOrWhiteSpace(dados.Categoria)) return "Informe a categoria.";
        if (dados.Preco <= 0 || !Medida.EhDinheiro(dados.Preco)) return "Informe um preço maior que zero, com até duas casas depois da vírgula.";
        if (Medida.Guardar(dados.Minimo, produto.Unidade) is not { } minimo)
            return produto.Unidade == Unidades.Quilo
                ? "Confira o estoque mínimo em quilos, com até três casas depois da vírgula."
                : "O estoque mínimo deste produto é em unidades inteiras.";

        // Peso e granel só fazem sentido em embalagem fechada.
        int? peso = null;
        long? granel = null;
        if (produto.Unidade == Unidades.Unidade)
        {
            if (dados.PesoKg is { } kg)
            {
                peso = Medida.Guardar(kg, Unidades.Quilo);
                if (peso is null or 0) return "Confira o peso da embalagem em quilos, com até três casas depois da vírgula.";
            }
            if (dados.GranelId is { } id)
            {
                if (peso is null) return "Informe o peso da embalagem para poder abrir o saco.";
                if (id != produto.GranelId
                    && !await db.Produtos.AnyAsync(p => p.Id == id && p.Unidade == Unidades.Quilo && p.Ativo))
                    return "Escolha um produto a granel da lista.";
                granel = id;
            }
        }

        // Aproveita a grafia que a loja já usa, para "caes" e "Cães" não virarem duas categorias na venda.
        var categoria = dados.Categoria.Trim();
        categoria = (await CategoriasAsync()).Find(c => MesmoTexto(c, categoria)) ?? categoria;

        produto.Nome = dados.Nome.Trim();
        produto.Categoria = categoria;
        produto.Preco = dados.Preco;
        produto.Minimo = minimo;
        produto.PesoG = peso;
        produto.GranelId = granel;
        produto.Ativo = dados.Ativo;
        return null;
    }

    private static bool MesmoTexto(string a, string b) =>
        string.Compare(a, b, System.Globalization.CultureInfo.GetCultureInfo("pt-BR"),
            System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) == 0;

    private static object Resumo(Produto p) =>
        new { p.Nome, p.Categoria, p.Unidade, p.Preco, p.Minimo, p.PesoG, p.GranelId, p.Ativo };
}
