using HavuzArac.Altyapi;
using HavuzArac.Data;
using HavuzArac.Models.Formlar;
using HavuzArac.Models.Gorunum;
using HavuzArac.Models.Varliklar;
using HavuzArac.Servisler;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace HavuzArac.Controllers;

/// <summary>
/// Devir teslim tutanakları.
///
///   Liste / detay / fotoğraf  : giriş yapan herkes
///   Oluştur / düzenle / sil   : sürücü ve yönetici (+ kurallar: TutanakServisi)
///   Onayla (AJAX)             : tutanağın onayı beklenen tarafı
///   Düzeltme                  : yalnızca filo yöneticisi
/// </summary>
public class TutanakController(HavuzAracContext db, TutanakServisi servis) : Controller
{
    private const long AzamiIstekBoyutu = 64 * 1024 * 1024;

    // ================================================================ READ

    public async Task<IActionResult> Index()
    {
        var benId = User.KullaniciId();
        var tutanaklar = await TutanakSorgusu().OrderByDescending(t => t.TutanakNo).ToListAsync();
        return View(tutanaklar.Select(t => new TutanakListeSatiri
        {
            Tutanak = t,
            Etkin = TutanakServisi.Etkin(t),
            OnayimiBekliyor = TutanakServisi.OnayiBekleniyorMu(t, benId),
        }).ToList());
    }

    public async Task<IActionResult> Detay(int id)
    {
        var t = await TutanakSorgusu().FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFound();

        return View(new TutanakDetayModel
        {
            Tutanak = t,
            Etkin = TutanakServisi.Etkin(t),
            Fotograflar = await FotografBilgileriAsync(t.Id),
            OnayimiBekliyor = TutanakServisi.OnayiBekleniyorMu(t, User.KullaniciId()),
            Duzenlenebilir = TutanakServisi.DuzenlenebilirMi(t, User),
            Duzeltilebilir = User.YoneticiMi() && t.Durum == "Tamamlandi" && t.Tip != "Duzeltme",
        });
    }

    /// <summary>
    /// Fotoğrafı veritabanından okuyup resim olarak döner. Bu adres de giriş
    /// ister: fotoğraflar herkese açık bir klasörde durmaz.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Fotograf(int id)
    {
        var f = await db.Fotograf.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new { x.Icerik, x.IcerikTuru, x.Sha256 })
            .FirstOrDefaultAsync();
        if (f is null) return NotFound();

        // İçerik değişmediği sürece tarayıcı önbellekten kullanır (ETag = sha256)
        Response.Headers.CacheControl = "private, max-age=604800";
        return File(f.Icerik, f.IcerikTuru, lastModified: null, new EntityTagHeaderValue($"\"{f.Sha256}\""));
    }

    // ============================================================== CREATE

    [Authorize(Roles = Roller.SurucuVeYonetici)]
    [HttpGet]
    public async Task<IActionResult> Olustur(int? atamaId)
    {
        if (await servis.BekleyenTutanakAsync() is { } bekleyen)
        {
            TempData["Hata"] = $"#{bekleyen.TutanakNo} numaralı tutanak onay bekliyor. Yeni devir, o tamamlandıktan sonra açılabilir.";
            return RedirectToAction(nameof(Detay), new { id = bekleyen.Id });
        }

        var haftalar = await servis.DevirBekleyenHaftalarAsync();
        if (haftalar.Count == 0)
        {
            TempData["Bilgi"] = "Şu an tutanak açılacak bir devir yok. Tutanak, haftanın başlamasına 24 saat kala açılabilir.";
            return RedirectToAction(nameof(Index));
        }

        var secili = atamaId is not null && haftalar.Any(h => h.Id == atamaId) ? atamaId.Value : haftalar[^1].Id;
        var (baglam, hata) = await servis.BaglamAsync(secili);
        if (baglam is null)
        {
            TempData["Hata"] = hata;
            return RedirectToAction(nameof(Index));
        }

        var simdi = Saat.Simdi;
        var form = new TutanakFormModel
        {
            AtamaId = secili,
            // Varsayılan devir anı: hafta başladıysa şimdi, başlamadıysa planlanan an
            DevirTarihi = OnSaniyeyeYuvarla(simdi >= baglam.Atama.HaftaBaslangic ? simdi : baglam.Atama.HaftaBaslangic),
        };
        return View("Form", new TutanakFormSayfasi { Form = form, Haftalar = haftalar, Baglam = baglam, Mod = "Olustur" });
    }

    /// <summary>
    /// AJAX: formda hafta değiştirilince devreden, devralan ve son km bilgisi
    /// sayfayı yenilemeden güncellenir (wwwroot/js/tutanak-form.js).
    /// </summary>
    [Authorize(Roles = Roller.SurucuVeYonetici)]
    [HttpGet]
    public async Task<IActionResult> Baglam(int atamaId)
    {
        var (baglam, hata) = await servis.BaglamAsync(atamaId);
        if (baglam is null) return BadRequest(new { hata });

        return Json(new
        {
            tip = baglam.Tip,
            tipEtiketi = Etiketler.TutanakTipi.Ad(baglam.Tip),
            devreden = baglam.Devreden?.AdSoyad,
            devralan = baglam.Devralan.AdSoyad,
            plaka = baglam.Arac.Plaka,
            sonKm = baglam.Arac.GuncelKm,
            haftaBaslangic = baglam.Atama.HaftaBaslangic.ToString("yyyy-MM-ddTHH:mm"),
            olusturabilir = TutanakServisi.OlusturabilirMi(User, baglam),
        });
    }

    [Authorize(Roles = Roller.SurucuVeYonetici)]
    [HttpPost]
    [RequestSizeLimit(AzamiIstekBoyutu)]
    [RequestFormLimits(MultipartBodyLengthLimit = AzamiIstekBoyutu)]
    public async Task<IActionResult> Olustur(TutanakFormModel form)
    {
        var haftalar = await servis.DevirBekleyenHaftalarAsync();
        if (await servis.BekleyenTutanakAsync() is { } bekleyen)
            ModelState.AddModelError(string.Empty, $"#{bekleyen.TutanakNo} numaralı tutanak onay bekliyor; önce o tamamlanmalı.");

        TutanakBaglami? baglam = null;
        if (form.AtamaId is not null)
        {
            if (!haftalar.Any(h => h.Id == form.AtamaId))
                ModelState.AddModelError("Form." + nameof(form.AtamaId), "Bu hafta için tutanak açılamaz.");
            else
            {
                (baglam, var hata) = await servis.BaglamAsync(form.AtamaId.Value);
                if (hata is not null) ModelState.AddModelError(string.Empty, hata);
            }
        }

        if (baglam is not null)
        {
            // Sunucu tarafı yetki kontrolü: formu elle göndermek de işe yaramaz
            if (!TutanakServisi.OlusturabilirMi(User, baglam)) return Forbid();
            KmVeTarihDenetle(form, baglam.Arac.GuncelKm, baglam.Atama);
        }

        var fotograflar = await FotograflariOkuAsync(new HashSet<string>());
        if (!form.HasarVarMi) fotograflar.RemoveAll(f => f.Konum == "hasar");
        AyniFotografDenetle(fotograflar.Select(f => (f.Konum, f.Sha256)));
        if (!ModelState.IsValid || baglam is null)
            return View("Form", new TutanakFormSayfasi { Form = form, Haftalar = haftalar, Baglam = baglam, Mod = "Olustur" });

        var ben = User.KullaniciId();
        var simdi = Saat.Simdi;
        var tutanak = new Tutanak
        {
            TutanakNo = await servis.SonrakiTutanakNoAsync(),
            Tip = baglam.Tip,
            AracId = baglam.Arac.Id,
            AtamaId = baglam.Atama.Id,
            DevredenId = baglam.Devreden?.Id,
            DevralanId = baglam.Devralan.Id,
            OlusturanId = ben,
            Durum = "OnayBekliyor",
            KayitZamani = simdi,
        };
        FormdanAktar(form, tutanak);
        foreach (var f in fotograflar) tutanak.Fotograf.Add(f);

        // Oluşturan kişi taraflardan biriyse onun onayı hemen işlenir
        TutanakServisi.OnaylariUygula(tutanak, baglam.Arac, ben);

        db.Tutanak.Add(tutanak);
        await db.SaveChangesAsync();

        TempData["Basari"] = tutanak.Durum == "Tamamlandi"
            ? $"#{tutanak.TutanakNo} kaydedildi ve tamamlandı."
            : $"#{tutanak.TutanakNo} kaydedildi. Karşı tarafın onayı bekleniyor.";
        return RedirectToAction(nameof(Detay), new { id = tutanak.Id });
    }

    // ============================================================== UPDATE

    [Authorize(Roles = Roller.SurucuVeYonetici)]
    [HttpGet]
    public async Task<IActionResult> Duzenle(int id)
    {
        var t = await TutanakSorgusu().FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFound();
        if (!TutanakServisi.DuzenlenebilirMi(t, User)) return Forbid();

        var form = new TutanakFormModel
        {
            Id = t.Id, AtamaId = t.AtamaId, DevirTarihi = t.DevirTarihi, Km = t.Km,
            YakitSeviyesi = t.YakitSeviyesi, TemizlikDurumu = t.TemizlikDurumu,
            HasarVarMi = t.HasarVarMi, HasarAciklama = t.HasarAciklama, Notlar = t.Notlar,
        };
        return View("Form", new TutanakFormSayfasi
        {
            Form = form, Kaynak = t, Mod = "Duzenle",
            MevcutFotograflar = await FotografBilgileriAsync(t.Id),
        });
    }

    [Authorize(Roles = Roller.SurucuVeYonetici)]
    [HttpPost]
    [RequestSizeLimit(AzamiIstekBoyutu)]
    [RequestFormLimits(MultipartBodyLengthLimit = AzamiIstekBoyutu)]
    public async Task<IActionResult> Duzenle(int id, TutanakFormModel form)
    {
        if (id != form.Id) return BadRequest();
        var t = await db.Tutanak.Include(x => x.Arac).Include(x => x.Atama)
            .Include(x => x.Devreden).Include(x => x.Devralan)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFound();
        if (!TutanakServisi.DuzenlenebilirMi(t, User)) return Forbid();

        KmVeTarihDenetle(form, t.Arac.GuncelKm, t.Atama);
        var mevcut = await FotografBilgileriAsync(t.Id);
        var yeniFotograflar = await FotograflariOkuAsync(mevcut.Select(f => f.Konum).ToHashSet());

        // Yeni gelenler + değiştirilmeyen eski fotoğraflar birlikte denetlenir
        var degisecek = yeniFotograflar.Select(f => f.Konum).ToList();
        var kalanlar = await db.Fotograf.AsNoTracking()
            .Where(f => f.TutanakId == id && f.Konum != "hasar" && !degisecek.Contains(f.Konum))
            .Select(f => new { f.Konum, f.Sha256 })
            .ToListAsync();
        AyniFotografDenetle(yeniFotograflar.Select(f => (f.Konum, f.Sha256))
            .Concat(kalanlar.Select(k => (k.Konum, k.Sha256))));

        if (!ModelState.IsValid)
            return View("Form", new TutanakFormSayfasi { Form = form, Kaynak = t, Mod = "Duzenle", MevcutFotograflar = mevcut });

        // Yeni fotoğrafı gelen konumların eskisi silinir (hasar fotoğrafları eklenir).
        // "Hasar var" kaldırıldıysa eski hasar fotoğrafları da silinir.
        if (!form.HasarVarMi) yeniFotograflar.RemoveAll(f => f.Konum == "hasar");
        var degisenKonumlar = yeniFotograflar.Select(f => f.Konum).Where(k => k != "hasar").Distinct().ToList();
        if (!form.HasarVarMi) degisenKonumlar.Add("hasar");

        var strateji = db.Database.CreateExecutionStrategy();
        await strateji.ExecuteAsync(async () =>
        {
            await using var islem = await db.Database.BeginTransactionAsync();
            if (degisenKonumlar.Count > 0)
                await db.Fotograf.Where(f => f.TutanakId == id && degisenKonumlar.Contains(f.Konum)).ExecuteDeleteAsync();

            FormdanAktar(form, t);
            foreach (var f in yeniFotograflar) t.Fotograf.Add(f);

            // İçerik değişti: önceki onaylar geçersiz; düzenleyen tarafın onayı yeniden işlenir
            TutanakServisi.OnaylariUygula(t, t.Arac, User.KullaniciId());

            await db.SaveChangesAsync();
            await islem.CommitAsync();
        });

        TempData["Basari"] = $"#{t.TutanakNo} güncellendi.";
        return RedirectToAction(nameof(Detay), new { id });
    }

    // ============================================================== DELETE

    [Authorize(Roles = Roller.SurucuVeYonetici)]
    [HttpGet]
    public async Task<IActionResult> Sil(int id)
    {
        var t = await TutanakSorgusu().FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFound();
        if (!TutanakServisi.DuzenlenebilirMi(t, User)) return Forbid();
        return View(t);
    }

    [Authorize(Roles = Roller.SurucuVeYonetici)]
    [HttpPost, ActionName("Sil")]
    public async Task<IActionResult> SilOnayli(int id)
    {
        var t = await db.Tutanak.FindAsync(id);
        if (t is null) return NotFound();
        if (!TutanakServisi.DuzenlenebilirMi(t, User)) return Forbid();

        db.Tutanak.Remove(t);   // fotoğrafları veritabanında ON DELETE CASCADE ile silinir
        await db.SaveChangesAsync();
        TempData["Basari"] = $"#{t.TutanakNo} silindi.";
        return RedirectToAction(nameof(Index));
    }

    // =============================================================== ONAY

    /// <summary>AJAX: "Onayla" düğmesi (wwwroot/js/tutanak-detay.js).</summary>
    [Authorize(Roles = Roller.SurucuVeYonetici)]
    [HttpPost]
    public async Task<IActionResult> Onayla(int id)
    {
        var (t, hata) = await servis.OnaylaAsync(id, User.KullaniciId());
        if (t is null)
        {
            if (Request.AjaxMi()) return BadRequest(new { hata });
            TempData["Hata"] = hata;
            return RedirectToAction(nameof(Detay), new { id });
        }

        var tamamlandi = t.Durum == "Tamamlandi";
        var mesaj = tamamlandi
            ? $"#{t.TutanakNo} onaylandı ve tamamlandı. Aracın km'si {t.Arac.GuncelKm:N0} olarak güncellendi."
            : $"Onayınız kaydedildi. #{t.TutanakNo} diğer tarafın onayını bekliyor.";

        if (!Request.AjaxMi())
        {
            TempData["Basari"] = mesaj;
            return RedirectToAction(nameof(Detay), new { id });
        }
        return Json(new
        {
            durum = t.Durum,
            durumEtiketi = Etiketler.TutanakDurumu.Ad(t.Durum),
            durumRengi = Etiketler.TutanakDurumRengi(t.Durum),
            tamamlandi,
            mesaj,
            onayZamani = Saat.Simdi.ToString("dd.MM.yyyy HH:mm"),
        });
    }

    // ============================================================ DÜZELTME

    [Authorize(Roles = Roller.FiloYoneticisi)]
    [HttpGet]
    public async Task<IActionResult> Duzeltme(int id)
    {
        var t = await TutanakSorgusu().FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFound();
        if (t.Durum != "Tamamlandi" || t.Tip == "Duzeltme")
        {
            TempData["Hata"] = "Yalnızca tamamlanmış devir tutanağı düzeltilebilir.";
            return RedirectToAction(nameof(Detay), new { id });
        }

        var e = TutanakServisi.Etkin(t);
        var form = new TutanakFormModel
        {
            Id = t.Id, AtamaId = t.AtamaId, Km = e.Km, YakitSeviyesi = e.YakitSeviyesi,
            TemizlikDurumu = e.TemizlikDurumu, HasarVarMi = e.HasarVarMi,
            HasarAciklama = e.HasarAciklama, Notlar = e.Notlar,
        };
        return View("Form", new TutanakFormSayfasi { Form = form, Kaynak = t, Mod = "Duzeltme" });
    }

    [Authorize(Roles = Roller.FiloYoneticisi)]
    [HttpPost]
    public async Task<IActionResult> Duzeltme(int id, TutanakFormModel form)
    {
        if (id != form.Id) return BadRequest();
        var t = await TutanakSorgusu().AsTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFound();
        if (t.Durum != "Tamamlandi" || t.Tip == "Duzeltme") return BadRequest();

        if (string.IsNullOrWhiteSpace(form.DuzeltmeGerekcesi))
            ModelState.AddModelError("Form." + nameof(form.DuzeltmeGerekcesi), "Düzeltmenin gerekçesini yazın.");
        if (!ModelState.IsValid)
            return View("Form", new TutanakFormSayfasi { Form = form, Kaynak = t, Mod = "Duzeltme" });

        var duzeltme = new Tutanak
        {
            TutanakNo = await servis.SonrakiTutanakNoAsync(),
            Tip = "Duzeltme",
            AracId = t.AracId, AtamaId = t.AtamaId,
            DevredenId = t.DevredenId, DevralanId = t.DevralanId,
            OlusturanId = User.KullaniciId(),
            DevirTarihi = t.DevirTarihi,
            Durum = "Tamamlandi",           // idari kayıt: onay gerekmez
            DuzeltilenTutanakId = t.Id,
            DuzeltmeGerekcesi = form.DuzeltmeGerekcesi!.Trim(),
            KayitZamani = Saat.Simdi,
        };
        FormdanAktar(form, duzeltme, devirTarihiDahil: false);
        db.Tutanak.Add(duzeltme);

        // Düzeltilen tutanak son devirse aracın km'si de düzelir
        if ((await servis.SonDevirAsync())?.Id == t.Id)
            t.Arac.GuncelKm = duzeltme.Km;

        await db.SaveChangesAsync();
        TempData["Basari"] = $"#{t.TutanakNo}, #{duzeltme.TutanakNo} numaralı düzeltme tutanağıyla düzeltildi.";
        return RedirectToAction(nameof(Detay), new { id = t.Id });
    }

    // ============================================================ yardımcı

    private IQueryable<Tutanak> TutanakSorgusu() =>
        db.Tutanak.AsNoTracking()
            .Include(t => t.Devreden).Include(t => t.Devralan).Include(t => t.Olusturan)
            .Include(t => t.Arac).Include(t => t.Atama)
            .Include(t => t.DuzeltilenTutanak)
            .Include(t => t.InverseDuzeltilenTutanak)
            .AsSplitQuery();

    /// <summary>Fotoğraf bilgileri — resim baytları (VARBINARY) bilerek yüklenmez.</summary>
    private Task<List<FotografBilgisi>> FotografBilgileriAsync(int tutanakId) =>
        db.Fotograf.AsNoTracking()
            .Where(f => f.TutanakId == tutanakId)
            .OrderBy(f => f.Id)
            .Select(f => new FotografBilgisi(f.Id, f.Konum, f.Boyut))
            .ToListAsync();

    private void KmVeTarihDenetle(TutanakFormModel form, int sonKm, Atama atama)
    {
        if (form.Km is not null && form.Km < sonKm)
            ModelState.AddModelError("Form." + nameof(form.Km), $"Kilometre, son kayıttaki {sonKm:N0} km'den az olamaz.");

        var simdi = Saat.Simdi;
        if (form.DevirTarihi is null)
            ModelState.AddModelError("Form." + nameof(form.DevirTarihi), "Devir zamanı zorunludur.");
        else if (form.DevirTarihi > simdi.AddMinutes(10))
            ModelState.AddModelError("Form." + nameof(form.DevirTarihi), "Devir zamanı ileri bir tarih olamaz.");
        else if (form.DevirTarihi < atama.HaftaBaslangic.AddDays(-1))
            ModelState.AddModelError("Form." + nameof(form.DevirTarihi), "Devir zamanı seçilen haftadan çok önce olamaz.");
    }

    /// <summary>
    /// Formdaki fotoğrafları okur. Zorunlu altı konumdan biri ne formda ne de
    /// (düzenlemede) mevcut kayıtta varsa hata ekler. Dosya alanları:
    /// foto_on, foto_arka, foto_sol, foto_sag, foto_km-gostergesi,
    /// foto_yakit-gostergesi, foto_hasar.
    /// </summary>
    private async Task<List<Fotograf>> FotograflariOkuAsync(ISet<string> mevcutKonumlar)
    {
        var sonuc = new List<Fotograf>();
        var dosyalar = Request.HasFormContentType ? Request.Form.Files : null;

        foreach (var (konum, ad) in Etiketler.ZorunluFotograflar)
        {
            var dosya = dosyalar?.GetFile("foto_" + konum);
            if (dosya is null || dosya.Length == 0)
            {
                if (!mevcutKonumlar.Contains(konum))
                    ModelState.AddModelError("foto_" + konum, $"{ad} fotoğrafı zorunludur.");
                continue;
            }
            var (fotograf, hata) = await TutanakServisi.FotografOkuAsync(dosya, konum);
            if (hata is not null) ModelState.AddModelError("foto_" + konum, hata);
            else sonuc.Add(fotograf!);
        }

        foreach (var dosya in dosyalar?.GetFiles("foto_hasar") ?? [])
        {
            if (dosya.Length == 0) continue;
            var (fotograf, hata) = await TutanakServisi.FotografOkuAsync(dosya, "hasar");
            if (hata is not null) ModelState.AddModelError("foto_hasar", hata);
            else sonuc.Add(fotograf!);
        }
        return sonuc;
    }

    /// <summary>
    /// Aynı fotoğraf (aynı SHA-256 özeti) birden çok zorunlu konuma yüklenemez.
    /// NEDEN: gerçek kayıtlarda aynı fotoğrafın ön/sağ gibi iki yere yüklendiği
    /// görüldü; bu, "altı zorunlu fotoğraf" kuralını anlamsız kılar.
    /// </summary>
    private void AyniFotografDenetle(IEnumerable<(string Konum, string Sha256)> fotograflar)
    {
        var tekrarlar = fotograflar.Where(f => f.Konum != "hasar")
            .GroupBy(f => f.Sha256)
            .Where(g => g.Count() > 1);
        foreach (var grup in tekrarlar)
        {
            var adlar = string.Join(", ", grup.Select(f => Etiketler.FotografKonumu(f.Konum)));
            foreach (var (konum, _) in grup.Skip(1))
                ModelState.AddModelError("foto_" + konum, $"Aynı fotoğraf birden çok yere yüklenmiş ({adlar}). Her konum için ayrı fotoğraf çekin.");
        }
    }

    private static void FormdanAktar(TutanakFormModel form, Tutanak t, bool devirTarihiDahil = true)
    {
        if (devirTarihiDahil) t.DevirTarihi = form.DevirTarihi!.Value;
        t.Km = form.Km!.Value;
        t.YakitSeviyesi = form.YakitSeviyesi;
        t.TemizlikDurumu = form.TemizlikDurumu;
        t.HasarVarMi = form.HasarVarMi;
        t.HasarAciklama = form.HasarVarMi ? form.HasarAciklama?.Trim() : null;
        t.Notlar = string.IsNullOrWhiteSpace(form.Notlar) ? null : form.Notlar.Trim();
    }

    private static DateTime OnSaniyeyeYuvarla(DateTime t) => new(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0);
}
