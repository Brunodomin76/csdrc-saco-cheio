using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Historico;

[Authorize(Policy = Politicas.PodeVerHistorico)]
public class IndexModel : PageModel;
