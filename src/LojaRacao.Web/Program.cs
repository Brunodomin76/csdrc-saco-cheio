using System.Globalization;
using System.Net;
using System.Threading.RateLimiting;
using LojaRacao.Web.Comandos;
using LojaRacao.Web.Dados;
using LojaRacao.Web.Infra;
using LojaRacao.Web.Modulos.Caixa;
using LojaRacao.Web.Modulos.Clientes;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Modulos.Entregas;
using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Modulos.Financeiro;
using LojaRacao.Web.Modulos.Historico;
using LojaRacao.Web.Modulos.Inicio;
using LojaRacao.Web.Modulos.Vendas;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.CookiePolicy;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;

var construtor = WebApplication.CreateBuilder(args);
var servicos = construtor.Services;
var config = construtor.Configuration;

var brasil = CultureInfo.GetCultureInfo("pt-BR");
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = brasil;

servicos.AddSingleton(TimeProvider.System);
servicos.AddHttpContextAccessor();
servicos.AddScoped<LojaAtual>();
servicos.AddScoped<Auditor>();
servicos.AddScoped<ServicoDeAcessos>();
servicos.AddScoped<ServicoDaLoja>();
servicos.AddScoped<ServicoDeProdutos>();
servicos.AddScoped<ServicoDeEstoque>();
servicos.AddScoped<ServicoDeCaixa>();
servicos.AddScoped<ServicoDeClientes>();
servicos.AddScoped<ServicoDeContas>();
servicos.AddScoped<ServicoDeVendas>();
servicos.AddScoped<ServicoDeEntregas>();
servicos.AddScoped<ServicoDeResultado>();
servicos.AddScoped<ServicoDoInicio>();
servicos.AddScoped<ServicoDoHistorico>();

servicos.AddDbContext<LojaContexto>((provedor, opcoes) => opcoes.UseNpgsql(
    provedor.GetRequiredService<IConfiguration>().GetConnectionString("Loja")
        ?? throw new InvalidOperationException("Falta a conexão com o banco: defina ConnectionStrings:Loja. Veja o README.")));

servicos.AddIdentity<Usuario, IdentityRole<long>>(opcoes =>
    {
        // Tamanho protege mais que símbolos obrigatórios; a regra da especificação é só esta.
        opcoes.Password.RequiredLength = 12;
        opcoes.Password.RequireDigit = false;
        opcoes.Password.RequireLowercase = false;
        opcoes.Password.RequireUppercase = false;
        opcoes.Password.RequireNonAlphanumeric = false;
        opcoes.Lockout.MaxFailedAccessAttempts = 5;
        opcoes.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddEntityFrameworkStores<LojaContexto>()
    .AddUserStore<ArmazemDeUsuarios>()
    .AddSignInManager<GerenteDeLogin>()
    .AddClaimsPrincipalFactory<FabricaDeDeclaracoes>()
    .AddErrorDescriber<ErrosEmPortugues>()
    .AddDefaultTokenProviders();

// As chaves que assinam o login. Perdê-las a cada publicação derrubaria todo mundo sem aviso, então produção exige a pasta.
if (config["Chaves:Pasta"] is { Length: > 0 } pasta)
    servicos.AddDataProtection().SetApplicationName("loja-racao").PersistKeysToFileSystem(new DirectoryInfo(pasta));
else if (construtor.Environment.IsProduction())
    throw new InvalidOperationException("Falta a pasta das chaves de login: defina Chaves:Pasta. Veja producao/README.md.");

servicos.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(5));
servicos.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "loja";
    o.LoginPath = "/entrar";
    o.LogoutPath = "/sair";
    // O padrão redireciona; a página sem permissão precisa responder 403.
    o.Events.OnRedirectToAccessDenied = contexto =>
    {
        contexto.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});
servicos.Configure<CookiePolicyOptions>(o =>
{
    o.Secure = CookieSecurePolicy.Always;
    o.HttpOnly = HttpOnlyPolicy.Always;
    o.MinimumSameSitePolicy = SameSiteMode.Lax;
});
servicos.AddAuthorization(Politicas.Registrar);

servicos.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("entrar", http =>
        HttpMethods.IsPost(http.Request.Method)
            ? RateLimitPartition.GetFixedWindowLimiter(http.Connection.RemoteIpAddress?.ToString() ?? "sem endereço", _ => new()
            {
                PermitLimit = http.RequestServices.GetRequiredService<IConfiguration>().GetValue("Acesso:TentativasPorMinuto", 10),
                Window = TimeSpan.FromMinutes(1),
            })
            : RateLimitPartition.GetNoLimiter("leitura"));
});

servicos.Configure<RequestLocalizationOptions>(o =>
{
    o.DefaultRequestCulture = new RequestCulture(brasil);
    o.SupportedCultures = o.SupportedUICultures = [brasil];
    o.RequestCultureProviders.Clear();
});

servicos.AddHealthChecks().AddCheck<Saude>("banco", timeout: TimeSpan.FromSeconds(5));

servicos.AddRouting(o => o.LowercaseUrls = true);
servicos.AddRazorPages().AddMvcOptions(o =>
{
    o.ModelBinderProviders.Insert(0, new LeitorDecimal());
    var textos = o.ModelBindingMessageProvider;
    textos.SetValueMustNotBeNullAccessor(_ => "Preencha este campo.");
    textos.SetValueIsInvalidAccessor(_ => "Confira o valor deste campo.");
    textos.SetValueMustBeANumberAccessor(_ => "Informe um número.");
    textos.SetAttemptedValueIsInvalidAccessor((_, campo) => $"{campo}: confira o valor.");
    textos.SetNonPropertyAttemptedValueIsInvalidAccessor(_ => "Confira o valor informado.");
});

var app = construtor.Build();

if (args is [var comando, ..] && !comando.StartsWith('-'))
    return await Executor.ExecutarAsync(comando, app);

if (config.GetSection("Proxy:Enderecos").Get<string[]>() is { Length: > 0 } proxies)
{
    var encaminhados = new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
    };
    encaminhados.KnownIPNetworks.Clear();
    encaminhados.KnownProxies.Clear();
    foreach (var endereco in proxies) encaminhados.KnownProxies.Add(IPAddress.Parse(endereco));
    app.UseForwardedHeaders(encaminhados);
}

app.UsarCabecalhosDeSeguranca();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/erro/500");
    app.UseHsts();
}
app.UseHttpsRedirection();
app.UseStatusCodePagesWithReExecute("/erro/{0}");
app.UseRouting();
app.UseRequestLocalization();
app.UseRateLimiter();
app.UseCookiePolicy();
app.UseAuthentication();
app.UseMiddleware<ExigirDuasEtapas>();
app.UseAuthorization();

app.MapStaticAssets().AllowAnonymous();
app.MapHealthChecks("/saude").AllowAnonymous();
app.MapRazorPages().WithStaticAssets();

await app.RunAsync();
return 0;
