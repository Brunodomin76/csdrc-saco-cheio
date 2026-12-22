using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Caixa;

[Authorize(Policy = Politicas.PodeVender)]
public class IndexModel : PageModel;
