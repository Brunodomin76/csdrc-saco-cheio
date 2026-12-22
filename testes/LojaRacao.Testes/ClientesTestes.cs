using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Caixa;
using LojaRacao.Web.Modulos.Clientes;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Modulos.Entregas;
using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Modulos.Financeiro;
using LojaRacao.Web.Modulos.Vendas;
using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LojaRacao.Testes;

public abstract class ComClientes(Site site) : ComVendas(site)
{
    protected Task<T> Clientes<T>(Conta c, Func<ServicoDeClientes, Task<T>> acao) =>
        Site.NaLoja(c.LojaId, s => acao(s.GetRequiredService<ServicoDeClientes>()), c.Id);

    protected Task<T> Entregas<T>(Conta c, Func<ServicoDeEntregas, Task<T>> acao) =>
        Site.NaLoja(c.LojaId, s => acao(s.GetRequiredService<ServicoDeEntregas>()), c.Id);

    protected Task<Resultado?> Receber(Conta c, long cliente, long conta, string meio = Meios.Dinheiro) =>
        Site.NaLoja(c.LojaId, s => s.GetRequiredService<ServicoDeContas>().ReceberAsync(cliente, conta, meio), c.Id);

    protected Task<DateOnly> Hoje(Conta c) => Site.NaLoja(c.LojaId, s => s.GetRequiredService<ServicoDaLoja>().HojeAsync());

    protected async Task<long> Cliente(Conta c, decimal limite = 0, string? endereco = "Rua de Exemplo, 1", string? nome = null)
    {
        var (id, erro) = await Clientes(c, x => x.CriarAsync(new(nome ?? Site.Unico("Cliente "), "(00) 5555-0199", endereco, limite, true)));
        Assert.Null(erro);
        return id!.Value;
    }

    protected Task<(VendaConcluida? Venda, string? Erro)> VenderPara(
        Conta c, long? cliente, long produto, string pagamento, bool entregar = false, int quantidade = 1, decimal desconto = 0, bool gerencia = false) =>
        Vendas(c, v => v.ConcluirAsync(new(Guid.NewGuid(), [new(produto, quantidade)], desconto, pagamento, cliente, entregar), gerencia));

    protected async Task<long> VenderParaOk(Conta c, long cliente, long produto, string pagamento, bool entregar = false, int quantidade = 1)
    {
        var (venda, erro) = await VenderPara(c, cliente, produto, pagamento, entregar, quantidade);
        Assert.Null(erro);
        return venda!.Id;
    }

    protected Task<long> CriarDivida(Conta c, long cliente, decimal valor) => Site.NoBanco(c.LojaId, async db =>
    {
        var conta = new ContaFinanceira { Tipo = TiposDeConta.Receber, ClienteId = cliente, Descricao = "Saldo anterior", Valor = valor, Vencimento = new(2026, 1, 1) };
        db.Contas.Add(conta);
        await db.SaveChangesAsync();
        return conta.Id;
    });

    protected Task<ContaFinanceira> ContaDa(Conta c, long venda) => Site.NoBanco(c.LojaId, db => db.Contas.AsNoTracking().SingleAsync(x => x.VendaId == venda));
    protected Task<Entrega> EntregaDa(Conta c, long venda) => Site.NoBanco(c.LojaId, db => db.Entregas.AsNoTracking().SingleAsync(x => x.VendaId == venda));

    protected Task<Dictionary<string, decimal>> NoCaixa(Conta c) => Site.NoBanco(c.LojaId,
        db => db.MovimentosDeCaixa.GroupBy(m => m.Meio).Select(g => new { g.Key, Soma = g.Sum(m => m.Valor) }).ToDictionaryAsync(g => g.Key, g => g.Soma));
}

/// <summary>Regras F1 a F4.</summary>
public class FiadoTestes(Site site) : ComClientes(site)
{
    [Fact]
    public async Task T10_Divida_mais_venda_nao_passa_do_limite()
    {
        var c = await LojaAberta();
        var cliente = await Cliente(c, 150m);
        await CriarDivida(c, cliente, 86.40m);
        var (caro, cabe) = (await Produto(c, 63.61m, 1), await Produto(c, 63.60m, 1));
        Assert.Contains("Disponível: R$ 63,60", (await VenderPara(c, cliente, caro, Pagamentos.Fiado)).Erro!.Replace('\u00a0', ' '));
        Assert.Equal(1, await Saldo(c, caro));
        await VenderParaOk(c, cliente, cabe, Pagamentos.Fiado);
        Assert.Equal(150m, (await Clientes(c, x => x.ObterAsync(cliente)))!.Deve);
        await Conferir(c);
    }

    [Fact]
    public async Task T16_Vendas_no_fiado_simultaneas_nao_passam_juntas_do_limite()
    {
        var c = await LojaAberta();
        // Um produto por venda: com o mesmo, o bloqueio dos lotes já faria uma esperar a outra.
        long[] produtos = [await Produto(c, 60m, 10), await Produto(c, 60m, 10), await Produto(c, 60m, 10), await Produto(c, 60m, 10)];
        for (var rodada = 0; rodada < 5; rodada++)
        {
            var cliente = await Cliente(c, 100m);
            var r = await Task.WhenAll(produtos.Select(p => VenderPara(c, cliente, p, Pagamentos.Fiado)));
            Assert.Single(r, x => x.Venda is not null);
            Assert.All(r.Where(x => x.Venda is null), x => Assert.Contains("Passa do limite", x.Erro));
        }
        Assert.Equal(5, await Site.NoBanco(c.LojaId, db => db.Contas.CountAsync()));
        await Conferir(c);
    }

    [Fact]
    public async Task F1_Exige_cliente_ativo_e_com_limite()
    {
        var (c, outra) = (await LojaAberta(), await Site.CriarLoja());
        var p = await Produto(c, 10m, 5);
        var semLimite = await Cliente(c);
        Assert.Contains("Escolha o cliente", (await VenderPara(c, null, p, Pagamentos.Fiado)).Erro);
        Assert.Contains("não tem limite", (await VenderPara(c, semLimite, p, Pagamentos.Fiado)).Erro);
        Assert.Contains("não está mais disponível", (await VenderPara(c, await Cliente(outra, 500m), p, Pagamentos.Fiado)).Erro);
        var desativado = await Cliente(c, 500m);
        await Clientes(c, x => x.AlterarAsync(desativado, new("Fulano", null, null, 500m, false)));
        Assert.Contains("não está mais disponível", (await VenderPara(c, desativado, p, Pagamentos.Fiado)).Erro);
        Assert.Equal(5, await Saldo(c, p));
    }

    [Fact]
    public async Task F2_F3_Conta_vence_no_prazo_da_loja_e_o_recebimento_entra_no_caixa_uma_vez()
    {
        var c = await LojaAberta();
        await Site.NoBanco(c.LojaId, db => db.Lojas.ExecuteUpdateAsync(s => s.SetProperty(l => l.PrazoFiadoDias, 45)));
        var cliente = await Cliente(c, 100m);
        var venda = await VenderParaOk(c, cliente, await Produto(c, 40m, 1), Pagamentos.Fiado);
        var conta = await ContaDa(c, venda);
        Assert.Equal((40m, (await Hoje(c)).AddDays(45)), (conta.Valor, conta.Vencimento));
        Assert.Empty(await NoCaixa(c));

        Assert.Contains("Escolha como", (await Receber(c, cliente, conta.Id, "fiado"))!.Erro);
        var r = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Receber(c, cliente, conta.Id, Meios.Pix)));
        Assert.Single(r, x => x!.Ok);
        Assert.Equal(new() { [Meios.Pix] = 40m }, await NoCaixa(c));
        Assert.Equal(0m, (await Clientes(c, x => x.ObterAsync(cliente)))!.Deve);
        await Conferir(c);
    }

    [Fact]
    public async Task Receber_exige_caixa_aberto_cliente_certo_e_a_mesma_loja()
    {
        var c = await Site.CriarLoja();
        var (cliente, outro) = (await Cliente(c, 100m), await Cliente(c, 100m));
        var conta = await CriarDivida(c, cliente, 20m);
        Assert.Equal(ServicoDeCaixa.Fechado, (await Receber(c, cliente, conta))!.Erro);
        Assert.Null(await Receber(c, outro, conta));
        Assert.Null(await Receber(await LojaAberta(), cliente, conta));
        Assert.Equal(20m, (await Clientes(c, x => x.ObterAsync(cliente)))!.Deve);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(Meios.Dinheiro)]
    [InlineData(Meios.Pix)]
    public async Task V8_Estorno_do_fiado_cancela_a_conta_ou_devolve_o_que_foi_recebido(string? recebidoEm)
    {
        var c = await LojaAberta(5m);
        var (cliente, p) = (await Cliente(c, 100m), await Produto(c, 40m, 1));
        var venda = await VenderParaOk(c, cliente, p, Pagamentos.Fiado);
        var conta = (await ContaDa(c, venda)).Id;
        if (recebidoEm is not null) Assert.Null((await Receber(c, cliente, conta, recebidoEm))!.Erro);

        Assert.Null((await Vendas(c, v => v.EstornarAsync(venda, Motivo)))!.Erro);
        Assert.Equal((5m, 1), (await Esperado(c), await Saldo(c, p)));
        Assert.All(await NoCaixa(c), m => Assert.Equal(0m, m.Value));
        Assert.Equal(recebidoEm is null, (await ContaDa(c, venda)).CanceladaEm is not null);
        Assert.Equal(0m, (await Clientes(c, x => x.ObterAsync(cliente)))!.Deve);
        Assert.False((await Receber(c, cliente, conta))!.Ok);
        await Conferir(c);
    }

    [Fact]
    public async Task Receber_e_estornar_ao_mesmo_tempo_nao_deixa_sobra_no_caixa()
    {
        var c = await LojaAberta(500m);
        var (cliente, p) = (await Cliente(c, 1_000m), await Produto(c, 10m, 50));
        for (var rodada = 0; rodada < 8; rodada++)
        {
            var venda = await VenderParaOk(c, cliente, p, Pagamentos.Fiado);
            var conta = (await ContaDa(c, venda)).Id;
            var receber = Receber(c, cliente, conta);
            var estornar = Vendas(c, v => v.EstornarAsync(venda, Motivo));
            Assert.Null((await estornar)!.Erro);
            await receber;
        }
        Assert.Equal((500m, 50), (await Esperado(c), await Saldo(c, p)));
        await Conferir(c);
    }

    [Fact]
    public async Task Fiado_com_desconto_total_nao_vira_divida()
    {
        var c = await LojaAberta();
        var (_, erro) = await VenderPara(c, await Cliente(c, 100m), await Produto(c, 10m, 1), Pagamentos.Fiado, desconto: 10m, gerencia: true);
        Assert.Null(erro);
        Assert.Equal(0, await Site.NoBanco(c.LojaId, db => db.Contas.CountAsync()));
    }
}

/// <summary>Regras N1 a N3.</summary>
public class EntregasTestes(Site site) : ComClientes(site)
{
    [Fact]
    public async Task T11_Pagamento_na_entrega_so_entra_no_caixa_ao_concluir()
    {
        var c = await LojaAberta();
        var venda = await VenderParaOk(c, await Cliente(c), await Produto(c, 30m, 1), Pagamentos.NaEntrega, true);
        var id = (await EntregaDa(c, venda)).Id;
        await Entregas(c, e => e.SairAsync(id));
        Assert.Empty(await NoCaixa(c));
        Assert.True((await Entregas(c, e => e.ListarAsync())).Single().Cobrar);
        Assert.Contains("Escolha como", (await Entregas(c, e => e.ConcluirAsync(id, null)))!.Erro);

        var r = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Entregas(c, e => e.ConcluirAsync(id, Meios.Cartao))));
        Assert.Single(r, x => x!.Ok);
        Assert.Equal(new() { [Meios.Cartao] = 30m }, await NoCaixa(c));
        Assert.Equal("Cartão", (await Entregas(c, e => e.ListarAsync())).Single().Recebido);
        await Conferir(c);
    }

    [Fact]
    public async Task T12_Passos_sempre_na_ordem()
    {
        var c = await LojaAberta();
        var venda = await VenderParaOk(c, await Cliente(c), await Produto(c, 30m, 1), Meios.Dinheiro, true);
        var id = (await EntregaDa(c, venda)).Id;
        Assert.Contains("saiu", (await Entregas(c, e => e.ConcluirAsync(id, null)))!.Erro);
        Assert.Equal(PassosDaEntrega.Separar, (await EntregaDa(c, venda)).Status);
        Assert.True((await Entregas(c, e => e.SairAsync(id)))!.Ok);
        Assert.False((await Entregas(c, e => e.SairAsync(id)))!.Ok);
        // Já paga: não pede o meio e não mexe de novo no caixa.
        Assert.Null((await Entregas(c, e => e.ConcluirAsync(id, Meios.Pix)))!.Erro);
        Assert.False((await Entregas(c, e => e.SairAsync(id)))!.Ok);
        Assert.Equal(new() { [Meios.Dinheiro] = 30m }, await NoCaixa(c));

        var outra = await Site.CriarLoja();
        Assert.Null(await Entregas(outra, e => e.SairAsync(id)));
        Assert.Null(await Entregas(outra, e => e.ConcluirAsync(id, null)));
    }

    [Fact]
    public async Task N1_N3_Exige_endereco_e_guarda_o_do_dia_da_venda()
    {
        var c = await LojaAberta();
        var p = await Produto(c, 30m, 5);
        Assert.Contains("Escolha o cliente", (await VenderPara(c, null, p, Meios.Pix, true)).Erro);
        Assert.Contains("Cadastre o endereço", (await VenderPara(c, await Cliente(c, endereco: "  "), p, Meios.Pix, true)).Erro);
        var cliente = await Cliente(c, endereco: "Rua Antiga, 1");
        Assert.Contains("Marque Entregar", (await VenderPara(c, cliente, p, Pagamentos.NaEntrega)).Erro);
        var venda = await VenderParaOk(c, cliente, p, Meios.Pix, true);
        await Clientes(c, x => x.AlterarAsync(cliente, new("Fulano", null, "Rua Nova, 2", null, true)));
        Assert.Equal("Rua Antiga, 1", (await EntregaDa(c, venda)).Endereco);
        Assert.Equal(4, await Saldo(c, p));
    }

    [Fact]
    public async Task Caixa_fechado_so_impede_a_entrega_que_tem_o_que_receber()
    {
        var c = await LojaAberta();
        var (cliente, p) = (await Cliente(c), await Produto(c, 30m, 2));
        var (paga, cobrar) = ((await EntregaDa(c, await VenderParaOk(c, cliente, p, Meios.Pix, true))).Id,
            (await EntregaDa(c, await VenderParaOk(c, cliente, p, Pagamentos.NaEntrega, true))).Id);
        await Entregas(c, e => e.SairAsync(paga));
        await Entregas(c, e => e.SairAsync(cobrar));
        var caixa = (await Caixa(c, x => x.ObterAsync()))!.Caixa.Id;
        await Caixa(c, x => x.FecharAsync(caixa, 0m));
        Assert.Null((await Entregas(c, e => e.ConcluirAsync(paga, null)))!.Erro);
        Assert.Contains("caixa está fechado", (await Entregas(c, e => e.ConcluirAsync(cobrar, Meios.Pix)))!.Erro);
        await Caixa(c, x => x.AbrirAsync(0m));
        Assert.Null((await Entregas(c, e => e.ConcluirAsync(cobrar, Meios.Pix)))!.Erro);
    }

    [Theory]
    [InlineData(false, PassosDaEntrega.Cancelada)]
    [InlineData(true, PassosDaEntrega.Entregue)]
    public async Task V8_Estorno_encerra_a_entrega_e_devolve_o_recebido(bool concluida, string status)
    {
        var c = await LojaAberta(50m);
        var p = await Produto(c, 30m, 1);
        var venda = await VenderParaOk(c, await Cliente(c), p, Pagamentos.NaEntrega, true);
        var id = (await EntregaDa(c, venda)).Id;
        await Entregas(c, e => e.SairAsync(id));
        if (concluida) await Entregas(c, e => e.ConcluirAsync(id, Meios.Dinheiro));
        Assert.Null((await Vendas(c, v => v.EstornarAsync(venda, Motivo)))!.Erro);
        Assert.Equal(status, (await EntregaDa(c, venda)).Status);
        Assert.False((await Entregas(c, e => e.ConcluirAsync(id, Meios.Dinheiro)))!.Ok);
        Assert.Equal((50m, 1), (await Esperado(c), await Saldo(c, p)));
        await Conferir(c);
    }

    [Fact]
    public async Task Concluir_e_estornar_ao_mesmo_tempo_nao_deixa_sobra_no_caixa()
    {
        var c = await LojaAberta(500m);
        var (cliente, p) = (await Cliente(c), await Produto(c, 10m, 50));
        for (var rodada = 0; rodada < 8; rodada++)
        {
            var venda = await VenderParaOk(c, cliente, p, Pagamentos.NaEntrega, true);
            var id = (await EntregaDa(c, venda)).Id;
            await Entregas(c, e => e.SairAsync(id));
            var concluir = Entregas(c, e => e.ConcluirAsync(id, Meios.Dinheiro));
            Assert.Null((await Vendas(c, v => v.EstornarAsync(venda, Motivo)))!.Erro);
            await concluir;
        }
        Assert.Equal((500m, 50), (await Esperado(c), await Saldo(c, p)));
        await Conferir(c);
    }
}

/// <summary>Regras P1 a P3 e o cadastro.</summary>
public class PetsTestes(Site site) : ComClientes(site)
{
    private static readonly DateOnly Dia = new(2026, 6, 30);

    private static Pet Novo(int consumo, int? gramas, int ha = 0) => new()
    {
        Nome = "Rex", Especie = "Cão", ProdutoId = 1, ConsumoGDia = consumo, UltimaQtdG = gramas, UltimaCompra = gramas is null ? null : Dia.AddDays(-ha),
    };

    [Theory]
    [InlineData(2_000, 180, 9, 2)] // T13
    [InlineData(1_000, 100, 10, 0)]
    [InlineData(1_000, 100, 12, -2)]
    [InlineData(99, 100, 0, 0)]
    public void T13_Dias_restantes(int gramas, int consumo, int ha, int dias) =>
        Assert.Equal(dias, Racao.DiasRestantes(Novo(consumo, gramas, ha), Dia));

    [Fact]
    public void Sem_racao_ou_sem_compra_nao_ha_estimativa()
    {
        Assert.Null(Racao.DiasRestantes(Novo(100, null), Dia));
        var semRacao = Novo(100, 1_000);
        semRacao.ProdutoId = null;
        Assert.Null(Racao.DiasRestantes(semRacao, Dia));
    }

    [Fact]
    public void P2_Divide_pelo_consumo_e_soma_a_sobra_de_cada_um()
    {
        // Sobra de 200 g no primeiro; o segundo já acabou; o terceiro nunca comprou.
        Pet[] pets = [Novo(100, 1_000, 8), Novo(200, 1_000, 30), Novo(400, null)];
        Racao.Comprar(pets, 10_000, Dia);
        Assert.Equal([200 + 1_428, 2_857, 5_715], pets.Select(p => p.UltimaQtdG!.Value)); // as partes somam 10.000
        Assert.All(pets, p => Assert.Equal(Dia, p.UltimaCompra));
    }

    [Fact]
    public async Task P2_Venda_atualiza_so_os_pets_do_cliente_que_comem_aquela_racao()
    {
        var c = await LojaAberta();
        var (granel, outra) = (await Produto(c, 10m, 50, Unidades.Quilo), await Produto(c, 10m, 50, Unidades.Quilo));
        var saco = await Produto(c, 90m, 5);
        await Site.NoBanco(c.LojaId, db => db.Produtos.Where(p => p.Id == saco).ExecuteUpdateAsync(s => s.SetProperty(p => p.PesoG, 15_000)));
        var (cliente, vizinho) = (await Cliente(c), await Cliente(c));
        var hoje = await Hoje(c);
        async Task Pet(long dono, string nome, long racao, decimal consumo) => Assert.Null((await Clientes(c, x =>
            x.SalvarPetAsync(dono, null, new(nome, "Cão", racao, consumo, 1m, hoje.AddDays(-2)))))!.Erro);
        await Pet(cliente, "A", granel, 100m);
        await Pet(cliente, "B", granel, 300m);
        await Pet(cliente, "C", saco, 500m);
        await Pet(cliente, "D", outra, 100m);
        await Pet(vizinho, "E", granel, 100m);

        // Duas linhas do mesmo granel somam antes de dividir.
        var r = await Vendas(c, v => v.ConcluirAsync(new(Guid.NewGuid(), [new(granel, 3_000), new(granel, 1_000), new(saco, 2)], 0, Meios.Pix, cliente), false));
        Assert.Null(r.Erro);
        var pets = await Site.NoBanco(c.LojaId, db => db.Pets.AsNoTracking().OrderBy(p => p.Nome).ToListAsync());
        Assert.Equal([800 + 1_000, 400 + 3_000, 0 + 30_000, 1_000, 1_000], pets.Select(p => p.UltimaQtdG!.Value));
        Assert.Equal([hoje, hoje, hoje, hoje.AddDays(-2), hoje.AddDays(-2)], pets.Select(p => p.UltimaCompra!.Value));
    }

    [Fact]
    public async Task Vendas_simultaneas_para_o_mesmo_pet_somam()
    {
        var c = await LojaAberta();
        var (granel, cliente) = (await Produto(c, 10m, 50, Unidades.Quilo), await Cliente(c));
        await Clientes(c, x => x.SalvarPetAsync(cliente, null, new("Rex", "Cão", granel, 100m, null, null)));
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => VenderParaOk(c, cliente, granel, Meios.Pix, quantidade: 1_000)));
        Assert.Equal(8_000, await Site.NoBanco(c.LojaId, db => db.Pets.Select(p => p.UltimaQtdG!.Value).SingleAsync()));
    }

    [Theory]
    [InlineData(new[] { 2 }, "Olá, Lia! Pelas nossas contas, a ração de Pet0 dura mais 2 dias. Quer que a gente separe Ração 0 e entregue aí?")]
    [InlineData(new[] { 30, 9 }, "Olá, Lia! Pelas nossas contas, a ração de Pet1 dura mais 9 dias. Quer que a gente separe Ração 1 e entregue aí?")]
    [InlineData(new[] { 1, -4, 3 }, "Olá, Lia! Pelas nossas contas, a ração de Pet1 está acabando, a de Pet0 dura mais 1 dia e a de Pet2 dura mais 3 dias. Quer que a gente separe Ração 1, Ração 0 e Ração 2 e entregue aí?")]
    [InlineData(new int[0], null)]
    public void P3_Texto_do_aviso(int[] dias, string? esperado) => Assert.Equal(esperado, Aviso.Montar("Lia", true,
        dias.Select((d, i) => new PetNaLista(new Pet { Nome = "Pet" + i, Especie = "Cão" }, "Ração " + i, d))));

    [Fact]
    public async Task Pet_recusa_dado_pela_metade()
    {
        var c = await Site.CriarLoja();
        var (granel, semPeso) = (await Produto(c, 10m, 0, Unidades.Quilo), await Produto(c, 10m, 0));
        var alheia = await Produto(await Site.CriarLoja(), 10m, 0, Unidades.Quilo);
        var (cliente, hoje) = (await Cliente(c), await Hoje(c));
        DadosDoPet certo = new("Rex", "Cão", granel, 100m, 2m, hoje);
        DadosDoPet[] errados =
        [
            certo with { Nome = " " }, certo with { Especie = "Dragão" }, certo with { ProdutoId = semPeso }, certo with { ProdutoId = alheia },
            certo with { ConsumoG = null }, certo with { ConsumoG = 0 }, certo with { ConsumoG = 1.5m }, certo with { UltimaQtdKg = null },
            certo with { UltimaCompra = null }, certo with { UltimaQtdKg = 0 }, certo with { UltimaCompra = hoje.AddDays(1) },
        ];
        foreach (var errado in errados) Assert.False((await Clientes(c, x => x.SalvarPetAsync(cliente, null, errado)))!.Ok, errado.ToString());
        Assert.Null((await Clientes(c, x => x.SalvarPetAsync(cliente, null, certo)))!.Erro);
        var pet = await Site.NoBanco(c.LojaId, db => db.Pets.AsNoTracking().SingleAsync());
        Assert.Null(await Clientes(c, async x => await x.SalvarPetAsync(await Cliente(c), pet.Id, certo)));

        // Tirar a ração para os avisos.
        Assert.Null((await Clientes(c, x => x.SalvarPetAsync(cliente, pet.Id, certo with { ProdutoId = null })))!.Erro);
        Assert.Null((await Clientes(c, x => x.ObterAsync(cliente)))!.Pets.Single().Dias);
    }

    [Fact]
    public async Task Auditoria_nao_guarda_dados_pessoais()
    {
        var c = await LojaAberta();
        var cliente = await Cliente(c, 100m, "Rua Muito Pessoal, 1", "Nome Muito Pessoal");
        await Clientes(c, x => x.AlterarAsync(cliente, new("Outro Muito Pessoal", "(00) 5555-0177", "Av. Muito Pessoal", 50m, true)));
        await VenderParaOk(c, cliente, await Produto(c, 10m, 1), Pagamentos.NaEntrega, true);
        var registros = (await Site.NoBanco(c.LojaId, db => db.Auditoria.Where(a => a.Entidade != "usuario").ToListAsync())).ConvertAll(a => a.Antes + a.Depois);
        Assert.Contains(registros, r => r.Contains("mudou_endereco"));
        Assert.DoesNotContain(registros, r => r.Contains("Muito Pessoal") || r.Contains("5555"));
    }
}

/// <summary>O mesmo pelas páginas.</summary>
public class TelasDeClientesTestes(Site site) : ComClientes(site)
{
    [Fact]
    public async Task Entregador_conclui_pelo_celular_e_o_recebimento_aparece_no_caixa()
    {
        var g = await LojaAberta();
        var cliente = await Cliente(g, 100m, "Rua da Entrega, 7");
        var p = await Produto(g, 42m, 2, custo: 7.77m);
        var venda = await VenderParaOk(g, cliente, p, Pagamentos.NaEntrega, true);
        var id = (await EntregaDa(g, venda)).Id.ToString();
        var (entregador, _) = await Site.Entrar(Cargos.Entregador, g.LojaId);

        var tela = await entregador.Html("/entregas");
        Assert.Contains("Rua da Entrega, 7", tela);
        Assert.Matches("Receber R\\$\\s42,00", tela);
        Assert.DoesNotContain("7,77", tela);
        await Navegador.RecusadoComMensagem(await entregador.Post("/entregas", "/entregas?handler=Concluir", ("id", id), ("meio", "pix")));
        Assert.Equal(HttpStatusCode.Redirect, (await entregador.Post("/entregas", "/entregas?handler=Sair", ("id", id))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await entregador.Post("/entregas", "/entregas?handler=Concluir", ("id", id), ("meio", "pix"))).StatusCode);

        var (balcao, _) = await Site.Entrar(Cargos.Balcao, g.LojaId);
        Assert.Contains($"Entrega da venda {venda}", await balcao.Html("/caixa"));
        await Conferir(g);

        foreach (var pagina in new[] { "/clientes", $"/clientes/{cliente}", $"/clientes/{cliente}/editar", "/clientes/novo", $"/clientes/{cliente}/pets/novo" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await entregador.Get(pagina)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await entregador.Post("/entregas", pagina)).StatusCode);
        }
    }

    [Fact]
    public async Task Balcao_cadastra_cliente_mas_nao_muda_o_limite()
    {
        var g = await LojaAberta();
        var (balcao, _) = await Site.Entrar(Cargos.Balcao, g.LojaId);
        await Navegador.RecusadoComMensagem(await balcao.Post("/clientes/novo", null, ("Nome", "")));
        var r = await balcao.Post("/clientes/novo", null, ("Nome", "Fulana de Teste"), ("Limite", "500,00"));
        var ficha = r.Headers.Location!.ToString();
        var id = long.Parse(ficha.Split('/')[^1]);
        Task<decimal> Limite() => Site.NoBanco(g.LojaId, db => db.Clientes.Where(c => c.Id == id).Select(c => c.Limite).SingleAsync());
        Assert.Equal(0m, await Limite());

        var (gerente, _) = await Site.Entrar(Cargos.Gerencia, g.LojaId);
        await Navegador.RecusadoComMensagem(await gerente.Post(ficha + "/editar", null, ("Nome", "Fulana"), ("Limite", ""), ("Ativo", "true")));
        await gerente.Post(ficha + "/editar", null, ("Nome", "Fulana"), ("Limite", "200,00"), ("Ativo", "true"));
        Assert.Equal(200m, await Limite());
        await balcao.Post(ficha + "/editar", null, ("Nome", "Fulana"), ("Limite", "999,00"), ("Ativo", "true"));
        Assert.Equal(200m, await Limite());
    }

    [Fact]
    public async Task Fiado_do_carrinho_ao_recebimento_pelo_balcao()
    {
        var g = await LojaAberta();
        var (balcao, _) = await Site.Entrar(Cargos.Balcao, g.LojaId);
        var (cliente, p) = (await Cliente(g, 100m), await Produto(g, 25m, 5));
        var resposta = await balcao.PostJson("/vender", new
        {
            chave = Guid.NewGuid(), pagamento = "fiado", clienteId = cliente, entregar = true, itens = new[] { new { produtoId = p, quantidade = 2 } },
        });
        var venda = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetInt64();
        var recibo = await balcao.Html($"/vendas/{venda}");
        Assert.Contains("Fiado para pagar até", recibo);
        Assert.Contains("Entrega: separar", recibo);
        var (gerente, _) = await Site.Entrar(Cargos.Gerencia, g.LojaId);
        var estorno = await gerente.Html($"/vendas/{venda}");
        Assert.Contains("O fiado em aberto é cancelado.", estorno);
        Assert.Contains("A entrega é cancelada.", estorno);
        Assert.DoesNotContain("do caixa aberto", estorno);

        var ficha = $"/clientes/{cliente}";
        var conta = Regex.Match(await balcao.Html(ficha), "name=\"contaId\" value=\"(\\d+)\"").Groups[1].Value;
        await Navegador.RecusadoComMensagem(await balcao.Post(ficha, ficha + "?handler=Receber", ("contaId", conta)));
        Assert.Equal(HttpStatusCode.Redirect, (await balcao.Post(ficha, ficha + "?handler=Receber", ("contaId", conta), ("meio", "dinheiro"))).StatusCode);
        Assert.Equal(50m, await Esperado(g));
        Assert.Contains($"data-repetir=\"[{{\"produtoId\":{p},\"quantidade\":2}}]\"", await balcao.Html($"/vender?cliente={cliente}&repetir=true"));
        await Conferir(g);
    }

    [Fact]
    public async Task Cliente_de_outra_loja_responde_404()
    {
        var a = await LojaAberta();
        var cliente = await Cliente(a, 100m, nome: "Cliente Alheio");
        await Clientes(a, x => x.SalvarPetAsync(cliente, null, new("Rex", "Cão", null, null, null, null)));
        var pet = await Site.NoBanco(a.LojaId, db => db.Pets.Select(p => p.Id).SingleAsync());
        var conta = await CriarDivida(a, cliente, 10m);
        var entrega = (await EntregaDa(a, await VenderParaOk(a, cliente, await Produto(a, 10m, 1), Meios.Pix, true))).Id.ToString();

        var (gerente, _) = await Site.Entrar(Cargos.Gerencia);
        foreach (var pagina in new[] { "", "/editar", "/pets/novo", $"/pets/{pet}" })
            Assert.Equal(HttpStatusCode.NotFound, (await gerente.Get($"/clientes/{cliente}{pagina}")).StatusCode);
        (string, (string, string)[])[] envios =
        [
            ($"/clientes/{cliente}/editar", [("Nome", "X"), ("Limite", "1,00")]), ($"/clientes/{cliente}/pets/novo", [("Nome", "X"), ("Especie", "Cão")]),
            ($"/clientes/{cliente}/pets/{pet}", [("Nome", "X"), ("Especie", "Cão")]), ($"/clientes/{cliente}?handler=Receber", [("contaId", conta.ToString()), ("meio", "pix")]),
            ("/entregas?handler=Sair", [("id", entrega)]), ("/entregas?handler=Concluir", [("id", entrega)]),
        ];
        foreach (var (destino, campos) in envios)
            Assert.Equal(HttpStatusCode.NotFound, (await gerente.Post("/entregas", destino, campos)).StatusCode);
        Assert.DoesNotContain("Cliente Alheio", await gerente.Html($"/vender?cliente={cliente}&repetir=true"));
        Assert.Equal((10m, "Rex"), ((await Clientes(a, x => x.ObterAsync(cliente)))!.Deve, (await Clientes(a, x => x.ObterAsync(cliente)))!.Pets.Single().Pet.Nome));
    }
}
