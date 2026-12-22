using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages;

[Authorize(Policy = Politicas.PodeVerInicio)]
public class IndexModel : PageModel;
