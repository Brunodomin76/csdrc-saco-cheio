using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Financeiro;

[Authorize(Policy = Politicas.PodeVerFinanceiro)]
public class IndexModel : PageModel;
