using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Vender;

[Authorize(Policy = Politicas.PodeVender)]
public class IndexModel : PageModel;
