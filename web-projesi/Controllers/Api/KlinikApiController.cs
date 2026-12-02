using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using web_projesi.Models.Dtos;
using web_projesi.Models.Entities;
using web_projesi.Services;

namespace web_projesi.Controllers.Api;

// Ortak iş katmanını (IKlinikServisi) kullanarak DTO ve uygun HTTP durum kodlarıyla veri sunan REST API
[ApiController]
[Route("api/klinik")]
public class KlinikApiController : ControllerBase
{
    private readonly IKlinikServisi _klinikServisi;
    private readonly UserManager<Kullanici> _kullaniciYoneticisi;

    public KlinikApiController(IKlinikServisi klinikServisi, UserManager<Kullanici> kullaniciYoneticisi)
    {
        _klinikServisi = klinikServisi;
        _kullaniciYoneticisi = kullaniciYoneticisi;
    }

    // 1. Tüm veteriner hekimleri listeleme (İsteğe bağlı uzmanlık alanı LINQ filtresiyle)
    // Örnek: GET /api/klinik/hekimler?uzmanlik=Cerrahi
    [HttpGet("hekimler")]
    public async Task<ActionResult<List<HekimListeDto>>> HekimleriGetir([FromQuery] string? uzmanlik = null)
    {
        var hekimler = await _klinikServisi.TumHekimleriGetirAsync();

        if (!string.IsNullOrWhiteSpace(uzmanlik))
        {
            var aranan = uzmanlik.Trim().ToLower();
            hekimler = hekimler
                .Where(h => h.UzmanlikAlani.ToLower().Contains(aranan))
                .ToList();
        }

        return Ok(hekimler); // 200 OK
    }

    // 2. Belirli bir tarihte, seçilen hizmet için uygun hekimleri ve boş saat dilimlerini getirme
    // Örnek: GET /api/klinik/uygun-hekimler?hizmetId=1&tarih=2026-12-05
    [HttpGet("uygun-hekimler")]
    public async Task<ActionResult<List<HekimUygunSaatDto>>> UygunHekimleriGetir(
        [FromQuery] int hizmetId,
        [FromQuery] string? tarih)
    {
        if (hizmetId <= 0 || string.IsNullOrWhiteSpace(tarih) || !DateOnly.TryParse(tarih, out var secilenTarih))
        {
            return BadRequest(new
            {
                hata = "Geçerli bir 'hizmetId' ve 'tarih' (yyyy-MM-dd formatında) parametresi gönderilmelidir."
            }); // 400 Bad Request
        }

        var uygunListe = await _klinikServisi.UygunHekimVeSaatleriGetirAsync(hizmetId, secilenTarih);
        return Ok(uygunListe); // 200 OK
    }

    // 3. Bir evcil hayvanın aşı geçmişini ve yaklaşan aşılarını getirme (Yetki kontrollü)
    // Örnek: GET /api/klinik/asi-takvimi/1
    [Authorize]
    [HttpGet("asi-takvimi/{hayvanId:int}")]
    public async Task<ActionResult<HayvanAsiTakvimDto>> AsiTakvimiGetir(int hayvanId)
    {
        if (hayvanId <= 0)
        {
            return BadRequest(new { hata = "Geçersiz evcil hayvan numarası." }); // 400 Bad Request
        }

        var kullaniciId = _kullaniciYoneticisi.GetUserId(User);
        bool tamYetkiliMi = User.IsInRole("Admin") || User.IsInRole("Veteriner");

        var takvim = await _klinikServisi.HayvanAsiTakvimiGetirAsync(
            hayvanId,
            null,
            kullaniciId,
            tamYetkiliMi);

        if (takvim == null)
        {
            return NotFound(new
            {
                hata = "Belirtilen evcil hayvan bulunamadı veya bu kaydı görüntüleme yetkiniz yok."
            }); // 404 Not Found
        }

        return Ok(takvim); // 200 OK
    }

    // 4. Hizmet türüne göre randevu sayısı ve toplam ciro raporu (LINQ filtreleme ile)
    // Örnek: GET /api/klinik/rapor/hizmet-ciro?minRandevu=0
    [Authorize(Roles = "Admin,Veteriner")]
    [HttpGet("rapor/hizmet-ciro")]
    public async Task<ActionResult<List<HizmetCiroRaporDto>>> HizmetCiroRaporuGetir([FromQuery] int minRandevu = 0)
    {
        if (minRandevu < 0)
        {
            return BadRequest(new { hata = "Minimum randevu sayısı negatif olamaz." }); // 400 Bad Request
        }

        var rapor = await _klinikServisi.HizmetBazliCiroRaporuGetirAsync();

        if (minRandevu > 0)
        {
            rapor = rapor
                .Where(r => r.ToplamRandevuSayisi >= minRandevu)
                .ToList();
        }

        return Ok(rapor); // 200 OK
    }

    // 5. REST API üzerinden "Bekliyor" durumunda randevu oluşturma (201 Created veya çakışma varsa 400 Bad Request)
    // Örnek: POST /api/klinik/randevular
    [Authorize(Roles = "Admin,Uye")]
    [HttpPost("randevular")]
    public async Task<ActionResult<IslemSonucuDto>> RandevuOlustur([FromBody] RandevuApiIstekDto? istek)
    {
        if (istek == null || istek.EvcilHayvanId <= 0 || istek.HekimId <= 0 || istek.KlinikHizmetId <= 0)
        {
            return BadRequest(IslemSonucuDto.Hatali("Eksik veya geçersiz randevu bilgileri gönderildi.")); // 400 Bad Request
        }

        var kullaniciId = _kullaniciYoneticisi.GetUserId(User);
        bool adminMi = User.IsInRole("Admin");

        var sonuc = await _klinikServisi.RandevuOlusturAsync(
            istek.EvcilHayvanId,
            istek.HekimId,
            istek.KlinikHizmetId,
            istek.BaslangicZamani,
            kullaniciId,
            adminMi);

        if (!sonuc.BasariliMi)
        {
            return BadRequest(sonuc); // 400 Bad Request
        }

        return StatusCode(StatusCodes.Status201Created, sonuc); // 201 Created
    }
}
