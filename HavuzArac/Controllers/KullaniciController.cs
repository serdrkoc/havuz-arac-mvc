using HavuzArac.Altyapi;
using HavuzArac.Data;
using HavuzArac.Models.Formlar;
using HavuzArac.Models.Varliklar;
using HavuzArac.Servisler;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace HavuzArac.Controllers;

/// <summary>Kullanıcı CRUD ve rol atama — yalnızca filo yöneticisi.</summary>
[Authorize(Roles = Roller.FiloYoneticisi)]
public class KullaniciController(HavuzAracContext db, SifreServisi sifreler) : Controller
{
    // READ
    public async Task<IActionResult> Index()
    {
        var kullanicilar = await db.Kullanici.AsNoTracking()
            .Include(k => k.Rol)
            .OrderBy(k => k.RotasyonSirasi == null).ThenBy(k => k.RotasyonSirasi).ThenBy(k => k.AdSoyad)
            .ToListAsync();
        return View(kullanicilar);
    }

    // CREATE
    [HttpGet]
    public async Task<IActionResult> Olustur()
    {
        await RolleriHazirlaAsync();
        return View(new KullaniciFormModel { RolId = Roller.SurucuId, Aktif = true });
    }

    [HttpPost]
    public async Task<IActionResult> Olustur(KullaniciFormModel model)
    {
        if (string.IsNullOrWhiteSpace(model.Sifre))
            ModelState.AddModelError(nameof(model.Sifre), "Yeni kullanıcı için şifre zorunludur.");
        await KurallariDenetleAsync(model);
        if (!ModelState.IsValid)
        {
            await RolleriHazirlaAsync();
            return View(model);
        }

        var kullanici = new Kullanici { KayitTarihi = Saat.Simdi };
        FormdanAktar(model, kullanici);
        kullanici.SifreHash = sifreler.Ozetle(kullanici, model.Sifre!);
        db.Kullanici.Add(kullanici);
        await db.SaveChangesAsync();

        TempData["Basari"] = $"{kullanici.AdSoyad} eklendi.";
        return RedirectToAction(nameof(Index));
    }

    // UPDATE
    [HttpGet]
    public async Task<IActionResult> Duzenle(int id)
    {
        var k = await db.Kullanici.FindAsync(id);
        if (k is null) return NotFound();
        await RolleriHazirlaAsync();
        return View(new KullaniciFormModel
        {
            Id = k.Id, AdSoyad = k.AdSoyad, Eposta = k.Eposta, RolId = k.RolId,
            RotasyonSirasi = k.RotasyonSirasi, Aktif = k.Aktif,
        });
    }

    [HttpPost]
    public async Task<IActionResult> Duzenle(int id, KullaniciFormModel model)
    {
        if (id != model.Id) return BadRequest();
        var kullanici = await db.Kullanici.FindAsync(id);
        if (kullanici is null) return NotFound();

        // Yönetici kendini kilitleyemez: kendi rolünü düşüremez, kendini pasife alamaz.
        if (id == User.KullaniciId())
        {
            if (model.RolId != Roller.FiloYoneticisiId)
                ModelState.AddModelError(nameof(model.RolId), "Kendi yönetici rolünüzü kaldıramazsınız.");
            if (!model.Aktif)
                ModelState.AddModelError(nameof(model.Aktif), "Kendinizi pasife alamazsınız.");
        }
        await KurallariDenetleAsync(model);
        if (!ModelState.IsValid)
        {
            await RolleriHazirlaAsync();
            return View(model);
        }

        FormdanAktar(model, kullanici);
        var sifreDegisti = !string.IsNullOrWhiteSpace(model.Sifre);
        if (sifreDegisti)
            kullanici.SifreHash = sifreler.Ozetle(kullanici, model.Sifre!);
        await db.SaveChangesAsync();

        // Yönetici kendi şifresini değiştirdiyse bu oturumu yeni şifreyle sürdür
        // (başka birinin şifresi değiştiyse o kişinin açık oturumları kapanır)
        if (sifreDegisti && id == User.KullaniciId())
            await OturumServisi.OturumuYenileAsync(HttpContext, kullanici, Roller.FiloYoneticisi);

        TempData["Basari"] = $"{kullanici.AdSoyad} güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    // DELETE
    [HttpGet]
    public async Task<IActionResult> Sil(int id)
    {
        var k = await db.Kullanici.Include(x => x.Rol).FirstOrDefaultAsync(x => x.Id == id);
        if (k is null) return NotFound();
        ViewBag.GecmisVar = await GecmisiVarMiAsync(id);
        return View(k);
    }

    [HttpPost, ActionName("Sil")]
    public async Task<IActionResult> SilOnayli(int id)
    {
        if (id == User.KullaniciId())
        {
            TempData["Hata"] = "Kendi hesabınızı silemezsiniz.";
            return RedirectToAction(nameof(Index));
        }
        var kullanici = await db.Kullanici.FindAsync(id);
        if (kullanici is null) return NotFound();

        // Takvimde veya tutanakta adı geçen kişi silinmez — geçmiş bozulur.
        if (await GecmisiVarMiAsync(id))
        {
            TempData["Hata"] = $"{kullanici.AdSoyad} takvimde veya tutanaklarda geçiyor; silinemez. Bunun yerine pasife alın.";
            return RedirectToAction(nameof(Index));
        }

        await db.Musaitsizlik.Where(m => m.KullaniciId == id).ExecuteDeleteAsync();
        db.Kullanici.Remove(kullanici);
        await db.SaveChangesAsync();
        TempData["Basari"] = $"{kullanici.AdSoyad} silindi.";
        return RedirectToAction(nameof(Index));
    }

    // ------------------------------------------------------------ yardımcı

    private async Task RolleriHazirlaAsync() =>
        ViewBag.Roller = new SelectList(await db.Rol.OrderBy(r => r.Id).ToListAsync(), "Id", "Ad");

    private async Task KurallariDenetleAsync(KullaniciFormModel model)
    {
        var eposta = IstekUzantilari.EpostaNormallestir(model.Eposta ?? "");
        if (await db.Kullanici.AnyAsync(k => k.Eposta == eposta && k.Id != model.Id))
            ModelState.AddModelError(nameof(model.Eposta), "Bu e-posta başka bir kullanıcıda kayıtlı.");

        if (!await db.Rol.AnyAsync(r => r.Id == model.RolId))
            ModelState.AddModelError(nameof(model.RolId), "Geçersiz rol.");

        // İzleyici rotasyonda olamaz; sürücü ve yöneticinin sırası tekil olmalı
        if (model.RolId == Roller.IzleyiciId)
            model.RotasyonSirasi = null;
        else if (model.RotasyonSirasi is not null
                 && await db.Kullanici.AnyAsync(k => k.RotasyonSirasi == model.RotasyonSirasi && k.Id != model.Id))
            ModelState.AddModelError(nameof(model.RotasyonSirasi), $"{model.RotasyonSirasi}. sıra başka bir kullanıcıda.");
    }

    private static void FormdanAktar(KullaniciFormModel model, Kullanici kullanici)
    {
        kullanici.AdSoyad = model.AdSoyad.Trim();
        kullanici.Eposta = IstekUzantilari.EpostaNormallestir(model.Eposta);
        kullanici.RolId = model.RolId;
        kullanici.RotasyonSirasi = model.RotasyonSirasi;
        kullanici.Aktif = model.Aktif;
    }

    private async Task<bool> GecmisiVarMiAsync(int id) =>
        await db.Atama.AnyAsync(a => a.PlanlananSurucuId == id || a.FiiliSurucuId == id)
        || await db.Tutanak.AnyAsync(t => t.DevredenId == id || t.DevralanId == id || t.OlusturanId == id);
}
