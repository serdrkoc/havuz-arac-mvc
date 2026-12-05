using HavuzArac.Models.Varliklar;
using Microsoft.AspNetCore.Identity;

namespace HavuzArac.Servisler;

/// <summary>
/// Şifre özetleme. Şifre veritabanında ASLA düz metin durmaz.
///
/// ASP.NET Core'un PasswordHasher sınıfı kullanılır: PBKDF2 (HMAC-SHA512),
/// rastgele tuz, 100.000 tekrar. Aynı şifre iki kullanıcıda farklı özet
/// üretir; özetten şifreye geri dönülemez. (Identity'nin TABLOLARI
/// kullanılmıyor — yalnızca bu algoritma sınıfı.)
/// </summary>
public class SifreServisi
{
    private readonly PasswordHasher<Kullanici> _ozetleyici = new();

    public string Ozetle(Kullanici kullanici, string sifre) =>
        _ozetleyici.HashPassword(kullanici, sifre);

    public bool Dogrula(Kullanici kullanici, string sifre)
    {
        if (string.IsNullOrEmpty(kullanici.SifreHash)) return false;
        var sonuc = _ozetleyici.VerifyHashedPassword(kullanici, kullanici.SifreHash, sifre);
        return sonuc != PasswordVerificationResult.Failed;
    }
}
