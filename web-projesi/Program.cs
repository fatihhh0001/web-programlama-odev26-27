using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.AspNetCore;
using web_projesi.Data;
using web_projesi.Mcp;
using web_projesi.Models.Entities;
using web_projesi.Services;

// PostgreSQL DateTime uyumluluğu için
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

var builder = WebApplication.CreateBuilder(args);

// 1. PostgreSQL Veritabanı Bağlantısı
var baglantiDizesi = builder.Configuration.GetConnectionString("KlinikBaglantisi");
builder.Services.AddDbContext<KlinikDbContext>(secenek =>
    secenek.UseNpgsql(baglantiDizesi));

// 2. ASP.NET Core Identity (Kullanıcı ve Rol Yönetimi)
// Not: Ödevde Admin şifresi "sau" (3 harf) istendiği için şifre kuralları buna uygun ayarlandı.
builder.Services.AddIdentity<Kullanici, IdentityRole>(ayar =>
{
    ayar.Password.RequiredLength = 3;
    ayar.Password.RequireDigit = false;
    ayar.Password.RequireLowercase = false;
    ayar.Password.RequireUppercase = false;
    ayar.Password.RequireNonAlphanumeric = false;
    ayar.User.RequireUniqueEmail = true;
})
.AddEntityFrameworkStores<KlinikDbContext>()
.AddDefaultTokenProviders();

// MCP istemcileri için yerel Basic kimlik doğrulama şeması ekle
builder.Services.AddAuthentication()
    .AddScheme<AuthenticationSchemeOptions, McpTemelKimlikDogrulamaHandler>(
        McpTemelKimlikDogrulamaHandler.SemaAdi, null);

// Yetkisiz girişlerde yönlendirilecek sayfalar (API ve MCP uçları için yönlendirme yerine 401/403 durum kodu döner)
builder.Services.ConfigureApplicationCookie(cerez =>
{
    cerez.LoginPath = "/Hesap/Giris";
    cerez.LogoutPath = "/Hesap/Cikis";
    cerez.AccessDeniedPath = "/Hesap/ErisimEngellendi";
    cerez.Events.OnRedirectToLogin = ctx =>
    {
        if (ctx.Request.Path.StartsWithSegments("/api") || ctx.Request.Path.StartsWithSegments("/mcp"))
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }
        ctx.Response.Redirect(ctx.RedirectUri);
        return Task.CompletedTask;
    };
    cerez.Events.OnRedirectToAccessDenied = ctx =>
    {
        if (ctx.Request.Path.StartsWithSegments("/api") || ctx.Request.Path.StartsWithSegments("/mcp"))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }
        ctx.Response.Redirect(ctx.RedirectUri);
        return Task.CompletedTask;
    };
});

// 3. Ortak İş Katmanı (MVC, REST API ve MCP araçları aynı servisi kullanır)
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IKlinikServisi, KlinikServisi>();

// 4. Yerel MCP Sunucusu Tanımlaması (Ücretsiz, dış bağlantı/API anahtarı gerektirmez)
builder.Services
    .AddMcpServer()
    .WithHttpTransport(secenek =>
    {
        secenek.SessionMode = HttpServerSessionMode.StatefulForInitializeClients;
    })
    .AddAuthorizationFilters()
    .WithTools<KlinikMcpAraclari>();

builder.Services.AddControllersWithViews();

var app = builder.Build();

// Ondalıklı sayı (Ücret, Kilo vb.) formlarında HTML5 input uyumu için kültür ayarı
var kultur = new CultureInfo("tr-TR");
kultur.NumberFormat.NumberDecimalSeparator = ".";
kultur.NumberFormat.CurrencyDecimalSeparator = ".";
kultur.NumberFormat.NumberGroupSeparator = ",";
kultur.NumberFormat.CurrencyGroupSeparator = ",";
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(kultur),
    SupportedCultures = new List<CultureInfo> { kultur },
    SupportedUICultures = new List<CultureInfo> { kultur }
});

// 5. Başlangıç verilerini (Roller, Admin hesabı, Örnek hizmet ve kayıtlar) yükle
await BaslangicVerisi.YukleAsync(app.Services);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

// Yetkilendirme ile korunan yerel MCP ucu (/mcp)
app.MapMcp("/mcp").RequireAuthorization(politika =>
{
    politika.AddAuthenticationSchemes(
        IdentityConstants.ApplicationScheme,
        McpTemelKimlikDogrulamaHandler.SemaAdi);
    politika.RequireAuthenticatedUser();
});

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
