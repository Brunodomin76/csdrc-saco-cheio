using System.Net;
using LojaRacao.Web.Dados;
using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LojaRacao.Testes;

public class AcessosTestes(Site site) : IClassFixture<Site>
{
    private Task<List<RegistroAuditoria>> Auditoria(long lojaId) =>
        site.NoBanco(lojaId, db => db.Auditoria.AsNoTracking().OrderBy(a => a.Id).ToListAsync());

    private Task<Pessoa?> Obter(Conta c) => site.NaLoja(c.LojaId, s => s.GetRequiredService<ServicoDeAcessos>().ObterAsync(c.Id));

    private Task<Resultado?> Alterar(Conta c, string cargo, bool ativo) => site.NaLoja(c.LojaId,
        s => s.GetRequiredService<ServicoDeAcessos>().AlterarAsync(c.Id, "Nome", cargo, ativo));

    private static (string, string)[] Cadastro(string cargo, bool ativo = true) =>
        [("Nome", "Nome novo"), ("Cargo", cargo), ("Ativo", ativo ? "true" : "false")];

    [Fact]
    public async Task Gerencia_cadastra_pessoa_com_auditoria_e_sem_senha_no_registro()
    {
        var (gerente, quem) = await site.Entrar(Cargos.Gerencia);
        var usuario = Site.Unico("novo");
        var r = await gerente.Post("/usuarios/novo", null,
            ("Nome", "José"), ("Usuario", usuario), ("Cargo", Cargos.Balcao), ("Senha", Site.Senha));
        Assert.Equal("/usuarios", r.Headers.Location!.ToString());
        Assert.Contains(usuario, await gerente.Html("/usuarios"));
        await site.Abrir().Entrar(usuario);

        var registro = (await Auditoria(quem.LojaId)).Last();
        Assert.Equal(("Cadastrou pessoa", quem.Id), (registro.Acao, registro.UsuarioId!.Value));
        Assert.Contains("José", registro.Depois);
        Assert.DoesNotContain(await Auditoria(quem.LojaId), a => $"{a.Antes}{a.Depois}".Contains(Site.Senha));
    }

    [Theory]
    [InlineData("", "ok", Cargos.Balcao, Site.Senha)]
    [InlineData("Ana", "com espaço", Cargos.Balcao, Site.Senha)]
    [InlineData("Ana", "ok", "Dono", Site.Senha)]
    [InlineData("Ana", "ok", Cargos.Balcao, "11 letras..")]
    public async Task Cadastro_invalido_nao_grava_nada(string nome, string usuario, string cargo, string senha)
    {
        var (gerente, quem) = await site.Entrar(Cargos.Gerencia);
        var antes = (await Auditoria(quem.LojaId)).Count;
        var r = await gerente.Post("/usuarios/novo", null,
            ("Nome", nome), ("Usuario", usuario == "ok" ? Site.Unico("x") : usuario), ("Cargo", cargo), ("Senha", senha));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(2, await site.NoBanco(quem.LojaId, db => db.Users.CountAsync()));
        Assert.Equal(antes, (await Auditoria(quem.LojaId)).Count);
    }

    [Fact]
    public async Task Usuario_repetido_e_recusado_mesmo_em_outra_loja_ou_ao_mesmo_tempo()
    {
        var a = await site.CriarLoja();
        var b = await site.CriarLoja();
        Task<Resultado> Criar(long loja, string usuario) => site.NaLoja(loja,
            s => s.GetRequiredService<ServicoDeAcessos>().CriarAsync("Nome", usuario, Cargos.Balcao, Site.Senha));

        Assert.Equal("Esse nome de usuário já existe. Escolha outro.", (await Criar(b.LojaId, a.Usuario.ToUpperInvariant())).Erro);

        var mesmo = Site.Unico("mesmo");
        var juntos = await Task.WhenAll(Criar(a.LojaId, mesmo), Criar(b.LojaId, mesmo));
        Assert.Single(juntos, r => r.Ok);
        Assert.Single(juntos, r => r.Erro == "Esse nome de usuário já existe. Escolha outro.");
    }

    [Fact]
    public async Task T14_Pessoa_de_outra_loja_responde_404_e_nada_muda()
    {
        var (gerente, _) = await site.Entrar(Cargos.Gerencia);
        var alheia = await site.CriarPessoa((await site.CriarLoja()).LojaId, Cargos.Balcao);
        var endereco = $"/usuarios/{alheia.Id}";
        var antes = await Obter(alheia);

        Assert.Equal(HttpStatusCode.NotFound, (await gerente.Get(endereco)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await gerente.Post("/usuarios", endereco, Cadastro(Cargos.Entregador, false))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await gerente.Post("/usuarios", endereco + "?handler=Senha", ("senha", "senha invasora 1"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await gerente.Post("/usuarios", endereco + "?handler=DuasEtapas")).StatusCode);
        Assert.DoesNotContain(alheia.Usuario, await gerente.Html("/usuarios"));

        Assert.Equal(antes, await Obter(alheia));
        await site.Abrir().Entrar(alheia.Usuario);
    }

    [Fact]
    public async Task Gerencia_redefine_senha_e_tira_o_bloqueio()
    {
        var (gerente, quem) = await site.Entrar(Cargos.Gerencia);
        var pessoa = await site.CriarPessoa(quem.LojaId, Cargos.Balcao);
        for (var i = 0; i < 5; i++) await site.Abrir().TentarEntrar(pessoa.Usuario, "senha errada");

        const string nova = "senha redefinida";
        var r = await gerente.Post($"/usuarios/{pessoa.Id}", $"/usuarios/{pessoa.Id}?handler=Senha", ("senha", nova));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/", (await site.Abrir().TentarEntrar(pessoa.Usuario, nova)).Headers.Location!.ToString());
    }

    [Fact]
    public async Task Gerencia_nao_muda_o_proprio_cargo_nem_se_desativa()
    {
        var (gerente, quem) = await site.Entrar(Cargos.Gerencia);
        foreach (var campos in new[] { Cadastro(Cargos.Balcao), Cadastro(Cargos.Gerencia, false) })
            Assert.Equal(HttpStatusCode.OK, (await gerente.Post($"/usuarios/{quem.Id}", null, campos)).StatusCode);
        Assert.Equal((Cargos.Gerencia, true), await Obter(quem) is { } p ? (p.Cargo, p.Ativo) : default);

        Assert.Equal(HttpStatusCode.Redirect, (await gerente.Post($"/usuarios/{quem.Id}", null, Cadastro(Cargos.Gerencia))).StatusCode);
        Assert.Contains("<span>Nome novo</span>", await gerente.Html("/"));
    }

    [Fact]
    public async Task Loja_nunca_fica_sem_Gerencia_nem_com_duas_mudancas_simultaneas()
    {
        var a = await site.CriarLoja();
        var b = await site.CriarPessoa(a.LojaId, Cargos.Gerencia);
        var juntos = await Task.WhenAll(Alterar(a, Cargos.Balcao, true), Alterar(b, Cargos.Gerencia, false));
        Assert.Single(juntos, r => r!.Ok);
        Assert.Single(juntos, r => r!.Erro == "A loja precisa de pelo menos uma pessoa ativa na Gerência.");
    }

    [Fact]
    public async Task Banco_recusa_auditoria_ligada_a_pessoa_de_outra_loja()
    {
        var a = await site.CriarLoja();
        var b = await site.CriarLoja();
        var erro = await Assert.ThrowsAsync<PostgresException>(() => site.NoBanco(a.LojaId, db => db.Database.ExecuteSqlAsync(
            $"INSERT INTO auditoria (loja_id, usuario_id, acao, entidade) VALUES ({a.LojaId}, {b.Id}, 'x', 'x')")));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, erro.SqlState);
    }

    [Fact]
    public async Task Contexto_recusa_gravar_em_outra_loja_e_mudar_auditoria()
    {
        var a = await site.CriarLoja();
        var b = await site.CriarLoja();
        await Assert.ThrowsAsync<InvalidOperationException>(() => site.NoBanco(a.LojaId, db =>
        {
            db.Auditoria.Add(new RegistroAuditoria { LojaId = b.LojaId, Acao = "x", Entidade = "x" });
            return db.SaveChangesAsync();
        }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => site.NoBanco(a.LojaId, async db =>
        {
            (await db.Auditoria.FirstAsync()).Acao = "outra";
            return await db.SaveChangesAsync();
        }));
        Assert.Equal(0, await site.NaLoja(null, s => s.GetRequiredService<LojaContexto>().Users.CountAsync()));
    }
}

/// <summary>Tem o próprio site porque adianta o relógio.</summary>
public class SessaoTestes(Site site) : IClassFixture<Site>
{
    [Theory]
    [InlineData(Cargos.Entregador, true)]
    [InlineData(Cargos.Balcao, false)]
    public async Task Mudar_cargo_ou_desativar_encerra_a_sessao_em_5_minutos(string cargo, bool ativo)
    {
        var (pessoa, conta) = await site.Entrar(Cargos.Balcao);
        var (outra, _) = await site.Entrar(Cargos.Balcao, conta.LojaId);
        await site.NaLoja(conta.LojaId, s => s.GetRequiredService<ServicoDeAcessos>().AlterarAsync(conta.Id, "Nome", cargo, ativo));

        site.Relogio.Adiantar(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.Redirect, (await pessoa.Get("/")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await outra.Get("/")).StatusCode);

        var login = await site.Abrir().TentarEntrar(conta.Usuario);
        Assert.Equal(ativo ? HttpStatusCode.Redirect : HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Gerencia_continua_com_a_segunda_etapa_valida_depois_da_conferencia_do_cookie()
    {
        var (gerente, _) = await site.Entrar(Cargos.Gerencia);
        site.Relogio.Adiantar(TimeSpan.FromMinutes(6));
        Assert.Equal(HttpStatusCode.OK, (await gerente.Get("/financeiro")).StatusCode);
    }
}
