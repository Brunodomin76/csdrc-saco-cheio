using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace LojaRacao.Web.Comandos;

/// <summary>Loja, pessoas, marcas e valores inventados, os mesmos do protótipo. Cada parte entra só se ainda faltar.</summary>
public static class DadosFicticios
{
    public const string Gerente = "gerencia.exemplo";

    public static readonly Resultado SoEmDesenvolvimento =
        Resultado.Falha("Os dados fictícios só podem ser carregados no ambiente Development.");

    /// <param name="pedirSenha">Chamada só quando as pessoas ainda não existem.</param>
    public static async Task<Resultado> CarregarAsync(IServiceProvider servicos, IHostEnvironment ambiente, Func<string?> pedirSenha)
    {
        if (!ambiente.IsDevelopment()) return SoEmDesenvolvimento;

        var db = servicos.GetRequiredService<LojaContexto>();
        var atual = servicos.GetRequiredService<LojaAtual>();
        var fezAlgo = false;

        if (await GerenteAsync(db) is null)
        {
            if (pedirSenha() is not { } senha) return Resultado.Falha("As senhas não são iguais. Nada foi criado.");
            var r = await PessoasAsync(servicos, senha);
            if (!r.Ok) return r;
            fezAlgo = true;
        }

        var gerente = (await GerenteAsync(db))!;
        atual.Definir(gerente.LojaId, gerente.Id);
        if (!await db.Produtos.AnyAsync())
        {
            var hoje = await servicos.GetRequiredService<ServicoDaLoja>().HojeAsync();
            await using var transacao = await db.Database.BeginTransactionAsync();
            await ProdutosAsync(db, gerente.Id, hoje, servicos.GetRequiredService<TimeProvider>().GetUtcNow());
            await transacao.CommitAsync();
            fezAlgo = true;
        }
        if (!await db.Clientes.AnyAsync())
        {
            await ClientesAsync(db, await servicos.GetRequiredService<ServicoDaLoja>().HojeAsync());
            fezAlgo = true;
        }
        return fezAlgo ? Resultado.Sucesso : Resultado.Falha("Os dados fictícios já foram carregados neste banco.");
    }

    private static Task<Usuario?> GerenteAsync(LojaContexto db) =>
        db.Users.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(u => u.UserName == Gerente);

    private static async Task<Resultado> PessoasAsync(IServiceProvider servicos, string senha)
    {
        var loja = await servicos.GetRequiredService<ServicoDaLoja>()
            .CriarAsync("Armazém do Bicho", "Gerência de Exemplo", Gerente, senha);
        if (!loja.Ok) return loja;

        var acessos = servicos.GetRequiredService<ServicoDeAcessos>();
        var balcao = await acessos.CriarAsync("Balcão de Exemplo", "balcao.exemplo", Cargos.Balcao, senha);
        if (!balcao.Ok) return balcao;
        return await acessos.CriarAsync("Entregador de Exemplo", "entregador.exemplo", Cargos.Entregador, senha);
    }

    private static async Task ProdutosAsync(LojaContexto db, long usuarioId, DateOnly hoje, DateTimeOffset agora)
    {
        const string un = Unidades.Unidade, kg = Unidades.Quilo;

        // Grava direto, e não pela entrada, porque um dos lotes já nasce vencido para mostrar a pendência.
        async Task<long> Novo(string nome, string categoria, string unidade, decimal preco, decimal custo, int minimo,
            int? pesoG, long? granelId, params (string Codigo, int Dias, int Saldo)[] lotes)
        {
            var produto = new Produto
            {
                Nome = nome, Categoria = categoria, Unidade = unidade, Preco = preco, Minimo = minimo, PesoG = pesoG, GranelId = granelId,
            };
            db.Produtos.Add(produto);
            await db.SaveChangesAsync();
            foreach (var (codigo, dias, saldo) in lotes)
            {
                var lote = new Lote
                {
                    ProdutoId = produto.Id, Codigo = codigo, Validade = hoje.AddDays(dias), Custo = custo, Saldo = saldo, CriadoEm = agora,
                };
                db.Lotes.Add(lote);
                await db.SaveChangesAsync();
                db.MovimentosDeEstoque.Add(new MovimentoDeEstoque
                {
                    LoteId = lote.Id, Tipo = TiposDeMovimento.Entrada, Quantidade = saldo, UsuarioId = usuarioId, CriadoEm = agora,
                });
            }
            await db.SaveChangesAsync();
            return produto.Id;
        }

        var caes = await Novo("Campo Forte cães, a granel", "Cães", kg, 11.50m, 6.27m, 10_000, null, null, ("A114", 38, 8_400));
        var gatos = await Novo("Miau Bom gatos, a granel", "Gatos", kg, 21.90m, 12.10m, 8_000, null, null, ("G070", 12, 5_200));
        var aves = await Novo("Milho e postura, a granel", "Aves", kg, 4.90m, 2.75m, 20_000, null, null, ("P288", 21, 31_000));
        await Novo("Campo Forte cães adultos 15 kg", "Cães", un, 129.90m, 94m, 6, 15_000, caes, ("A114", 38, 4), ("A131", 160, 9));
        await Novo("Miau Bom gatos castrados 10 kg", "Gatos", un, 164.90m, 121m, 4, 10_000, gatos, ("G077", 19, 3));
        await Novo("Filhote Feliz cães 10 kg", "Cães", un, 142m, 103m, 4, 10_000, null, ("F020", 95, 7));
        await Novo("Postura galinhas 20 kg", "Aves", un, 74.90m, 55m, 8, 20_000, aves, ("P300", 26, 14));
        await Novo("Mistura para canário 500 g", "Aves", un, 13.50m, 8.10m, 10, 500, null, ("C09", -3, 4), ("C12", 120, 16));
        await Novo("Sachê gato adulto 85 g", "Gatos", un, 3.50m, 2.05m, 40, 85, null, ("S55", 6, 28), ("S61", 210, 36));
        await Novo("Areia higiênica 4 kg", "Higiene", un, 18.90m, 11.40m, 12, null, null, ("AR3", 700, 22));
        await Novo("Shampoo neutro 500 ml", "Higiene", un, 24.90m, 14.80m, 5, null, null, ("SH1", 400, 8));
        await Novo("Coleira ajustável média", "Acessórios", un, 29.90m, 15.50m, 4, null, null, ("COL1", 3650, 6));
    }

    private static async Task ClientesAsync(LojaContexto db, DateOnly hoje)
    {
        var lojaId = await db.Lojas.Select(l => l.Id).SingleAsync();
        var racoes = await db.Produtos.ToDictionaryAsync(p => p.Nome, p => p.Id);

        void Novo(string nome, string telefone, string endereco, decimal limite,
            params (string Nome, string Especie, string Racao, int ConsumoG, int Dias, int Gramas)[] pets)
        {
            var cliente = new Cliente { LojaId = lojaId, Nome = nome, Telefone = telefone, Endereco = endereco, Limite = limite };
            foreach (var p in pets)
                cliente.Pets.Add(new Pet
                {
                    LojaId = cliente.LojaId, Nome = p.Nome, Especie = p.Especie, ProdutoId = racoes.TryGetValue(p.Racao, out var id) ? id : null,
                    ConsumoGDia = p.ConsumoG, UltimaCompra = hoje.AddDays(p.Dias), UltimaQtdG = p.Gramas,
                });
            db.Clientes.Add(cliente);
        }

        Novo("Marta Queiroz", "(00) 5555-0101", "Rua das Acácias, 120", 300m, ("Thor", "Cão", "Campo Forte cães adultos 15 kg", 430, 0, 15_000));
        Novo("Davi Nogueira", "(00) 5555-0102", "Av. do Mercado, 88, ap. 31", 150m, ("Nina", "Gato", "Miau Bom gatos castrados 10 kg", 65, -152, 10_000));
        Novo("Sítio Boa Vista", "(00) 5555-0103", "Estrada do Açude, km 4", 800m, ("Galinheiro", "Aves", "Postura galinhas 20 kg", 2_400, 0, 80_000));
        Novo("Lia Fontes", "(00) 5555-0104", "Rua do Poço, 15", 0m,
            ("Pipoca", "Cão", "Campo Forte cães, a granel", 180, -9, 2_000), ("Tico", "Pássaro", "Mistura para canário 500 g", 15, -12, 500));
        Novo("Renan Prado", "(00) 5555-0105", "Travessa Sul, 7", 200m, ("Zeca", "Cão", "Filhote Feliz cães 10 kg", 300, 0, 10_000));
        await db.SaveChangesAsync();

        // Dívidas de antes do sistema, sem venda ligada.
        foreach (var (nome, valor, dias) in new[] { ("Davi Nogueira", 86.40m, -4), ("Marta Queiroz", 129.90m, 6) })
            db.Contas.Add(new ContaFinanceira
            {
                Tipo = TiposDeConta.Receber, ClienteId = (await db.Clientes.SingleAsync(c => c.Nome == nome)).Id,
                Descricao = "Saldo anterior", Valor = valor, Vencimento = hoje.AddDays(dias),
            });
        await db.SaveChangesAsync();
    }
}
