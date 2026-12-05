using HavuzArac.Altyapi;
using HavuzArac.Data;
using HavuzArac.Models.Formlar;
using HavuzArac.Models.Varliklar;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace HavuzArac.Controllers;

/// <summary>
/// Müsaitsizlik (izin, seyahat...) CRUD.
///
/// YETKİ: sürücü yalnızca KENDİ kayıtlarını görür ve değiştirir; filo
/// yöneticisi herkesinkini. Bir sürücü başkasının kaydının Id'sini adres
/// çubuğuna yazarsa 403 alır — kontrol yalnızca arayüzde değil sunucudadır.
///
/// Ekleme ve silme AJAX ile yapılır (wwwroot/js/musaitsizlik.js); düzenleme
/// klasik form sayfasıdır.
/// </summary>
[Authorize(Roles = Roller.SurucuVeYonetici)]
public class MusaitsizlikController(HavuzAracContext db) : Controller
{
    // READ
    public async Task<IActionResult> Index()
    {
        var sorgu = db.Musaitsizlik.AsNoTracking().Include(m => m.Kullanici).AsQueryable();
        if (!User.YoneticiMi())
            sorgu = sorgu.Where(m => m.KullaniciId == User.KullaniciId());

        var kayitlar = await sorgu.OrderByDescending(m => m.BaslangicTarihi).ToListAsync();
        await SurucuListesiHazirlaAsync();
        ViewBag.Form = new MusaitsizlikFormModel { BaslangicTarihi = Saat.Bugun, BitisTarihi = Saat.Bugun };
        return View(kayitlar);
    }

    // CREATE (AJAX)
    [HttpPost]
    public async Task<IActionResult> Ekle(MusaitsizlikFormModel model)
    {
        var kullaniciId = HedefKullanici(model);
        if (!await db.Kullanici.AnyAsync(k => k.Id == kullaniciId && k.RotasyonSirasi != null))
            ModelState.AddModelError(nameof(model.KullaniciId), "Rotasyondaki bir sürücü seçin.");

        if (!ModelState.IsValid)
        {
            var hatalar = ModelState.Where(x => x.Value!.Errors.Count > 0)
                .ToDictionary(x => x.Key, x => x.Value!.Errors.Select(e => e.ErrorMessage).ToArray());
            return BadRequest(new { hatalar });
        }

        var kayit = new Musaitsizlik
        {
            KullaniciId = kullaniciId,
            BaslangicTarihi = model.BaslangicTarihi!.Value,
            BitisTarihi = model.BitisTarihi!.Value,
            Neden = model.Neden,
            Aciklama = string.IsNullOrWhiteSpace(model.Aciklama) ? null : model.Aciklama.Trim(),
            OlusturmaTarihi = Saat.Simdi,
        };
        db.Musaitsizlik.Add(kayit);
        await db.SaveChangesAsync();
        await db.Entry(kayit).Reference(k => k.Kullanici).LoadAsync();

        // Sayfaya eklenecek tablo satırının HTML'i döner
        return PartialView("_Satir", kayit);
    }

    // UPDATE (klasik form)
    [HttpGet]
    public async Task<IActionResult> Duzenle(int id)
    {
        var kayit = await db.Musaitsizlik.FindAsync(id);
        if (kayit is null) return NotFound();
        if (!YetkiliMi(kayit)) return Forbid();

        await SurucuListesiHazirlaAsync();
        return View(new MusaitsizlikFormModel
        {
            Id = kayit.Id, KullaniciId = kayit.KullaniciId,
            BaslangicTarihi = kayit.BaslangicTarihi, BitisTarihi = kayit.BitisTarihi,
            Neden = kayit.Neden, Aciklama = kayit.Aciklama,
        });
    }

    [HttpPost]
    public async Task<IActionResult> Duzenle(int id, MusaitsizlikFormModel model)
    {
        if (id != model.Id) return BadRequest();
        var kayit = await db.Musaitsizlik.FindAsync(id);
        if (kayit is null) return NotFound();
        if (!YetkiliMi(kayit)) return Forbid();

        if (!ModelState.IsValid)
        {
            await SurucuListesiHazirlaAsync();
            return View(model);
        }

        if (User.YoneticiMi() && model.KullaniciId is not null) kayit.KullaniciId = model.KullaniciId.Value;
        kayit.BaslangicTarihi = model.BaslangicTarihi!.Value;
        kayit.BitisTarihi = model.BitisTarihi!.Value;
        kayit.Neden = model.Neden;
        kayit.Aciklama = string.IsNullOrWhiteSpace(model.Aciklama) ? null : model.Aciklama.Trim();
        await db.SaveChangesAsync();

        TempData["Basari"] = "Müsaitsizlik kaydı güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    // DELETE (AJAX)
    [HttpPost]
    public async Task<IActionResult> Sil(int id)
    {
        var kayit = await db.Musaitsizlik.FindAsync(id);
        if (kayit is null) return NotFound();
        if (!YetkiliMi(kayit)) return Forbid();

        db.Musaitsizlik.Remove(kayit);
        await db.SaveChangesAsync();
        return Json(new { silindi = true });
    }

    // ------------------------------------------------------------ yardımcı

    private bool YetkiliMi(Musaitsizlik kayit) =>
        User.YoneticiMi() || kayit.KullaniciId == User.KullaniciId();

    /// <summary>Sürücü her zaman kendi adına kayıt girer; formdan gelen Id yok sayılır.</summary>
    private int HedefKullanici(MusaitsizlikFormModel model) =>
        User.YoneticiMi() && model.KullaniciId is not null ? model.KullaniciId.Value : User.KullaniciId();

    private async Task SurucuListesiHazirlaAsync()
    {
        if (!User.YoneticiMi()) return;
        var surucular = await db.Kullanici.AsNoTracking()
            .Where(k => k.RotasyonSirasi != null)
            .OrderBy(k => k.RotasyonSirasi)
            .ToListAsync();
        ViewBag.Suruculer = new SelectList(surucular, "Id", "AdSoyad", User.KullaniciId());
    }
}
