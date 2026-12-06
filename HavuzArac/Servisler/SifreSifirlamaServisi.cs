using System.Net;
using System.Security.Cryptography;
using System.Text;
using HavuzArac.Altyapi;
using HavuzArac.Data;
using HavuzArac.Models.Varliklar;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace HavuzArac.Servisler;

/// <summary>
/// "Şifremi unuttum" akışının iş kuralları.
///
///   1. Kullanıcı e-postasını yazar → rastgele, tahmin edilemez bir anahtar
///      üretilir; veritabanına yalnızca SHA-256 ÖZETİ yazılır
///      (dbo.SifreSifirlama), anahtarın kendisi e-postadaki bağlantıda gider.
///   2. Bağlantı açılınca anahtarın özeti aranır: süresi geçmemiş, daha önce
///      kullanılmamış ve kullanıcı aktifse yeni şifre formu gösterilir.
///   3. Yeni şifre kaydedilince kayıt "kullanıldı" işaretlenir; kullanıcının
///      açıkta kalan diğer bağlantıları da geçersiz olur.
/// </summary>
public class SifreSifirlamaServisi(HavuzAracContext db, SifreServisi sifreler, EpostaKuyrugu epostalar)
{
    public static readonly TimeSpan GecerlilikSuresi = TimeSpan.FromMinutes(30);

    /// <summary>Kötüye kullanıma karşı: aynı kullanıcıya 15 dakikada en fazla 3 bağlantı.</summary>
    private const int PencereBasinaEnFazla = 3;
    private static readonly TimeSpan Pencere = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Kullanıcı varsa ve aktifse sıfırlama bağlantısını e-postayla gönderir.
    /// Kullanıcı yoksa SESSİZCE hiçbir şey yapmaz: çağıran, sonuç ne olursa
    /// olsun aynı mesajı gösterir ("bu e-posta kayıtlı mı" bilgisi sızmasın).
    /// </summary>
    /// <param name="baglantiUret">Anahtardan tam bağlantı adresi üretir (controller verir).</param>
    public async Task BaglantiGonderAsync(string eposta, Func<string, string> baglantiUret)
    {
        var normal = IstekUzantilari.EpostaNormallestir(eposta);
        var kullanici = await db.Kullanici.FirstOrDefaultAsync(k => k.Eposta == normal && k.Aktif);
        if (kullanici is null) return;

        var simdi = Saat.Simdi;
        var sonIstekler = await db.SifreSifirlama
            .CountAsync(s => s.KullaniciId == kullanici.Id && s.OlusturmaTarihi > simdi - Pencere);
        if (sonIstekler >= PencereBasinaEnFazla) return;

        // 32 bayt (256 bit) kriptografik rastgele anahtar; adreste taşınabilsin diye Base64Url
        var anahtar = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        db.SifreSifirlama.Add(new SifreSifirlama
        {
            KullaniciId = kullanici.Id,
            AnahtarOzeti = Ozet(anahtar),
            OlusturmaTarihi = simdi,
            SonGecerlilik = simdi + GecerlilikSuresi,
        });
        await db.SaveChangesAsync();

        var baglanti = baglantiUret(anahtar);
        epostalar.Ekle(EpostaOlustur(kullanici, baglanti));
    }

    /// <summary>Bağlantıdaki anahtar hâlâ geçerliyse kaydı (kullanıcısıyla) döner, değilse null.</summary>
    public async Task<SifreSifirlama?> GecerliKaydiBulAsync(string? anahtar)
    {
        if (string.IsNullOrWhiteSpace(anahtar) || anahtar.Length > 100) return null;

        var ozet = Ozet(anahtar);
        var simdi = Saat.Simdi;
        return await db.SifreSifirlama
            .Include(s => s.Kullanici)
            .FirstOrDefaultAsync(s => s.AnahtarOzeti == ozet
                                      && s.KullanimTarihi == null
                                      && s.SonGecerlilik > simdi
                                      && s.Kullanici.Aktif);
    }

    /// <summary>Yeni şifreyi kaydeder, bağlantıyı ve kullanıcının diğer açık bağlantılarını kapatır.</summary>
    public async Task SifreyiDegistirAsync(SifreSifirlama kayit, string yeniSifre)
    {
        var simdi = Saat.Simdi;
        kayit.Kullanici.SifreHash = sifreler.Ozetle(kayit.Kullanici, yeniSifre);
        kayit.KullanimTarihi = simdi;

        var digerleri = await db.SifreSifirlama
            .Where(s => s.KullaniciId == kayit.KullaniciId && s.Id != kayit.Id && s.KullanimTarihi == null)
            .ToListAsync();
        foreach (var d in digerleri) d.KullanimTarihi = simdi;

        await db.SaveChangesAsync();
    }

    private static string Ozet(string anahtar) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(anahtar)));

    private static EpostaMesaji EpostaOlustur(Kullanici kullanici, string baglanti)
    {
        var dakika = (int)GecerlilikSuresi.TotalMinutes;
        var konu = "Havuz Aracı Takip — şifre sıfırlama";
        var duz =
            $"Merhaba {kullanici.AdSoyad},\n\n" +
            "Havuz Aracı Takip hesabınız için şifre sıfırlama istendi. Yeni şifrenizi belirlemek için " +
            $"aşağıdaki bağlantıyı {dakika} dakika içinde açın:\n\n{baglanti}\n\n" +
            "Bağlantı yalnızca bir kez kullanılabilir. Bu isteği siz yapmadıysanız bu e-postayı " +
            "dikkate almayın; şifreniz değişmez.";

        var ad = WebUtility.HtmlEncode(kullanici.AdSoyad);
        var adres = WebUtility.HtmlEncode(baglanti);
        var html = $"""
            <div style="font-family:Segoe UI,Arial,sans-serif;font-size:15px;color:#1f2933;max-width:520px">
              <p>Merhaba {ad},</p>
              <p>Havuz Aracı Takip hesabınız için şifre sıfırlama istendi. Yeni şifrenizi belirlemek için
                 aşağıdaki düğmeye <strong>{dakika} dakika</strong> içinde tıklayın.</p>
              <p style="margin:24px 0">
                <a href="{adres}" style="background:#206bc4;color:#fff;text-decoration:none;padding:10px 18px;border-radius:6px;display:inline-block">Yeni şifre belirle</a>
              </p>
              <p style="font-size:13px;color:#52606d">Düğme açılmazsa bu adresi tarayıcınıza yapıştırın:<br>{adres}</p>
              <p style="font-size:13px;color:#52606d">Bağlantı yalnızca bir kez kullanılabilir. Bu isteği siz yapmadıysanız
                 bu e-postayı dikkate almayın; şifreniz değişmez.</p>
            </div>
            """;
        return new EpostaMesaji(kullanici.Eposta, kullanici.AdSoyad, konu, duz, html);
    }
}
