using HavuzArac.Altyapi;
using HavuzArac.Data;
using HavuzArac.Models.Formlar;
using HavuzArac.Models.Varliklar;
using HavuzArac.Servisler;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HavuzArac.Controllers;

/// <summary>Giriş, kayıt, çıkış ve şifre değiştirme.</summary>
public class HesapController(HavuzAracContext db, SifreServisi sifreler) : Controller
{
    // ------------------------------------------------------------- giriş

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Giris(string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToAction("Index", "Panel");
        return View(new GirisModel { DonusAdresi = returnUrl });
    }

    [AllowAnonymous]
    [HttpPost]
    public async Task<IActionResult> Giris(GirisModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var eposta = IstekUzantilari.EpostaNormallestir(model.Eposta);
        var kullanici = await db.Kullanici.Include(k => k.Rol).FirstOrDefaultAsync(k => k.Eposta == eposta);

        // Hangisinin yanlış olduğu söylenmez: "bu e-posta kayıtlı mı" bilgisi sızmasın
        if (kullanici is null || !sifreler.Dogrula(kullanici, model.Sifre))
        {
            ModelState.AddModelError(string.Empty, "E-posta veya şifre hatalı.");
            return View(model);
        }
        if (!kullanici.Aktif)
        {
            ModelState.AddModelError(string.Empty, "Hesabınız pasif durumda. Filo yöneticisiyle görüşün.");
            return View(model);
        }

        kullanici.SonGirisTarihi = Saat.Simdi;
        await db.SaveChangesAsync();
        await OturumServisi.OturumAcAsync(HttpContext, kullanici, kullanici.Rol.Kod, model.BeniHatirla);

        // Açık yönlendirme (open redirect) koruması: yalnızca site içi adresler
        if (!string.IsNullOrEmpty(model.DonusAdresi) && Url.IsLocalUrl(model.DonusAdresi))
            return LocalRedirect(model.DonusAdresi);
        return RedirectToAction("Index", "Panel");
    }

    // -------------------------------------------------------------- kayıt

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Kayit()
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToAction("Index", "Panel");
        return View(new KayitModel());
    }

    [AllowAnonymous]
    [HttpPost]
    public async Task<IActionResult> Kayit(KayitModel model)
    {
        var eposta = IstekUzantilari.EpostaNormallestir(model.Eposta);
        if (await db.Kullanici.AnyAsync(k => k.Eposta == eposta))
            ModelState.AddModelError(nameof(model.Eposta), "Bu e-posta ile kayıtlı bir hesap var.");
        if (!ModelState.IsValid) return View(model);

        // Kayıt olan herkes İZLEYİCİ başlar: görür ama değiştiremez.
        // Sürücü yetkisini filo yöneticisi verir (Kullanıcılar sayfası).
        var kullanici = new Kullanici
        {
            AdSoyad = model.AdSoyad.Trim(),
            Eposta = eposta,
            RolId = Roller.IzleyiciId,
            RotasyonSirasi = null,
            Aktif = true,
            KayitTarihi = Saat.Simdi,
            SonGirisTarihi = Saat.Simdi,
        };
        kullanici.SifreHash = sifreler.Ozetle(kullanici, model.Sifre);

        db.Kullanici.Add(kullanici);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // İki kişi aynı anda aynı e-postayla kayıt olursa veritabanındaki
            // UQ_Kullanici_Eposta kısıtı ikincisini durdurur.
            ModelState.AddModelError(nameof(model.Eposta), "Bu e-posta ile kayıtlı bir hesap var.");
            return View(model);
        }

        await OturumServisi.OturumAcAsync(HttpContext, kullanici, Roller.Izleyici, beniHatirla: false);
        TempData["Bilgi"] = "Hesabınız oluşturuldu. İzleyici olarak giriş yaptınız; " +
                            "araç kullanabilmek için filo yöneticisinin sizi sürücü yapması gerekir.";
        return RedirectToAction("Index", "Panel");
    }

    /// <summary>
    /// AJAX: kayıt formunda e-posta yazılırken kullanılabilir mi diye bakılır
    /// (wwwroot/js/kayit.js).
    /// </summary>
    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> EpostaKontrol(string? eposta)
    {
        if (string.IsNullOrWhiteSpace(eposta) || !eposta.Contains('@'))
            return Json(new { uygun = false, mesaj = "" });

        var normal = IstekUzantilari.EpostaNormallestir(eposta);
        var kayitli = await db.Kullanici.AnyAsync(k => k.Eposta == normal);
        return Json(new
        {
            uygun = !kayitli,
            mesaj = kayitli ? "Bu e-posta ile kayıtlı bir hesap var." : "Bu e-posta kullanılabilir.",
        });
    }

    // -------------------------------------------------------------- çıkış

    [HttpPost]
    public async Task<IActionResult> Cikis()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Giris));
    }

    [AllowAnonymous]
    public IActionResult ErisimReddedildi() => View();

    // ----------------------------------------------------- şifre değiştir

    [HttpGet]
    public IActionResult SifreDegistir() => View(new SifreDegistirModel());

    [HttpPost]
    public async Task<IActionResult> SifreDegistir(SifreDegistirModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var kullanici = await db.Kullanici.FindAsync(User.KullaniciId());
        if (kullanici is null) return NotFound();

        if (!sifreler.Dogrula(kullanici, model.MevcutSifre))
        {
            ModelState.AddModelError(nameof(model.MevcutSifre), "Mevcut şifre hatalı.");
            return View(model);
        }

        kullanici.SifreHash = sifreler.Ozetle(kullanici, model.YeniSifre);
        await db.SaveChangesAsync();
        TempData["Basari"] = "Şifreniz değiştirildi.";
        return RedirectToAction("Index", "Panel");
    }
}
