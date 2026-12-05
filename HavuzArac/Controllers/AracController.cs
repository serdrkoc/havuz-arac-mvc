using System.Globalization;
using System.Text.RegularExpressions;
using HavuzArac.Altyapi;
using HavuzArac.Data;
using HavuzArac.Models.Formlar;
using HavuzArac.Models.Varliklar;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HavuzArac.Controllers;

/// <summary>Araç CRUD — yalnızca filo yöneticisi.</summary>
[Authorize(Roles = Roller.FiloYoneticisi)]
public partial class AracController(HavuzAracContext db) : Controller
{
    // READ
    public async Task<IActionResult> Index()
    {
        var araclar = await db.Arac.AsNoTracking()
            .OrderByDescending(a => a.Aktif).ThenBy(a => a.Plaka)
            .Select(a => new { Arac = a, TutanakSayisi = a.Tutanak.Count })
            .ToListAsync();
        ViewBag.TutanakSayilari = araclar.ToDictionary(x => x.Arac.Id, x => x.TutanakSayisi);
        return View(araclar.Select(x => x.Arac).ToList());
    }

    // CREATE
    [HttpGet]
    public IActionResult Olustur() => View(new AracFormModel { Aktif = false });

    [HttpPost]
    public async Task<IActionResult> Olustur(AracFormModel model)
    {
        model.Plaka = PlakaNormallestir(model.Plaka);
        if (await db.Arac.AnyAsync(a => a.Plaka == model.Plaka))
            ModelState.AddModelError(nameof(model.Plaka), "Bu plaka zaten kayıtlı.");
        if (!ModelState.IsValid) return View(model);

        var arac = new Arac();
        FormdanAktar(model, arac);
        await AktifligiGozeterekKaydetAsync(arac, model.Aktif, yeni: true);

        TempData["Basari"] = $"{arac.Plaka} eklendi.";
        return RedirectToAction(nameof(Index));
    }

    // UPDATE
    [HttpGet]
    public async Task<IActionResult> Duzenle(int id)
    {
        var arac = await db.Arac.FindAsync(id);
        if (arac is null) return NotFound();
        return View(new AracFormModel
        {
            Id = arac.Id, Plaka = arac.Plaka, MarkaModel = arac.MarkaModel,
            ModelYili = arac.ModelYili, GuncelKm = arac.GuncelKm, Aktif = arac.Aktif,
        });
    }

    [HttpPost]
    public async Task<IActionResult> Duzenle(int id, AracFormModel model)
    {
        if (id != model.Id) return BadRequest();
        var arac = await db.Arac.FindAsync(id);
        if (arac is null) return NotFound();

        model.Plaka = PlakaNormallestir(model.Plaka);
        if (await db.Arac.AnyAsync(a => a.Plaka == model.Plaka && a.Id != id))
            ModelState.AddModelError(nameof(model.Plaka), "Bu plaka başka bir araçta kayıtlı.");
        if (!ModelState.IsValid) return View(model);

        FormdanAktar(model, arac);
        await AktifligiGozeterekKaydetAsync(arac, model.Aktif, yeni: false);

        TempData["Basari"] = $"{arac.Plaka} güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    // DELETE
    [HttpGet]
    public async Task<IActionResult> Sil(int id)
    {
        var arac = await db.Arac.FindAsync(id);
        if (arac is null) return NotFound();
        ViewBag.TutanakSayisi = await db.Tutanak.CountAsync(t => t.AracId == id);
        return View(arac);
    }

    [HttpPost, ActionName("Sil")]
    public async Task<IActionResult> SilOnayli(int id)
    {
        var arac = await db.Arac.FindAsync(id);
        if (arac is null) return NotFound();

        // Geçmiş kayıtlar silinmez: tutanağı olan araç yalnızca pasife alınır.
        // (Veritabanındaki FK_Tutanak_Arac da silmeye izin vermezdi.)
        if (await db.Tutanak.AnyAsync(t => t.AracId == id))
        {
            TempData["Hata"] = $"{arac.Plaka} için devir tutanakları var; silinemez. Bunun yerine pasife alın.";
            return RedirectToAction(nameof(Index));
        }

        db.Arac.Remove(arac);
        await db.SaveChangesAsync();
        TempData["Basari"] = $"{arac.Plaka} silindi.";
        return RedirectToAction(nameof(Index));
    }

    // ------------------------------------------------------------ yardımcı

    private static void FormdanAktar(AracFormModel model, Arac arac)
    {
        arac.Plaka = model.Plaka;
        arac.MarkaModel = model.MarkaModel.Trim();
        arac.ModelYili = model.ModelYili;
        arac.GuncelKm = model.GuncelKm;
    }

    /// <summary>
    /// Havuzda en fazla BİR aktif araç olabilir (veritabanında UX_Arac_TekAktif).
    /// Bir araç aktif yapılırsa diğerleri önce pasife alınır. İki adım tek
    /// işlemde (transaction) yapılır: biri başarısız olursa hiçbiri uygulanmaz.
    /// </summary>
    private async Task AktifligiGozeterekKaydetAsync(Arac arac, bool aktif, bool yeni)
    {
        var strateji = db.Database.CreateExecutionStrategy();
        await strateji.ExecuteAsync(async () =>
        {
            await using var islem = await db.Database.BeginTransactionAsync();
            if (aktif)
                await db.Arac.Where(a => a.Aktif && a.Id != arac.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(a => a.Aktif, false));

            arac.Aktif = aktif;
            if (yeni) db.Arac.Add(arac);
            await db.SaveChangesAsync();
            await islem.CommitAsync();
        });
    }

    /// <summary>"34ntb648" → "34 NTB 648"</summary>
    private static string PlakaNormallestir(string plaka)
    {
        var bitisik = Regex.Replace(plaka ?? "", @"\s+", "").ToUpper(CultureInfo.GetCultureInfo("tr-TR"));
        var parca = PlakaDeseni().Match(bitisik);
        return parca.Success
            ? $"{parca.Groups[1].Value} {parca.Groups[2].Value} {parca.Groups[3].Value}"
            : (plaka ?? "").Trim();
    }

    [GeneratedRegex(@"^(\d{2})([A-ZÇĞİÖŞÜ]{1,3})(\d{2,4})$")]
    private static partial Regex PlakaDeseni();
}
