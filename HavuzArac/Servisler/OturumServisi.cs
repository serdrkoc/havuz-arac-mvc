using System.Security.Claims;
using HavuzArac.Altyapi;
using HavuzArac.Data;
using HavuzArac.Models.Varliklar;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace HavuzArac.Servisler;

/// <summary>
/// Kimlik doğrulama (authentication) yardımcıları: oturum açma ve her
/// istekte oturumun hâlâ geçerli olduğunu doğrulama.
/// </summary>
public static class OturumServisi
{
    /// <summary>Çerezde taşınan kimlik: Id, ad, e-posta ve ROL.</summary>
    public static ClaimsPrincipal KimlikOlustur(Kullanici kullanici, string rolKodu)
    {
        var bilgiler = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, kullanici.Id.ToString()),
            new(ClaimTypes.Name, kullanici.AdSoyad),
            new(ClaimTypes.Email, kullanici.Eposta),
            new(ClaimTypes.Role, rolKodu),
        };
        var kimlik = new ClaimsIdentity(bilgiler, CookieAuthenticationDefaults.AuthenticationScheme);
        return new ClaimsPrincipal(kimlik);
    }

    public static Task OturumAcAsync(HttpContext http, Kullanici kullanici, string rolKodu, bool beniHatirla) =>
        http.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            KimlikOlustur(kullanici, rolKodu),
            new AuthenticationProperties
            {
                // "Beni hatırla" seçilmezse çerez tarayıcı kapanınca silinir
                IsPersistent = beniHatirla,
                ExpiresUtc = beniHatirla ? DateTimeOffset.UtcNow.AddDays(14) : null,
            });

    /// <summary>
    /// Her istekte çalışır (çerez doğrulandıktan sonra).
    ///
    /// NEDEN: çerez imzalıdır ama içindeki rol, OTURUM AÇILDIĞI ANDAKİ roldür.
    /// Yönetici birini pasife alır ya da rolünü düşürürse, eski çerez o kişiye
    /// yetkiyi taşımaya devam ederdi. Burada kullanıcı veritabanından
    /// yeniden okunur: pasifse oturum düşer, rolü değiştiyse kimlik yenilenir.
    /// </summary>
    public static async Task OturumuDogrulaAsync(CookieValidatePrincipalContext baglam)
    {
        var id = baglam.Principal.KullaniciIdVeyaBos();
        if (id is null)
        {
            baglam.RejectPrincipal();
            return;
        }

        var db = baglam.HttpContext.RequestServices.GetRequiredService<HavuzAracContext>();
        var kullanici = await db.Kullanici.AsNoTracking()
            .Include(k => k.Rol)
            .FirstOrDefaultAsync(k => k.Id == id);

        if (kullanici is null || !kullanici.Aktif)
        {
            baglam.RejectPrincipal();
            await baglam.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return;
        }

        var cerezdekiRol = baglam.Principal!.FindFirstValue(ClaimTypes.Role);
        var cerezdekiAd = baglam.Principal!.FindFirstValue(ClaimTypes.Name);
        if (cerezdekiRol != kullanici.Rol.Kod || cerezdekiAd != kullanici.AdSoyad)
        {
            baglam.ReplacePrincipal(KimlikOlustur(kullanici, kullanici.Rol.Kod));
            baglam.ShouldRenew = true;
        }
    }
}
