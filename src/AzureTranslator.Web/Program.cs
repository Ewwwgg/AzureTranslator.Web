using System.Globalization;
using System.Threading.RateLimiting;
using AzureTranslator.Web.Translation;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();
builder.Services.AddAntiforgery(o => o.Cookie.Name = "AzureTranslator.Antiforgery");
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddFixedWindowLimiter("translate", opt =>
    {
        opt.PermitLimit = 18;
        opt.Window = TimeSpan.FromMinutes(1);
        opt.QueueLimit = 0;
        opt.AutoReplenishment = true;
    });
});
builder.Services.AddHttpClient<AzureTranslatorClient>(http =>
{
    http.Timeout = TimeSpan.FromSeconds(22);
    http.MaxResponseContentBufferSize = 512 * 1024;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = false,
    UseCookies = false
}).RedactLoggedHeaders(_ => true).RemoveAllLoggers();

builder.Services.AddHttpClient<LocalTranslator>(http =>
{
    http.Timeout = TimeSpan.FromSeconds(45);
    http.MaxResponseContentBufferSize = 64 * 1024;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = false,
    UseCookies = false,
    UseProxy = false
});

var mode = builder.Configuration["Translator:Mode"]?.Trim().ToLowerInvariant();
if (mode is not ("local" or "azure")) throw new InvalidOperationException("Translator:Mode must be Local or Azure.");
builder.Services.AddSingleton(new TranslatorSettings(mode == "azure"));
builder.Services.AddTransient<ITranslator>(p => mode == "azure"
    ? p.GetRequiredService<AzureTranslatorClient>()
    : p.GetRequiredService<LocalTranslator>());

var app = builder.Build();
if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/error");
var culture = CultureInfo.GetCultureInfo("uk-UA");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(culture),
    SupportedCultures = [culture],
    SupportedUICultures = [culture],
    RequestCultureProviders = []
});
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    ctx.Response.Headers["Content-Security-Policy"] = "default-src 'self'; form-action 'self'; base-uri 'none'; frame-ancestors 'none'";
    ctx.Response.Headers["Cache-Control"] = "no-store";
    await next();
});
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.MapControllers();
app.Run();
