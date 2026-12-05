using HavuzArac.Altyapi;
using HavuzArac.Data;
using HavuzArac.Models.Formlar;
using HavuzArac.Models.Gorunum;
using HavuzArac.Models.Varliklar;
using HavuzArac.Servisler;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HavuzArac.Controllers;

/// <summary>
/// Haftalık rotasyon takvimi. Herkes görür; takas ve takvimi uzatma
/// yalnızca filo yöneticisinin işidir.
/// </summary>
public class TakvimController(HavuzAracContext db, RotasyonServisi rotasyon) : Controller
{
    private const int SayfaHaftaSayisi = 8;

    public async Task<IActionResult> Index()
    {
        var simdi = Saat.Simdi;
        // Varsayılan görünüm: 4 hafta geri, 8 hafta ileri
        var bas = simdi.AddDays(-7 * 4);
        var bit = simdi.AddDays(7 * 8);
        var haftalar = await HaftalariGetirAsync(a => a.HaftaBitis > bas && a.HaftaBaslangic < bit);
        ViewBag.Satirlar = await SatirlaraCevirAsync(haftalar);

        if (User.YoneticiMi())
        {
            ViewBag.TakasEdilebilir = await db.Atama.AsNoTracking()
                .Include(a => a.FiiliSurucu)
                .Where(a => a.HaftaBaslangic > simdi && (a.Durum == "Planlandi" || a.Durum == "TakasEdildi"))
                .OrderBy(a => a.HaftaBaslangic)
                .Take(16)
                .ToListAsync();
        }
        return View(new TakasFormModel());
    }

    /// <summary>
    /// AJAX: takvimde "önceki / sonraki haftalar" düğmeleri. Verilen tarihten
    /// önceki veya sonraki 8 haftanın tablo satırlarını döner.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Haftalar(DateTime? oncesi, DateTime? sonrasi)
    {
        List<Atama> haftalar;
        if (oncesi is not null)
        {
            haftalar = await db.Atama.AsNoTracking()
                .Include(a => a.PlanlananSurucu).Include(a => a.FiiliSurucu)
                .Where(a => a.HaftaBaslangic < oncesi)
                .OrderByDescending(a => a.HaftaBaslangic)
                .Take(SayfaHaftaSayisi)
                .ToListAsync();
            haftalar.Reverse();
        }
        else if (sonrasi is not null)
        {
            haftalar = await HaftalariGetirAsync(a => a.HaftaBaslangic > sonrasi, SayfaHaftaSayisi);
        }
        else return BadRequest();

        return PartialView("_HaftaSatirlari", await SatirlaraCevirAsync(haftalar));
    }

    [HttpPost]
    [Authorize(Roles = Roller.FiloYoneticisi)]
    public async Task<IActionResult> Takas(TakasFormModel model)
    {
        if (!ModelState.IsValid)
        {
            TempData["Hata"] = "Takas için iki hafta seçin.";
            return RedirectToAction(nameof(Index));
        }

        var hata = await rotasyon.TakasYapAsync(model.BirinciAtamaId!.Value, model.IkinciAtamaId!.Value,
                                                model.Neden, model.Aciklama);
        if (hata is not null) TempData["Hata"] = hata;
        else TempData["Basari"] = "Haftalar takas edildi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Roles = Roller.FiloYoneticisi)]
    public async Task<IActionResult> Uzat()
    {
        var eklenen = await rotasyon.TakvimiUzatAsync();
        TempData[eklenen > 0 ? "Basari" : "Bilgi"] = eklenen > 0
            ? $"Takvime {eklenen} hafta eklendi."
            : "Takvim zaten en az 12 hafta ileriyi kapsıyor.";
        return RedirectToAction(nameof(Index));
    }

    // ------------------------------------------------------------ yardımcı

    private Task<List<Atama>> HaftalariGetirAsync(System.Linq.Expressions.Expression<Func<Atama, bool>> kosul, int? adet = null)
    {
        var sorgu = db.Atama.AsNoTracking()
            .Include(a => a.PlanlananSurucu).Include(a => a.FiiliSurucu)
            .Where(kosul)
            .OrderBy(a => a.HaftaBaslangic)
            .AsQueryable();
        if (adet is not null) sorgu = sorgu.Take(adet.Value);
        return sorgu.ToListAsync();
    }

    private async Task<List<TakvimSatiri>> SatirlaraCevirAsync(List<Atama> haftalar)
    {
        var simdi = Saat.Simdi;
        var idler = haftalar.Select(h => h.Id).ToList();
        var tutanaklar = await db.Tutanak.AsNoTracking()
            .Where(t => idler.Contains(t.AtamaId) && t.Tip != "Duzeltme")
            .ToListAsync();
        var cakismalar = await rotasyon.CakismalarAsync(haftalar);

        return haftalar.Select(h => new TakvimSatiri
        {
            Atama = h,
            BuHafta = h.HaftaBaslangic <= simdi && simdi < h.HaftaBitis,
            Gecmis = h.HaftaBitis <= simdi,
            Tutanak = tutanaklar.FirstOrDefault(t => t.AtamaId == h.Id),
            Cakismalar = cakismalar.GetValueOrDefault(h.Id) ?? [],
        }).ToList();
    }
}
