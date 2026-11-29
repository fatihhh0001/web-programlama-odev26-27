using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using web_projesi.Data;
using web_projesi.Models.Entities;
using web_projesi.Models.ViewModels;

namespace web_projesi.Controllers;

// Evcil hayvan kayıtlarının rol ve sahiplik yetkisine (IDOR koruması) göre yönetildiği Controller
[Authorize]
public class EvcilHayvanController : Controller
{
    private readonly KlinikDbContext _db;
    private readonly UserManager<Kullanici> _kullaniciYoneticisi;

    public EvcilHayvanController(KlinikDbContext db, UserManager<Kullanici> kullaniciYoneticisi)
    {
        _db = db;
        _kullaniciYoneticisi = kullaniciYoneticisi;
    }

    // Evcil hayvanları listele (Üye yalnızca kendininkileri, Admin ve Veteriner tümünü görür)
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var sorgu = _db.EvcilHayvanlar
            .Include(eh => eh.Sahip)
            .Include(eh => eh.AsiKayitlari)
            .Include(eh => eh.Randevular)
            .AsQueryable();

        if (!User.IsInRole("Admin") && !User.IsInRole("Veteriner"))
        {
            var kullaniciId = _kullaniciYoneticisi.GetUserId(User);
            sorgu = sorgu.Where(eh => eh.SahipId == kullaniciId);
        }

        var hayvanlar = await sorgu
            .OrderBy(eh => eh.Ad)
            .ToListAsync();

        return View(hayvanlar);
    }

    // Evcil hayvan detayını, aşı geçmişini ve randevularını görüntüle (IDOR korumalı)
    [HttpGet]
    public async Task<IActionResult> Detay(int id)
    {
        var hayvan = await _db.EvcilHayvanlar
            .Include(eh => eh.Sahip)
            .Include(eh => eh.AsiKayitlari)
            .Include(eh => eh.Randevular)
                .ThenInclude(r => r.KlinikHizmet)
            .Include(eh => eh.Randevular)
                .ThenInclude(r => r.Hekim)
            .FirstOrDefaultAsync(eh => eh.Id == id);

        if (hayvan == null)
        {
            return NotFound();
        }

        // Üye rolündeki bir kullanıcı adres çubuğundan ID değiştirerek başkasının hayvanını göremez
        if (!User.IsInRole("Admin") && !User.IsInRole("Veteriner"))
        {
            var kullaniciId = _kullaniciYoneticisi.GetUserId(User);
            if (hayvan.SahipId != kullaniciId)
            {
                return Forbid();
            }
        }

        return View(hayvan);
    }

    // Yeni evcil hayvan ekleme formu (Create - GET)
    [HttpGet]
    [Authorize(Roles = "Admin,Uye")]
    public async Task<IActionResult> Ekle()
    {
        if (User.IsInRole("Admin"))
        {
            await SahipleriYukleAsync();
        }

        return View(new EvcilHayvanFormModeli());
    }

    // Yeni evcil hayvan kaydetme (Create - POST)
    [HttpPost]
    [Authorize(Roles = "Admin,Uye")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Ekle(EvcilHayvanFormModeli model)
    {
        if (model.DogumTarihi > DateOnly.FromDateTime(DateTime.Today))
        {
            ModelState.AddModelError("DogumTarihi", "Doğum tarihi gelecekte bir tarih olamaz.");
        }

        string atanacakSahipId;
        if (User.IsInRole("Admin"))
        {
            if (string.IsNullOrWhiteSpace(model.SahipId))
            {
                ModelState.AddModelError("SahipId", "Lütfen hayvanın sahibini seçiniz.");
            }
            atanacakSahipId = model.SahipId ?? string.Empty;
        }
        else
        {
            // Üye kendi adına kayıt açar; dışarıdan SahipId parametresi kabul edilmez
            atanacakSahipId = _kullaniciYoneticisi.GetUserId(User)!;
        }

        if (!ModelState.IsValid)
        {
            if (User.IsInRole("Admin"))
            {
                await SahipleriYukleAsync(model.SahipId);
            }
            return View(model);
        }

        var yeniHayvan = new EvcilHayvan
        {
            Ad = model.Ad.Trim(),
            Tur = model.Tur.Trim(),
            Irk = model.Irk.Trim(),
            DogumTarihi = model.DogumTarihi,
            Kilo = model.Kilo,
            SahipId = atanacakSahipId
        };

        _db.EvcilHayvanlar.Add(yeniHayvan);
        await _db.SaveChangesAsync();

        TempData["BilgiMesaji"] = $"'{yeniHayvan.Ad}' isimli evcil hayvan başarıyla kaydedildi.";
        return RedirectToAction(nameof(Index));
    }

    // Evcil hayvan düzenleme formu (Update - GET, IDOR korumalı)
    [HttpGet]
    [Authorize(Roles = "Admin,Uye")]
    public async Task<IActionResult> Duzenle(int id)
    {
        var hayvan = await _db.EvcilHayvanlar.FindAsync(id);
        if (hayvan == null)
        {
            return NotFound();
        }

        if (!User.IsInRole("Admin"))
        {
            var kullaniciId = _kullaniciYoneticisi.GetUserId(User);
            if (hayvan.SahipId != kullaniciId)
            {
                return Forbid();
            }
        }
        else
        {
            await SahipleriYukleAsync(hayvan.SahipId);
        }

        var model = new EvcilHayvanFormModeli
        {
            Id = hayvan.Id,
            Ad = hayvan.Ad,
            Tur = hayvan.Tur,
            Irk = hayvan.Irk,
            DogumTarihi = hayvan.DogumTarihi,
            Kilo = hayvan.Kilo,
            SahipId = hayvan.SahipId
        };

        return View(model);
    }

    // Evcil hayvan güncelleme (Update - POST, IDOR korumalı)
    [HttpPost]
    [Authorize(Roles = "Admin,Uye")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Duzenle(int id, EvcilHayvanFormModeli model)
    {
        if (id != model.Id)
        {
            return BadRequest();
        }

        var hayvan = await _db.EvcilHayvanlar.FindAsync(id);
        if (hayvan == null)
        {
            return NotFound();
        }

        if (!User.IsInRole("Admin"))
        {
            var kullaniciId = _kullaniciYoneticisi.GetUserId(User);
            if (hayvan.SahipId != kullaniciId)
            {
                return Forbid();
            }
        }
        else if (string.IsNullOrWhiteSpace(model.SahipId))
        {
            ModelState.AddModelError("SahipId", "Lütfen hayvanın sahibini seçiniz.");
        }

        if (model.DogumTarihi > DateOnly.FromDateTime(DateTime.Today))
        {
            ModelState.AddModelError("DogumTarihi", "Doğum tarihi gelecekte bir tarih olamaz.");
        }

        if (!ModelState.IsValid)
        {
            if (User.IsInRole("Admin"))
            {
                await SahipleriYukleAsync(model.SahipId);
            }
            return View(model);
        }

        hayvan.Ad = model.Ad.Trim();
        hayvan.Tur = model.Tur.Trim();
        hayvan.Irk = model.Irk.Trim();
        hayvan.DogumTarihi = model.DogumTarihi;
        hayvan.Kilo = model.Kilo;

        if (User.IsInRole("Admin") && !string.IsNullOrWhiteSpace(model.SahipId))
        {
            hayvan.SahipId = model.SahipId;
        }

        await _db.SaveChangesAsync();

        TempData["BilgiMesaji"] = $"'{hayvan.Ad}' bilgileri güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    // Evcil hayvan silme onay ekranı (Delete - GET, IDOR korumalı)
    [HttpGet]
    [Authorize(Roles = "Admin,Uye")]
    public async Task<IActionResult> Sil(int id)
    {
        var hayvan = await _db.EvcilHayvanlar
            .Include(eh => eh.Sahip)
            .Include(eh => eh.AsiKayitlari)
            .Include(eh => eh.Randevular)
            .FirstOrDefaultAsync(eh => eh.Id == id);

        if (hayvan == null)
        {
            return NotFound();
        }

        if (!User.IsInRole("Admin"))
        {
            var kullaniciId = _kullaniciYoneticisi.GetUserId(User);
            if (hayvan.SahipId != kullaniciId)
            {
                return Forbid();
            }
        }

        return View(hayvan);
    }

    // Evcil hayvan silme işlemi (Delete - POST, IDOR korumalı)
    [HttpPost, ActionName("Sil")]
    [Authorize(Roles = "Admin,Uye")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SilOnay(int id)
    {
        var hayvan = await _db.EvcilHayvanlar.FindAsync(id);
        if (hayvan == null)
        {
            return NotFound();
        }

        if (!User.IsInRole("Admin"))
        {
            var kullaniciId = _kullaniciYoneticisi.GetUserId(User);
            if (hayvan.SahipId != kullaniciId)
            {
                return Forbid();
            }
        }

        var silinenAd = hayvan.Ad;
        _db.EvcilHayvanlar.Remove(hayvan);
        await _db.SaveChangesAsync();

        TempData["BilgiMesaji"] = $"'{silinenAd}' kaydı sistemden silindi.";
        return RedirectToAction(nameof(Index));
    }

    // Admin için hayvan sahibi (Üye) seçim listesini hazırlar
    private async Task SahipleriYukleAsync(string? seciliSahipId = null)
    {
        var uyeler = await _kullaniciYoneticisi.GetUsersInRoleAsync("Uye");
        var siraliUyeler = uyeler
            .OrderBy(u => u.AdSoyad)
            .Select(u => new
            {
                u.Id,
                GorunenAd = $"{u.AdSoyad} ({u.Email})"
            })
            .ToList();

        ViewBag.SahipListesi = new SelectList(siraliUyeler, "Id", "GorunenAd", seciliSahipId);
    }
}
