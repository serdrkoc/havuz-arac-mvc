using System.Security.Claims;
using System.Security.Cryptography;
using HavuzArac.Altyapi;
using HavuzArac.Data;
using HavuzArac.Models.Varliklar;
using Microsoft.EntityFrameworkCore;

namespace HavuzArac.Servisler;

/// <summary>Bir devir tutanağı açılırken sistemin kendisinin belirlediği bilgiler.</summary>
public record TutanakBaglami(Atama Atama, Kullanici? Devreden, Kullanici Devralan, Arac Arac, string Tip);

/// <summary>
/// Tutanağın geçerli değerleri: düzeltme tutanağı varsa onun değerleri,
/// yoksa tutanağın kendisi.
/// </summary>
public record EtkinDegerler(
    int Km, string YakitSeviyesi, string TemizlikDurumu,
    bool HasarVarMi, string? HasarAciklama, string? Notlar, Tutanak? Duzeltme);

/// <summary>
/// Devir teslim tutanağının iş kuralları.
///
///   • Aracı DEVREDEN kişi tutanağı açar; onun onayı açılışta kaydedilir.
///   • DEVRALAN onaylayınca tutanak tamamlanır ve aracın km'si güncellenir.
///   • Onay beklerken oluşturan kişi (veya yönetici) düzenleyebilir/silebilir.
///   • Tamamlanan tutanak DEĞİŞMEZ; yanlışsa yönetici Düzeltme tutanağı açar.
///   • Aynı anda yalnızca bir tutanak onay bekleyebilir (zincir sırası).
/// </summary>
public class TutanakServisi(HavuzAracContext db)
{
    public const int AzamiFotografBoyutu = 8 * 1024 * 1024;

    public Task<Arac?> AktifAracAsync() => db.Arac.FirstOrDefaultAsync(a => a.Aktif);

    /// <summary>Son TAMAMLANMIŞ devir. Devralanı, aracı şu an elinde tutan kişidir.</summary>
    public Task<Tutanak?> SonDevirAsync() =>
        db.Tutanak
            .Include(t => t.Devralan)
            .Include(t => t.Atama)
            .Where(t => t.Durum == "Tamamlandi" && t.Tip != "Duzeltme")
            .OrderByDescending(t => t.DevirTarihi).ThenByDescending(t => t.TutanakNo)
            .FirstOrDefaultAsync();

    public Task<Tutanak?> BekleyenTutanakAsync() =>
        db.Tutanak.FirstOrDefaultAsync(t => t.Durum == "OnayBekliyor");

    /// <summary>
    /// Tutanak açılabilecek haftalar: son devirden sonraki, başlamış (ya da
    /// 24 saat içinde başlayacak), devir beklenen, henüz tutanağı olmayan ve
    /// aracın gerçekten el değiştireceği haftalar.
    /// </summary>
    public async Task<List<Atama>> DevirBekleyenHaftalarAsync()
    {
        var simdi = Saat.Simdi;
        var sonDevir = await SonDevirAsync();

        // Hiç devir yoksa (ilk kayıt) geçmiş haftalar önerilmez: yalnızca
        // içinde bulunulan ve hemen başlayacak hafta.
        var altSinir = sonDevir?.Atama.HaftaBaslangic ?? simdi.AddDays(-7);
        var ustSinir = simdi.AddHours(24);

        var adaylar = await db.Atama
            .Include(a => a.FiiliSurucu)
            .Where(a => a.HaftaBaslangic > altSinir && a.HaftaBaslangic <= ustSinir
                        && (a.Durum == "Planlandi" || a.Durum == "TakasEdildi")
                        && !a.Tutanak.Any(t => t.Tip != "Duzeltme"))
            .OrderBy(a => a.HaftaBaslangic)
            .ToListAsync();

        // Araç zaten haftanın sürücüsündeyse devir yoktur
        return adaylar
            .Where(a => a.FiiliSurucuId is not null && a.FiiliSurucuId != sonDevir?.DevralanId)
            .ToList();
    }

    /// <summary>Seçilen hafta için devreden, devralan, araç ve tutanak tipi.</summary>
    public async Task<(TutanakBaglami? Baglam, string? Hata)> BaglamAsync(int atamaId)
    {
        var atama = await db.Atama.Include(a => a.FiiliSurucu).FirstOrDefaultAsync(a => a.Id == atamaId);
        if (atama?.FiiliSurucu is null) return (null, "Hafta bulunamadı.");

        var arac = await AktifAracAsync();
        if (arac is null) return (null, "Havuzda aktif araç yok. Önce Araçlar sayfasından bir aracı aktif yapın.");

        var devreden = (await SonDevirAsync())?.Devralan;
        if (devreden?.Id == atama.FiiliSurucuId)
            return (null, "Araç zaten bu haftanın sürücüsünde; devir gerekmiyor.");

        return (new TutanakBaglami(atama, devreden, atama.FiiliSurucu, arac,
                                   devreden is null ? "Acilis" : "Devir"), null);
    }

    /// <summary>Tutanağı devreden (ilk kayıtta devralan) veya yönetici açabilir.</summary>
    public static bool OlusturabilirMi(ClaimsPrincipal kullanici, TutanakBaglami baglam)
    {
        if (kullanici.YoneticiMi()) return true;
        var ben = kullanici.KullaniciId();
        return baglam.Devreden is not null ? baglam.Devreden.Id == ben : baglam.Devralan.Id == ben;
    }

    public static bool DuzenlenebilirMi(Tutanak t, ClaimsPrincipal kullanici) =>
        t.Durum == "OnayBekliyor"
        && (kullanici.YoneticiMi() || t.OlusturanId == kullanici.KullaniciId());

    /// <summary>Bu kullanıcının onayı bu tutanakta bekleniyor mu?</summary>
    public static bool OnayiBekleniyorMu(Tutanak t, int kullaniciId) =>
        t.Durum == "OnayBekliyor"
        && ((t.DevredenId == kullaniciId && t.DevredenOnayTarihi is null)
            || (t.DevralanId == kullaniciId && t.DevralanOnayTarihi is null));

    public static bool TamamlandiMi(Tutanak t) => t.Tip switch
    {
        "Duzeltme" => true,
        "Acilis" => t.DevralanOnayTarihi is not null,
        _ => t.DevredenOnayTarihi is not null && t.DevralanOnayTarihi is not null,
    };

    /// <summary>
    /// Oluşturan kişi tutanağın tarafıysa onun onayını işler; gerekli
    /// onaylar tamamsa tutanağı tamamlar ve aracın km'sini günceller.
    /// </summary>
    public static void OnaylariUygula(Tutanak t, Arac arac, int olusturanId)
    {
        var simdi = Saat.Simdi;
        t.DevredenOnayTarihi = t.DevredenId == olusturanId ? simdi : null;
        t.DevralanOnayTarihi = t.DevralanId == olusturanId ? simdi : null;
        TamamsaKapat(t, arac);
    }

    private static void TamamsaKapat(Tutanak t, Arac arac)
    {
        if (!TamamlandiMi(t)) return;
        t.Durum = "Tamamlandi";
        if (t.Km > arac.GuncelKm) arac.GuncelKm = t.Km;
    }

    /// <summary>Taraflardan birinin onayı. Hata varsa açıklamasını döner.</summary>
    public async Task<(Tutanak? Tutanak, string? Hata)> OnaylaAsync(int tutanakId, int kullaniciId)
    {
        var t = await db.Tutanak.Include(x => x.Arac).FirstOrDefaultAsync(x => x.Id == tutanakId);
        if (t is null) return (null, "Tutanak bulunamadı.");
        if (t.Durum != "OnayBekliyor") return (null, "Bu tutanak onay beklemiyor.");

        var simdi = Saat.Simdi;
        if (t.DevredenId == kullaniciId && t.DevredenOnayTarihi is null)
            t.DevredenOnayTarihi = simdi;
        else if (t.DevralanId == kullaniciId && t.DevralanOnayTarihi is null)
            t.DevralanOnayTarihi = simdi;
        else
            return (null, "Bu tutanakta onayı beklenen taraf siz değilsiniz.");

        TamamsaKapat(t, t.Arac);
        await db.SaveChangesAsync();
        return (t, null);
    }

    public async Task<int> SonrakiTutanakNoAsync() =>
        (await db.Tutanak.MaxAsync(t => (int?)t.TutanakNo) ?? 0) + 1;

    public static EtkinDegerler Etkin(Tutanak t)
    {
        var duzeltme = t.InverseDuzeltilenTutanak
            .Where(d => d.Durum == "Tamamlandi")
            .OrderByDescending(d => d.TutanakNo)
            .FirstOrDefault();
        var kaynak = duzeltme ?? t;
        return new EtkinDegerler(kaynak.Km, kaynak.YakitSeviyesi, kaynak.TemizlikDurumu,
                                 kaynak.HasarVarMi, kaynak.HasarAciklama, kaynak.Notlar, duzeltme);
    }

    // ------------------------------------------------------------ fotoğraf

    /// <summary>
    /// Yüklenen dosyanın gerçekten resim olduğunu İÇERİĞİNDEN doğrular.
    /// Tarayıcının bildirdiği tür (Content-Type) değiştirilebilir; dosyanın
    /// ilk baytları (imza) değiştirilemez.
    /// </summary>
    public static string? ResimTuru(byte[] icerik)
    {
        if (icerik.Length > 3 && icerik[0] == 0xFF && icerik[1] == 0xD8 && icerik[2] == 0xFF)
            return "image/jpeg";
        if (icerik.Length > 8 && icerik[0] == 0x89 && icerik[1] == 0x50 && icerik[2] == 0x4E && icerik[3] == 0x47)
            return "image/png";
        if (icerik.Length > 12 && icerik[0] == 'R' && icerik[1] == 'I' && icerik[2] == 'F' && icerik[3] == 'F'
            && icerik[8] == 'W' && icerik[9] == 'E' && icerik[10] == 'B' && icerik[11] == 'P')
            return "image/webp";
        return null;
    }

    /// <summary>Dosyadan Fotograf varlığı üretir; geçersizse hata metni döner.</summary>
    public static async Task<(Fotograf? Fotograf, string? Hata)> FotografOkuAsync(IFormFile dosya, string konum)
    {
        var ad = Etiketler.FotografKonumu(konum);
        if (dosya.Length == 0) return (null, $"{ad} fotoğrafı boş.");
        if (dosya.Length > AzamiFotografBoyutu) return (null, $"{ad} fotoğrafı 8 MB'tan büyük.");

        using var bellek = new MemoryStream();
        await dosya.CopyToAsync(bellek);
        var icerik = bellek.ToArray();

        var tur = ResimTuru(icerik);
        if (tur is null) return (null, $"{ad}: yalnızca JPEG, PNG veya WEBP resim yüklenebilir.");

        return (new Fotograf
        {
            Konum = konum,
            IcerikTuru = tur,
            Icerik = icerik,
            Boyut = icerik.Length,
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(icerik)),
            YuklemeTarihi = Saat.Simdi,
        }, null);
    }
}
