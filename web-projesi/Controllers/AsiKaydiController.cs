using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using web_projesi.Data;
using web_projesi.Models.Entities;
using web_projesi.Models.ViewModels;

namespace web_projesi.Controllers;

// Evcil hayvanların geçmiş ve yaklaşan aşı kayıtlarını yöneten Controller
[Authorize]
public class AsiKaydiController : Controller
{
    private readonly KlinikDbContext _db;
    private readonly UserManager<Kullanici> _kullaniciYoneticisi;

    public AsiKaydiController(KlinikDbContext db, UserManager<Kullanici> kullaniciYoneticisi)
    {
        _db = db;
        _kullaniciYoneticisi = kullaniciYoneticisi;
    }

    // Aşı kayıtlarını ve takvimini listele (Üye yalnızca kendi hayvanlarını, Admin ve Veteriner tümünü görür)
    [HttpGet]
    public async Task<IActionResult> Index(int? hayvanId = null)
    {
        bool tamYetkiliMi = User.IsInRole("Admin") || User.IsInRole("Veteriner");
        var kullaniciId = _kullaniciYoneticisi.GetUserId(User);

        // Eğer üye URL'den başka bir üyenin hayvanId parametresini göndermeye çalışırsa engelle
        if (hayvanId.HasValue && !tamYetkiliMi)
        {
            var secilenHayvan = await _db.EvcilHayvanlar.FindAsync(hayvanId.Value);
            if (secilenHayvan == null)
            {
                return NotFound();
            }
            if (secilenHayvan.SahipId != kullaniciId)
            {
                return Forbid();
            }
        }

        var sorgu = _db.AsiKayitlari
            .Include(a => a.EvcilHayvan)
                .ThenInclude(eh => eh!.Sahip)
            .AsQueryable();

        if (!tamYetkiliMi)
        {
            sorgu = sorgu.Where(a => a.EvcilHayvan != null && a.EvcilHayvan.SahipId == kullaniciId);
        }

        if (hayvanId.HasValue)
        {
            sorgu = sorgu.Where(a => a.EvcilHayvanId == hayvanId.Value);
        }

        // Filtreleme kutusu için erişilebilir hayvan listesini yükle
        var hayvanSorgusu = _db.EvcilHayvanlar.Include(eh => eh.Sahip).AsQueryable();
        if (!tamYetkiliMi)
        {
            hayvanSorgusu = hayvanSorgusu.Where(eh => eh.SahipId == kullaniciId);
        }

        var erisilebilirHayvanlar = await hayvanSorgusu
            .OrderBy(eh => eh.Ad)
            .Select(eh => new
            {
                eh.Id,
                GorunenAd = tamYetkiliMi && eh.Sahip != null
                    ? $"{eh.Ad} ({eh.Tur} - Sahibi: {eh.Sahip.AdSoyad})"
                    : $"{eh.Ad} ({eh.Tur})"
            })
            .ToListAsync();

        ViewBag.HayvanFiltreListesi = new SelectList(erisilebilirHayvanlar, "Id", "GorunenAd", hayvanId);
        ViewBag.SeciliHayvanId = hayvanId;

        var kayitlar = await sorgu
            .OrderBy(a => a.SonrakiDozTarihi == null)
            .ThenBy(a => a.SonrakiDozTarihi)
            .ThenByDescending(a => a.YapildigiTarih)
            .ToListAsync();

        return View(kayitlar);
    }

    // Aşı kaydı detay ekranı (Read - IDOR korumalı)
    [HttpGet]
    public async Task<IActionResult> Detay(int id)
    {
        var asi = await _db.AsiKayitlari
            .Include(a => a.EvcilHayvan)
                .ThenInclude(eh => eh!.Sahip)
            .FirstOrDefaultAsync(a => a.Id == id);

        if (asi == null)
        {
            return NotFound();
        }

        if (!User.IsInRole("Admin") && !User.IsInRole("Veteriner"))
        {
            var kullaniciId = _kullaniciYoneticisi.GetUserId(User);
            if (asi.EvcilHayvan?.SahipId != kullaniciId)
            {
                return Forbid();
            }
        }

        return View(asi);
    }

    // Yeni aşı kaydı ekleme formu (Create - GET)
    [HttpGet]
    [Authorize(Roles = "Admin,Veteriner")]
    public async Task<IActionResult> Ekle(int? hayvanId = null)
    {
        await HayvanSecimListesiniYukleAsync(hayvanId);
        return View(new AsiFormModeli
        {
            EvcilHayvanId = hayvanId ?? 0,
            YapildigiTarih = DateOnly.FromDateTime(DateTime.Today)
        });
    }

    // Yeni aşı kaydı kaydetme (Create - POST)
    [HttpPost]
    [Authorize(Roles = "Admin,Veteriner")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Ekle(AsiFormModeli model)
    {
        var hayvanVarMi = await _db.EvcilHayvanlar.AnyAsync(eh => eh.Id == model.EvcilHayvanId);
        if (!hayvanVarMi)
        {
            ModelState.AddModelError("EvcilHayvanId", "Seçilen evcil hayvan sistemde bulunamadı.");
        }

        if (model.SonrakiDozTarihi.HasValue && model.SonrakiDozTarihi.Value <= model.YapildigiTarih)
        {
            ModelState.AddModelError("SonrakiDozTarihi", "Bir sonraki doz tarihi, aşının yapıldığı tarihten sonra olmalıdır.");
        }

        if (!ModelState.IsValid)
        {
            await HayvanSecimListesiniYukleAsync(model.EvcilHayvanId);
            return View(model);
        }

        var yeniAsi = new AsiKaydi
        {
            EvcilHayvanId = model.EvcilHayvanId,
            AsiAdi = model.AsiAdi.Trim(),
            YapildigiTarih = model.YapildigiTarih,
            SonrakiDozTarihi = model.SonrakiDozTarihi,
            Notlar = model.Notlar?.Trim()
        };

        _db.AsiKayitlari.Add(yeniAsi);
        await _db.SaveChangesAsync();

        TempData["BilgiMesaji"] = $"'{yeniAsi.AsiAdi}' aşı kaydı başarıyla eklendi.";
        return RedirectToAction(nameof(Index));
    }

    // Aşı kaydı düzenleme formu (Update - GET)
    [HttpGet]
    [Authorize(Roles = "Admin,Veteriner")]
    public async Task<IActionResult> Duzenle(int id)
    {
        var asi = await _db.AsiKayitlari.FindAsync(id);
        if (asi == null)
        {
            return NotFound();
        }

        await HayvanSecimListesiniYukleAsync(asi.EvcilHayvanId);

        var model = new AsiFormModeli
        {
            Id = asi.Id,
            EvcilHayvanId = asi.EvcilHayvanId,
            AsiAdi = asi.AsiAdi,
            YapildigiTarih = asi.YapildigiTarih,
            SonrakiDozTarihi = asi.SonrakiDozTarihi,
            Notlar = asi.Notlar
        };

        return View(model);
    }

    // Aşı kaydı güncelleme (Update - POST)
    [HttpPost]
    [Authorize(Roles = "Admin,Veteriner")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Duzenle(int id, AsiFormModeli model)
    {
        if (id != model.Id)
        {
            return BadRequest();
        }

        var asi = await _db.AsiKayitlari.FindAsync(id);
        if (asi == null)
        {
            return NotFound();
        }

        var hayvanVarMi = await _db.EvcilHayvanlar.AnyAsync(eh => eh.Id == model.EvcilHayvanId);
        if (!hayvanVarMi)
        {
            ModelState.AddModelError("EvcilHayvanId", "Seçilen evcil hayvan sistemde bulunamadı.");
        }

        if (model.SonrakiDozTarihi.HasValue && model.SonrakiDozTarihi.Value <= model.YapildigiTarih)
        {
            ModelState.AddModelError("SonrakiDozTarihi", "Bir sonraki doz tarihi, aşının yapıldığı tarihten sonra olmalıdır.");
        }

        if (!ModelState.IsValid)
        {
            await HayvanSecimListesiniYukleAsync(model.EvcilHayvanId);
            return View(model);
        }

        asi.EvcilHayvanId = model.EvcilHayvanId;
        asi.AsiAdi = model.AsiAdi.Trim();
        asi.YapildigiTarih = model.YapildigiTarih;
        asi.SonrakiDozTarihi = model.SonrakiDozTarihi;
        asi.Notlar = model.Notlar?.Trim();

        await _db.SaveChangesAsync();

        TempData["BilgiMesaji"] = $"'{asi.AsiAdi}' aşı kaydı güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    // Aşı kaydı silme onay ekranı (Delete - GET)
    [HttpGet]
    [Authorize(Roles = "Admin,Veteriner")]
    public async Task<IActionResult> Sil(int id)
    {
        var asi = await _db.AsiKayitlari
            .Include(a => a.EvcilHayvan)
                .ThenInclude(eh => eh!.Sahip)
            .FirstOrDefaultAsync(a => a.Id == id);

        if (asi == null)
        {
            return NotFound();
        }

        return View(asi);
    }

    // Aşı kaydı silme işlemi (Delete - POST)
    [HttpPost, ActionName("Sil")]
    [Authorize(Roles = "Admin,Veteriner")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SilOnay(int id)
    {
        var asi = await _db.AsiKayitlari.FindAsync(id);
        if (asi == null)
        {
            return NotFound();
        }

        var asiAdi = asi.AsiAdi;
        _db.AsiKayitlari.Remove(asi);
        await _db.SaveChangesAsync();

        TempData["BilgiMesaji"] = $"'{asiAdi}' aşı kaydı sistemden silindi.";
        return RedirectToAction(nameof(Index));
    }

    // Formlarda evcil hayvan açılır listesini doldurur
    private async Task HayvanSecimListesiniYukleAsync(int? seciliHayvanId = null)
    {
        var hayvanlar = await _db.EvcilHayvanlar
            .Include(eh => eh.Sahip)
            .OrderBy(eh => eh.Ad)
            .Select(eh => new
            {
                eh.Id,
                GorunenAd = eh.Sahip != null
                    ? $"{eh.Ad} ({eh.Tur} - Sahibi: {eh.Sahip.AdSoyad})"
                    : $"{eh.Ad} ({eh.Tur})"
            })
            .ToListAsync();

        ViewBag.HayvanListesi = new SelectList(hayvanlar, "Id", "GorunenAd", seciliHayvanId);
    }
}
