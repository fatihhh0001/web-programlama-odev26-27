using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using web_projesi.Models.Entities;

namespace web_projesi.Mcp;

// MCP istemcilerinin (MCP Inspector, VS Code vb.) yerel kullanıcı e-posta ve şifresiyle
// dış bir token/abonelik gerektirmeden güvenli kimlik doğrulaması yapmasını sağlayan sınıf
public class McpTemelKimlikDogrulamaHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SemaAdi = "McpBasic";
    private readonly UserManager<Kullanici> _kullaniciYoneticisi;

    public McpTemelKimlikDogrulamaHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        UserManager<Kullanici> kullaniciYoneticisi)
        : base(options, logger, encoder)
    {
        _kullaniciYoneticisi = kullaniciYoneticisi;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("Authorization", out var yetkiBasligi))
        {
            return AuthenticateResult.NoResult();
        }

        if (!AuthenticationHeaderValue.TryParse(yetkiBasligi, out var ayristirilan) ||
            !string.Equals(ayristirilan.Scheme, "Basic", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(ayristirilan.Parameter))
        {
            return AuthenticateResult.NoResult();
        }

        string cozulmusBilgi;
        try
        {
            var baytlar = Convert.FromBase64String(ayristirilan.Parameter);
            cozulmusBilgi = Encoding.UTF8.GetString(baytlar);
        }
        catch
        {
            return AuthenticateResult.Fail("Geçersiz Authorization başlığı formatı.");
        }

        var ayiriciIndeks = cozulmusBilgi.IndexOf(':');
        if (ayiriciIndeks <= 0)
        {
            return AuthenticateResult.Fail("E-posta ve şifre bilgisi eksik.");
        }

        var eposta = cozulmusBilgi[..ayiriciIndeks].Trim();
        var sifre = cozulmusBilgi[(ayiriciIndeks + 1)..];

        var kullanici = await _kullaniciYoneticisi.FindByEmailAsync(eposta);
        if (kullanici == null || !await _kullaniciYoneticisi.CheckPasswordAsync(kullanici, sifre))
        {
            return AuthenticateResult.Fail("E-posta adresi veya şifre hatalı.");
        }

        var roller = await _kullaniciYoneticisi.GetRolesAsync(kullanici);
        var talepler = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, kullanici.Id),
            new(ClaimTypes.Name, kullanici.UserName ?? kullanici.Email ?? eposta),
            new(ClaimTypes.Email, kullanici.Email ?? eposta)
        };

        foreach (var rol in roller)
        {
            talepler.Add(new Claim(ClaimTypes.Role, rol));
        }

        var kimlik = new ClaimsIdentity(talepler, SemaAdi);
        var kullaniciPrensibi = new ClaimsPrincipal(kimlik);
        var bilet = new AuthenticationTicket(kullaniciPrensibi, SemaAdi);

        return AuthenticateResult.Success(bilet);
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.Append("WWW-Authenticate", "Basic realm=\"PatiKlinikMcp\"");
        return Task.CompletedTask;
    }
}
