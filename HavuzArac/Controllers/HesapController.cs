using System.Security.Claims;
using HavuzArac.Altyapi;
using HavuzArac.Data;
using HavuzArac.Models.Formlar;
using HavuzArac.Models.Varliklar;
using HavuzArac.Servisler;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace HavuzArac.Controllers;

/// <summary>Giriş, kayıt, çıkış, şifre değiştirme ve "şifremi unuttum".</summary>
public class HesapController(
    HavuzAracContext db,
    SifreServisi sifreler,
    SifreSifirlamaServisi sifirlama,
    IConfiguration ayarlar) : Controller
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

        // Bu cihazdaki oturum yeni şifreyle sürer; başka cihazlardakiler kapanır
        await OturumServisi.OturumuYenileAsync(HttpContext, kullanici, User.FindFirstValue(ClaimTypes.Role)!);
        TempData["Basari"] = "Şifreniz değiştirildi. Başka cihazlardaki oturumlarınız kapatıldı.";
        return RedirectToAction("Index", "Panel");
    }

    // ---------------------------------------------------- şifremi unuttum

    [AllowAnonymous]
    [HttpGet]
    public IActionResult SifremiUnuttum() => View(new SifremiUnuttumModel());

    [AllowAnonymous]
    [HttpPost]
    [EnableRateLimiting(SifirlamaSiniri)]
    public async Task<IActionResult> SifremiUnuttum(SifremiUnuttumModel model)
    {
        if (!ModelState.IsValid) return View(model);

        await sifirlama.BaglantiGonderAsync(model.Eposta, anahtar => SifirlamaAdresi(anahtar));

        // Adres kayıtlı olsa da olmasa da AYNI cevap: "bu e-posta kayıtlı mı"
        // bilgisi bu sayfadan öğrenilemesin
        TempData["Bilgi"] = "Bu e-posta adresi kayıtlıysa şifre sıfırlama bağlantısı gönderildi. " +
                            $"Gelen kutunuzu (ve Gereksiz/Junk klasörünü) kontrol edin; bağlantı " +
                            $"{(int)SifreSifirlamaServisi.GecerlilikSuresi.TotalMinutes} dakika geçerlidir.";
        return RedirectToAction(nameof(Giris));
    }

    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> SifreSifirla(string? anahtar)
    {
        GizliSayfaBasliklari();
        var kayit = await sifirlama.GecerliKaydiBulAsync(anahtar);
        if (kayit is null) return View("SifreSifirlaGecersiz");

        ViewBag.Eposta = kayit.Kullanici.Eposta;
        return View(new SifreSifirlaModel { Anahtar = anahtar! });
    }

    [AllowAnonymous]
    [HttpPost]
    [EnableRateLimiting(SifirlamaSiniri)]
    public async Task<IActionResult> SifreSifirla(SifreSifirlaModel model)
    {
        GizliSayfaBasliklari();
        // Anahtar form gönderilirken yeniden denetlenir: bu arada süresi dolmuş
        // ya da başka sekmede kullanılmış olabilir
        var kayit = await sifirlama.GecerliKaydiBulAsync(model.Anahtar);
        if (kayit is null) return View("SifreSifirlaGecersiz");

        if (!ModelState.IsValid)
        {
            ViewBag.Eposta = kayit.Kullanici.Eposta;
            return View(model);
        }

        await sifirlama.SifreyiDegistirAsync(kayit, model.YeniSifre);

        // Bu tarayıcıda başka bir hesap açıksa kapat; kişi yeni şifresiyle girsin
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        TempData["Basari"] = "Şifreniz değiştirildi. Yeni şifrenizle giriş yapabilirsiniz.";
        return RedirectToAction(nameof(Giris));
    }

    /// <summary>Aynı IP'den 15 dakikada en fazla 10 istek (Program.cs).</summary>
    public const string SifirlamaSiniri = "sifre-sifirlama";

    /// <summary>
    /// E-postadaki bağlantının adresi. Canlıda sabit taban adres kullanılır
    /// (Uygulama:TabanAdres): adres, isteğin Host başlığından üretilseydi
    /// sahte bir Host'la başkasına giden e-postaya yabancı bir adres
    /// yerleştirilebilirdi (host header injection).
    /// </summary>
    private string SifirlamaAdresi(string anahtar)
    {
        var yol = Url.Action(nameof(SifreSifirla), "Hesap", new { anahtar })!;
        var taban = ayarlar["Uygulama:TabanAdres"];
        return string.IsNullOrWhiteSpace(taban)
            ? $"{Request.Scheme}://{Request.Host}{yol}"
            : taban.TrimEnd('/') + yol;
    }

    /// <summary>
    /// Sıfırlama sayfası adreste anahtar taşır: tarayıcı önbelleğe almasın,
    /// başka siteye giden isteklerde (Referer) adres sızmasın.
    /// </summary>
    private void GizliSayfaBasliklari()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
    }
}
