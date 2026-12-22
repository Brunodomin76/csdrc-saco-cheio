using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Entregas;

[Authorize(Policy = Politicas.PodeCuidarDeEntregas)]
public class IndexModel : PageModel;
