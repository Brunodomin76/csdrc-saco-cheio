using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Caixa;
using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace LojaRacao.Web.Modulos.Financeiro;

public class ServicoDeContas(LojaContexto db, LojaAtual atual, Auditor auditor, TimeProvider relogio, ServicoDeCaixa caixas)
{
    /// <summary>Regra F3: a conta é recebida inteira, e o valor entra no caixa aberto. Nulo quando não existe nesta loja.</summary>
    /// <param name="clienteId">O cliente da tela em que a pessoa está.</param>
    public Task<Resultado?> ReceberAsync(long clienteId, long contaId, string meio) => db.EmTransacaoAsync(async () =>
    {
        var caixa = await caixas.BloquearAbertoParaVendaAsync();
        var conta = await db.Contas
            .FromSql($"SELECT * FROM conta WHERE loja_id = {atual.Id} AND id = {contaId} FOR UPDATE").SingleOrDefaultAsync();
        if (conta is not { Tipo: TiposDeConta.Receber } || conta.ClienteId != clienteId) return null;
        if (conta.QuitadaEm is not null) return Resultado.Falha("Esta conta já foi recebida.");
        if (conta.CanceladaEm is not null) return Resultado.Falha("Esta conta foi cancelada pelo estorno da venda.");
        if (!Meios.Rotulos.ContainsKey(meio)) return Resultado.Falha("Escolha como o cliente pagou.");
        if (caixa is null) return Resultado.Falha(ServicoDeCaixa.Fechado);

        conta.QuitadaEm = relogio.GetUtcNow();
        caixas.Movimentar(caixa.Id, meio, conta.Valor, "Fiado: " + conta.Descricao, conta.VendaId, conta.Id);
        auditor.Registrar("Recebeu fiado", "conta", conta.Id, depois: new { conta.Valor, Meio = meio, ClienteId = clienteId });
        return Resultado.Sucesso;
    });
}
