using System.ComponentModel;
using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using ModelContextProtocol.Server;
using web_projesi.Services;

namespace web_projesi.Mcp;

// Yapay zekâ asistanlarının çağırabileceği ve MVC/REST API ile aynı servis katmanını (IKlinikServisi) kullanan MCP araçları
[McpServerToolType]
[Authorize]
public class KlinikMcpAraclari
{
    private static readonly JsonSerializerOptions JsonAyarlari = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly IKlinikServisi _klinikServisi;
    private readonly IHttpContextAccessor _httpBaglamErisimcisi;

    public KlinikMcpAraclari(IKlinikServisi klinikServisi, IHttpContextAccessor httpBaglamErisimcisi)
    {
        _klinikServisi = klinikServisi;
        _httpBaglamErisimcisi = httpBaglamErisimcisi;
    }

    // 1. Araç: O gün seçilen hizmet için boş olan veteriner hekim ve saatleri listeler
    [McpServerTool(Name = "uygun_saatler", ReadOnly = true)]
    [Description("Belirtilen hizmet numarası (hizmetId) ve tarihte (yyyy-MM-dd) müsait olan veteriner hekimleri ve boş saat dilimlerini listeler.")]
    public async Task<string> UygunSaatler(
        [Description("Alınmak istenen klinik hizmetinin ID numarası (Örn: 1 = Genel Muayene, 2 = Aşı Uygulaması)")] int hizmetId,
        [Description("Sorgulanacak randevu tarihi (yyyy-MM-dd formatında, Örn: 2026-12-10)")] string tarih)
    {
        if (hizmetId <= 0 || !DateOnly.TryParse(tarih, out var secilenTarih))
        {
            return "Hata: Geçerli bir 'hizmetId' (pozitif tam sayı) ve 'tarih' (yyyy-MM-dd) girmelisiniz.";
        }

        var sonuc = await _klinikServisi.UygunHekimVeSaatleriGetirAsync(hizmetId, secilenTarih);
        if (sonuc.Count == 0)
        {
            return $"{secilenTarih:yyyy-MM-dd} tarihinde {hizmetId} numaralı hizmet için uygun hekim veya boş saat bulunamadı.";
        }

        return JsonSerializer.Serialize(sonuc, JsonAyarlari);
    }

    // 2. Araç: İlgili kullanıcının evcil hayvanına ait geçmiş ve yaklaşan aşıları döner
    [McpServerTool(Name = "asi_takvimi", ReadOnly = true)]
    [Description("Oturum açmış kullanıcıya ait evcil hayvanın geçmiş aşı kayıtlarını ve yaklaşan bir sonraki aşı tarihlerini getirir.")]
    public async Task<string> AsiTakvimi(
        [Description("Evcil hayvanın adı (Örn: Pamuk)")] string hayvanAdi)
    {
        var kullanici = _httpBaglamErisimcisi.HttpContext?.User;
        if (kullanici?.Identity == null || !kullanici.Identity.IsAuthenticated)
        {
            return "Hata: Bu aracı kullanmak için kimlik doğrulaması yapılmalıdır.";
        }

        var kullaniciId = kullanici.FindFirstValue(ClaimTypes.NameIdentifier);
        bool tamYetkiliMi = kullanici.IsInRole("Admin") || kullanici.IsInRole("Veteriner");

        var takvim = await _klinikServisi.HayvanAsiTakvimiGetirAsync(
            null,
            hayvanAdi,
            kullaniciId,
            tamYetkiliMi);

        if (takvim == null)
        {
            return $"Hesabınıza ait '{hayvanAdi}' isimli bir evcil hayvan kaydı bulunamadı.";
        }

        return JsonSerializer.Serialize(takvim, JsonAyarlari);
    }

    // 3. Araç (Veri Yazan Araç): "Bekliyor" durumunda yeni randevu oluşturur; çakışma varsa sebebini açıklar
    [McpServerTool(Name = "randevu_olustur", Destructive = false)]
    [Description("İlgili kullanıcının evcil hayvanı için seçilen hizmet, hekim ve tarih/saatte 'Bekliyor' durumunda randevu oluşturur; çakışma varsa nedenini açıklar.")]
    public async Task<string> RandevuOlustur(
        [Description("Randevu alınacak evcil hayvanın adı (Örn: Pamuk)")] string hayvanAdi,
        [Description("Alınacak klinik hizmetinin ID numarası (Örn: 1)")] int hizmetId,
        [Description("Seçilen veteriner hekimin ID numarası (Örn: 1)")] int hekimId,
        [Description("Randevu başlangıç tarih ve saati (yyyy-MM-dd HH:mm formatında, Örn: 2026-12-15 14:00)")] string tarihSaat)
    {
        var kullanici = _httpBaglamErisimcisi.HttpContext?.User;
        if (kullanici?.Identity == null || !kullanici.Identity.IsAuthenticated)
        {
            return "Hata: Randevu oluşturmak için kimlik doğrulaması yapılmalıdır.";
        }

        if (kullanici.IsInRole("Veteriner") && !kullanici.IsInRole("Admin"))
        {
            return "Hata: Randevu talebi yalnızca hayvan sahipleri (Üye) veya Admin tarafından oluşturulabilir.";
        }

        string[] kabulEdilenFormatlar = { "yyyy-MM-dd HH:mm", "yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "dd.MM.yyyy HH:mm" };
        if (!DateTime.TryParseExact(tarihSaat.Trim(), kabulEdilenFormatlar, CultureInfo.InvariantCulture, DateTimeStyles.None, out var baslangicZamani) &&
            !DateTime.TryParse(tarihSaat, CultureInfo.InvariantCulture, DateTimeStyles.None, out baslangicZamani))
        {
            return "Hata: Geçerli bir 'tarihSaat' formatı giriniz (Örn: 2026-12-15 14:00).";
        }

        var kullaniciId = kullanici.FindFirstValue(ClaimTypes.NameIdentifier);
        bool adminMi = kullanici.IsInRole("Admin");

        var sonuc = await _klinikServisi.RandevuOlusturIsimleAsync(
            hayvanAdi,
            hekimId,
            hizmetId,
            baslangicZamani,
            kullaniciId,
            adminMi);

        return JsonSerializer.Serialize(sonuc, JsonAyarlari);
    }
}
