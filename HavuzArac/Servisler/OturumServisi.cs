using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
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
    private const string SifreDamgasiBilgisi = "SifreDamgasi";

    /// <summary>Çerezde taşınan kimlik: Id, ad, e-posta, ROL ve şifre damgası.</summary>
    public static ClaimsPrincipal KimlikOlustur(Kullanici kullanici, string rolKodu)
    {
        var bilgiler = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, kullanici.Id.ToString()),
            new(ClaimTypes.Name, kullanici.AdSoyad),
            new(ClaimTypes.Email, kullanici.Eposta),
            new(ClaimTypes.Role, rolKodu),
            new(SifreDamgasiBilgisi, SifreDamgasi(kullanici)),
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
    /// Kişi KENDİ şifresini değiştirdiğinde çağrılır: şifre damgası değiştiği
    /// için mevcut çerez bir sonraki istekte geçersiz sayılırdı. Çerez yeni
    /// damgayla yeniden verilir; "beni hatırla" tercihi korunur. Diğer
    /// cihazlardaki oturumlar ise kapanır.
    /// </summary>
    public static Task OturumuYenileAsync(HttpContext http, Kullanici kullanici, string rolKodu)
    {
        var kalici = http.Features.Get<IAuthenticateResultFeature>()?.AuthenticateResult?.Properties?.IsPersistent == true;
        return OturumAcAsync(http, kullanici, rolKodu, kalici);
    }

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

        // Şifre, bu oturum açıldıktan sonra değiştiyse (ör. "şifremi unuttum"la
        // sıfırlandıysa) eski oturum geçersizdir: başka cihazda açık kalmış
        // oturumlar da böylece kapanır.
        if (kullanici is null || !kullanici.Aktif
            || baglam.Principal!.FindFirstValue(SifreDamgasiBilgisi) != SifreDamgasi(kullanici))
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

    /// <summary>
    /// Şifre özetinden türetilen kısa damga. Çerezde şifre özetinin kendisi
    /// taşınmaz; yalnızca "şifre o zamandan beri değişti mi" sorusuna yetecek
    /// kadar bilgi (özetin özeti, ilk 16 karakter).
    /// </summary>
    private static string SifreDamgasi(Kullanici kullanici) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(kullanici.SifreHash ?? "")))[..16];
}
