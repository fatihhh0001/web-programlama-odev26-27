using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using web_projesi.Data;

namespace web_projesi.Controllers;

// Verilerini doğrudan yerel REST API (/api/klinik/...) uçlarından çeken raporlama ekranı Controller'ı
[Authorize(Roles = "Admin,Veteriner")]
public class RaporController : Controller
{
    private readonly KlinikDbContext _db;

    public RaporController(KlinikDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        // Filtre kutularında seçim kolaylığı için hizmet ve evcil hayvan listesi
        ViewBag.Hizmetler = await _db.KlinikHizmetler
            .OrderBy(h => h.HizmetAdi)
            .ToListAsync();

        ViewBag.Hayvanlar = await _db.EvcilHayvanlar
            .OrderBy(eh => eh.Ad)
            .ToListAsync();

        return View();
    }
}
