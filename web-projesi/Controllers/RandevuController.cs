using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using web_projesi.Data;
using web_projesi.Models.Entities;
using web_projesi.Models.ViewModels;
using web_projesi.Services;

namespace web_projesi.Controllers;

// Randevu oluşturma (çakışma kontrollü), onay/ret ve muayene notu işlemlerini yöneten Controller
[Authorize]
public class RandevuController : Controller
{
    private readonly KlinikDbContext _db;
    private readonly IKlinikServisi _klinikServisi;
    private readonly UserManager<Kullanici> _kullaniciYoneticisi;

    public RandevuController(
        KlinikDbContext db,
        IKlinikServisi klinikServisi,
        UserManager<Kullanici> kullaniciYoneticisi)
    {
        _db = db;
        _klinikServisi = klinikServisi;
        _kullaniciYoneticisi = kullaniciYoneticisi;
    }

    // Randevuları role göre listele (Admin: tümü, Veteriner: kendi randevuları, Üye: kendi hayvanlarının randevuları)
    [HttpGet]
    public async Task<IActionResult> Index(RandevuDurumu? durum = null)
    {
        var kullaniciId = _kullaniciYoneticisi.GetUserId(User);

        var sorgu = _db.Randevular
            .Include(r => r.EvcilHayvan)
                .ThenInclude(eh => eh!.Sahip)
            .Include(r => r.Hekim)
            .Include(r => r.KlinikHizmet)
            .AsQueryable();

        if (User.IsInRole("Veteriner") && !User.IsInRole("Admin"))
        {
            sorgu = sorgu.Where(r => r.Hekim != null && r.Hekim.KullaniciId == kullaniciId);
        }
        else if (!User.IsInRole("Admin"))
        {
            sorgu = sorgu.Where(r => r.EvcilHayvan != null && r.EvcilHayvan.SahipId == kullaniciId);
        }

        if (durum.HasValue)
        {
            sorgu = sorgu.Where(r => r.Durum == durum.Value);
        }

        ViewBag.SeciliDurum = durum;

        var randevular = await sorgu
            .OrderByDescending(r => r.BaslangicZamani)
            .ToListAsync();

        return View(randevular);
    }

    // Randevu detayını görüntüle (IDOR ve hekim yetki korumalı)
    [HttpGet]
    public async Task<IActionResult> Detay(int id)
    {
        var randevu = await _db.Randevular
            .Include(r => r.EvcilHayvan)
                .ThenInclude(eh => eh!.Sahip)
            .Include(r => r.Hekim)
            .Include(r => r.KlinikHizmet)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (randevu == null)
        {
            return NotFound();
        }

        if (!ErisebilirMi(randevu))
        {
            return Forbid();
        }

        return View(randevu);
    }

    // Yeni randevu alma ekranı (Create - GET)
    [HttpGet]
    [Authorize(Roles = "Admin,Uye")]
    public async Task<IActionResult> Ekle(int? hizmetId = null, DateOnly? tarih = null)
    {
        var seciliTarih = tarih ?? DateOnly.FromDateTime(DateTime.Today.AddDays(1));
        var ilkHizmetId = hizmetId ?? await _db.KlinikHizmetler.OrderBy(h => h.HizmetAdi).Select(h => h.Id).FirstOrDefaultAsync();

        await FormListeleriniYukleAsync(seciliHizmetId: ilkHizmetId, seciliTarih: seciliTarih);

        return View(new RandevuFormModeli
        {
            KlinikHizmetId = ilkHizmetId,
            Tarih = seciliTarih,
            Saat = new TimeOnly(10, 0)
        });
    }

    // Yeni randevu kaydetme - Ortak KlinikServisi üzerinden mesai ve süre çakışma kontrollü (Create - POST)
    [HttpPost]
    [Authorize(Roles = "Admin,Uye")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Ekle(RandevuFormModeli model)
    {
        if (!ModelState.IsValid)
        {
            await FormListeleriniYukleAsync(model.EvcilHayvanId, model.KlinikHizmetId, model.HekimId, model.Tarih);
            return View(model);
        }

        var kullaniciId = _kullaniciYoneticisi.GetUserId(User);
        bool adminMi = User.IsInRole("Admin");
        var baslangicZamani = model.Tarih.ToDateTime(model.Saat);

        var sonuc = await _klinikServisi.RandevuOlusturAsync(
            model.EvcilHayvanId,
            model.HekimId,
            model.KlinikHizmetId,
            baslangicZamani,
            kullaniciId,
            adminMi);

        if (!sonuc.BasariliMi)
        {
            ViewBag.UyariMesaji = sonuc.Mesaj;
            ModelState.AddModelError(string.Empty, sonuc.Mesaj);
            await FormListeleriniYukleAsync(model.EvcilHayvanId, model.KlinikHizmetId, model.HekimId, model.Tarih);
            return View(model);
        }

        TempData["BilgiMesaji"] = sonuc.Mesaj;
        return RedirectToAction(nameof(Index));
    }

    // Randevu düzenleme formu (Update - GET, IDOR korumalı)
    [HttpGet]
    [Authorize(Roles = "Admin,Uye")]
    public async Task<IActionResult> Duzenle(int id)
    {
        var randevu = await _db.Randevular
            .Include(r => r.EvcilHayvan)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (randevu == null)
        {
            return NotFound();
        }

        if (!User.IsInRole("Admin"))
        {
            var kullaniciId = _kullaniciYoneticisi.GetUserId(User);
            if (randevu.EvcilHayvan?.SahipId != kullaniciId)
            {
                return Forbid();
            }

            if (randevu.Durum != RandevuDurumu.Bekliyor)
            {
                TempData["HataMesaji"] = "Yalnızca 'Bekliyor' durumundaki randevular düzenlenebilir.";
                return RedirectToAction(nameof(Detay), new { id });
            }
        }

        var tarih = DateOnly.FromDateTime(randevu.BaslangicZamani);
        await FormListeleriniYukleAsync(randevu.EvcilHayvanId, randevu.KlinikHizmetId, randevu.HekimId, tarih);

        return View(new RandevuFormModeli
        {
            Id = randevu.Id,
            EvcilHayvanId = randevu.EvcilHayvanId,
            KlinikHizmetId = randevu.KlinikHizmetId,
            HekimId = randevu.HekimId,
            Tarih = tarih,
            Saat = TimeOnly.FromDateTime(randevu.BaslangicZamani)
        });
    }

    // Randevu güncelleme (Update - POST, çakışma ve IDOR korumalı)
    [HttpPost]
    [Authorize(Roles = "Admin,Uye")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Duzenle(int id, RandevuFormModeli model)
    {
        if (id != model.Id)
        {
            return BadRequest();
        }

        if (!ModelState.IsValid)
        {
            await FormListeleriniYukleAsync(model.EvcilHayvanId, model.KlinikHizmetId, model.HekimId, model.Tarih);
            return View(model);
        }

        var kullaniciId = _kullaniciYoneticisi.GetUserId(User);
        bool adminMi = User.IsInRole("Admin");
        var baslangicZamani = model.Tarih.ToDateTime(model.Saat);

        var sonuc = await _klinikServisi.RandevuGuncelleAsync(
            id,
            model.EvcilHayvanId,
            model.HekimId,
            model.KlinikHizmetId,
            baslangicZamani,
            kullaniciId,
            adminMi);

        if (!sonuc.BasariliMi)
        {
            ViewBag.UyariMesaji = sonuc.Mesaj;
            ModelState.AddModelError(string.Empty, sonuc.Mesaj);
            await FormListeleriniYukleAsync(model.EvcilHayvanId, model.KlinikHizmetId, model.HekimId, model.Tarih);
            return View(model);
        }

        TempData["BilgiMesaji"] = sonuc.Mesaj;
        return RedirectToAction(nameof(Index));
    }

    // Admin veya ilgili Veteriner Hekimin randevuyu Onaylama / Reddetme işlemi
    [HttpPost]
    [Authorize(Roles = "Admin,Veteriner")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DurumDegistir(int id, RandevuDurumu yeniDurum)
    {
        var randevu = await _db.Randevular
            .Include(r => r.Hekim)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (randevu == null)
        {
            return NotFound();
        }

        // Veteriner yalnızca kendisine ait randevuyu onaylayabilir veya reddedebilir
        if (!User.IsInRole("Admin"))
        {
            var kullaniciId = _kullaniciYoneticisi.GetUserId(User);
            if (randevu.Hekim?.KullaniciId != kullaniciId)
            {
                return Forbid();
            }
        }

        if (yeniDurum != RandevuDurumu.Onaylandi && yeniDurum != RandevuDurumu.Reddedildi)
        {
            return BadRequest();
        }

        // Onaylanırken çakışan başka aktif randevu var mı son kez kontrol et
        if (yeniDurum == RandevuDurumu.Onaylandi)
        {
            bool cakismaVar = await _db.Randevular.AnyAsync(r =>
                r.Id != id
                && r.HekimId == randevu.HekimId
                && r.Durum != RandevuDurumu.Reddedildi
                && randevu.BaslangicZamani < r.BitisZamani
                && randevu.BitisZamani > r.BaslangicZamani);

            if (cakismaVar)
            {
                TempData["HataMesaji"] = "Bu saat aralığında hekimin başka bir aktif randevusu bulunduğu için onaylanamadı.";
                return RedirectToAction(nameof(Detay), new { id });
            }
        }

        randevu.Durum = yeniDurum;
        await _db.SaveChangesAsync();

        TempData["BilgiMesaji"] = yeniDurum == RandevuDurumu.Onaylandi
            ? "Randevu başarıyla onaylandı."
            : "Randevu reddedildi.";

        return RedirectToAction(nameof(Detay), new { id });
    }

    // Tamamlanan randevu için Veteriner Hekimin (veya Admin'in) muayene notu giriş ekranı (GET)
    [HttpGet]
    [Authorize(Roles = "Admin,Veteriner")]
    public async Task<IActionResult> MuayeneNotu(int id)
    {
        var randevu = await _db.Randevular
            .Include(r => r.EvcilHayvan)
                .ThenInclude(eh => eh!.Sahip)
            .Include(r => r.Hekim)
            .Include(r => r.KlinikHizmet)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (randevu == null)
        {
            return NotFound();
        }

        if (!User.IsInRole("Admin"))
        {
            var kullaniciId = _kullaniciYoneticisi.GetUserId(User);
            if (randevu.Hekim?.KullaniciId != kullaniciId)
            {
                return Forbid();
            }
        }

        ViewBag.RandevuDetay = randevu;

        return View(new MuayeneNotuModeli
        {
            RandevuId = randevu.Id,
            Durum = randevu.Durum == RandevuDurumu.Tamamlandi ? RandevuDurumu.Tamamlandi : RandevuDurumu.Tamamlandi,
            MuayeneNotu = randevu.MuayeneNotu ?? string.Empty
        });
    }

    // Muayene notunu kaydetme ve randevuyu tamamlama (POST)
    [HttpPost]
    [Authorize(Roles = "Admin,Veteriner")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MuayeneNotu(int id, MuayeneNotuModeli model)
    {
        if (id != model.RandevuId)
        {
            return BadRequest();
        }

        var randevu = await _db.Randevular
            .Include(r => r.EvcilHayvan)
                .ThenInclude(eh => eh!.Sahip)
            .Include(r => r.Hekim)
            .Include(r => r.KlinikHizmet)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (randevu == null)
        {
            return NotFound();
        }

        if (!User.IsInRole("Admin"))
        {
            var kullaniciId = _kullaniciYoneticisi.GetUserId(User);
            if (randevu.Hekim?.KullaniciId != kullaniciId)
            {
                return Forbid();
            }
        }

        if (!ModelState.IsValid)
        {
            ViewBag.RandevuDetay = randevu;
            return View(model);
        }

        randevu.Durum = model.Durum;
        randevu.MuayeneNotu = model.MuayeneNotu.Trim();

        await _db.SaveChangesAsync();

        TempData["BilgiMesaji"] = "Hekim muayene notu kaydedildi ve randevu durumu güncellendi.";
        return RedirectToAction(nameof(Detay), new { id });
    }

    // Randevu silme / iptal onay ekranı (Delete - GET, IDOR korumalı)
    [HttpGet]
    [Authorize(Roles = "Admin,Uye")]
    public async Task<IActionResult> Sil(int id)
    {
        var randevu = await _db.Randevular
            .Include(r => r.EvcilHayvan)
            .Include(r => r.Hekim)
            .Include(r => r.KlinikHizmet)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (randevu == null)
        {
            return NotFound();
        }

        if (!User.IsInRole("Admin"))
        {
            var kullaniciId = _kullaniciYoneticisi.GetUserId(User);
            if (randevu.EvcilHayvan?.SahipId != kullaniciId)
            {
                return Forbid();
            }
        }

        return View(randevu);
    }

    // Randevu silme işlemi (Delete - POST, IDOR korumalı)
    [HttpPost, ActionName("Sil")]
    [Authorize(Roles = "Admin,Uye")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SilOnay(int id)
    {
        var randevu = await _db.Randevular
            .Include(r => r.EvcilHayvan)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (randevu == null)
        {
            return NotFound();
        }

        if (!User.IsInRole("Admin"))
        {
            var kullaniciId = _kullaniciYoneticisi.GetUserId(User);
            if (randevu.EvcilHayvan?.SahipId != kullaniciId)
            {
                return Forbid();
            }

            if (randevu.Durum == RandevuDurumu.Tamamlandi)
            {
                TempData["HataMesaji"] = "Tamamlanmış ve muayene kaydı girilmiş randevular silinemez.";
                return RedirectToAction(nameof(Index));
            }
        }

        _db.Randevular.Remove(randevu);
        await _db.SaveChangesAsync();

        TempData["BilgiMesaji"] = "Randevu kaydı sistemden silindi.";
        return RedirectToAction(nameof(Index));
    }

    // Kullanıcının ilgili randevu kaydını görmeye yetkisi var mı kontrol eder
    private bool ErisebilirMi(Randevu randevu)
    {
        if (User.IsInRole("Admin"))
        {
            return true;
        }

        var kullaniciId = _kullaniciYoneticisi.GetUserId(User);

        if (User.IsInRole("Veteriner"))
        {
            return randevu.Hekim?.KullaniciId == kullaniciId;
        }

        return randevu.EvcilHayvan?.SahipId == kullaniciId;
    }

    // Randevu formlarındaki açılır listeleri ve o günkü boş saat rehberini yükler
    private async Task FormListeleriniYukleAsync(
        int? seciliHayvanId = null,
        int? seciliHizmetId = null,
        int? seciliHekimId = null,
        DateOnly? seciliTarih = null)
    {
        bool adminMi = User.IsInRole("Admin");
        var kullaniciId = _kullaniciYoneticisi.GetUserId(User);

        var hayvanSorgu = _db.EvcilHayvanlar.Include(eh => eh.Sahip).AsQueryable();
        if (!adminMi)
        {
            hayvanSorgu = hayvanSorgu.Where(eh => eh.SahipId == kullaniciId);
        }

        var hayvanlar = await hayvanSorgu
            .OrderBy(eh => eh.Ad)
            .Select(eh => new
            {
                eh.Id,
                GorunenAd = adminMi && eh.Sahip != null
                    ? $"{eh.Ad} ({eh.Tur} - Sahibi: {eh.Sahip.AdSoyad})"
                    : $"{eh.Ad} ({eh.Tur} / {eh.Irk})"
            })
            .ToListAsync();

        var hizmetler = await _db.KlinikHizmetler
            .OrderBy(h => h.HizmetAdi)
            .Select(h => new
            {
                h.Id,
                GorunenAd = $"{h.HizmetAdi} ({h.SureDakika} dk - {h.Ucret:N2} TL)"
            })
            .ToListAsync();

        var hekimlerHam = await _db.Hekimler
            .Include(h => h.VerdigiHizmetler)
            .OrderBy(h => h.AdSoyad)
            .ToListAsync();

        var hekimler = hekimlerHam
            .Select(h => new
            {
                h.Id,
                GorunenAd = $"{h.AdSoyad} ({h.MesaiBaslangic:HH:mm}-{h.MesaiBitis:HH:mm}) - [{string.Join(", ", h.VerdigiHizmetler.Select(vh => vh.HizmetAdi))}]"
            })
            .ToList();

        ViewBag.HayvanListesi = new SelectList(hayvanlar, "Id", "GorunenAd", seciliHayvanId);
        ViewBag.HayvanSayisi = hayvanlar.Count;
        ViewBag.HizmetListesi = new SelectList(hizmetler, "Id", "GorunenAd", seciliHizmetId);
        ViewBag.HekimListesi = new SelectList(hekimler, "Id", "GorunenAd", seciliHekimId);

        if (seciliHizmetId.HasValue && seciliHizmetId.Value > 0 && seciliTarih.HasValue)
        {
            ViewBag.UygunSaatler = await _klinikServisi.UygunHekimVeSaatleriGetirAsync(
                seciliHizmetId.Value,
                seciliTarih.Value);
        }
    }
}
