using HavuzArac.Data;
using Microsoft.EntityFrameworkCore;

namespace HavuzArac.Servisler;

/// <summary>
/// Uygulama açılırken çalışır: 02-tohum.sql ile eklenen ekip üyelerinin
/// şifresi yoktur (SifreHash NULL). Burada, yapılandırmadaki başlangıç
/// şifresinden özet üretilir.
///
/// NEDEN SQL BETİĞİNDE DEĞİL: şifre özeti betiğe yazılsaydı depoya girerdi.
/// Başlangıç şifresi yalnızca kullanıcı sırlarında (yerel) ve Azure uygulama
/// ayarında (canlı) durur. Kullanıcılar ilk girişten sonra şifrelerini
/// "Şifre değiştir" sayfasından değiştirir.
/// </summary>
public static class TohumServisi
{
    public static async Task BaslangicSifreleriniAtaAsync(IServiceProvider servisler)
    {
        using var kapsam = servisler.CreateScope();
        var gunluk = kapsam.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Tohum");
        var sifre = kapsam.ServiceProvider.GetRequiredService<IConfiguration>()["Tohum:BaslangicSifresi"];

        try
        {
            var db = kapsam.ServiceProvider.GetRequiredService<HavuzAracContext>();
            var sifresizler = await db.Kullanici.Where(k => k.SifreHash == null).ToListAsync();
            if (sifresizler.Count == 0) return;

            if (string.IsNullOrWhiteSpace(sifre))
            {
                gunluk.LogWarning(
                    "{Sayi} kullanıcının şifresi yok ve Tohum:BaslangicSifresi tanımlı değil; bu kullanıcılar giriş yapamaz.",
                    sifresizler.Count);
                return;
            }

            var sifreServisi = kapsam.ServiceProvider.GetRequiredService<SifreServisi>();
            foreach (var kullanici in sifresizler)
                kullanici.SifreHash = sifreServisi.Ozetle(kullanici, sifre);

            await db.SaveChangesAsync();
            gunluk.LogInformation("{Sayi} kullanıcıya başlangıç şifresi atandı.", sifresizler.Count);
        }
        catch (Exception hata)
        {
            // Veritabanı uyanırken (sunucusuz katman) ilk bağlantı gecikebilir.
            // Uygulamanın açılmasını engelleme; bir sonraki açılışta tekrar denenir.
            gunluk.LogError(hata, "Başlangıç şifreleri atanamadı.");
        }
    }
}
