using HavuzArac.Data;
using Microsoft.EntityFrameworkCore;

namespace HavuzArac.Servisler;

/// <summary>
/// Uygulama açılırken çalışır: 02-tohum.sql ile eklenen ekip üyelerinin
/// şifresi yoktur (SifreHash NULL). Burada, yapılandırmadaki başlangıç
/// şifresinden özet üretilir.
///
/// NEDEN SQL BETİĞİNDE DEĞİL: şifre özeti betiğe yazılsaydı depoya girerdi.
/// Başlangıç şifresi yalnızca kurulum sırasında, kullanıcı sırlarında
/// (user-secrets) ya da uygulama ayarında durur. Kullanıcılar ilk girişten
/// sonra şifrelerini "Şifre değiştir" sayfasından değiştirir.
/// </summary>
public static class TohumServisi
{
    public static async Task BaslangicSifreleriniAtaAsync(IServiceProvider servisler)
    {
        using var kapsam = servisler.CreateScope();
        var gunluk = kapsam.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Tohum");
        var sifre = kapsam.ServiceProvider.GetRequiredService<IConfiguration>()["Tohum:BaslangicSifresi"];

        // Şifre tanımlı değilse veritabanına hiç gidilmez: sunucusuz (serverless)
        // veritabanı, uygulama her yeniden başladığında boş yere uyandırılmasın.
        // Şifreler bir kez atandıktan sonra bu ayar kaldırılabilir.
        if (string.IsNullOrWhiteSpace(sifre)) return;

        try
        {
            var db = kapsam.ServiceProvider.GetRequiredService<HavuzAracContext>();
            var sifresizler = await db.Kullanici.Where(k => k.SifreHash == null).ToListAsync();
            if (sifresizler.Count == 0) return;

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
