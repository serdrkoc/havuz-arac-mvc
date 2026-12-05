using HavuzArac.Altyapi;
using HavuzArac.Data;
using HavuzArac.Models.Varliklar;
using Microsoft.EntityFrameworkCore;

namespace HavuzArac.Servisler;

/// <summary>
/// Haftalık rotasyon: takvimin üretilmesi, bu haftanın bulunması, takas.
///
/// KURAL: Araç her Pazartesi 18:00'de el değiştirir. Sıra, sürücülerin
/// <c>RotasyonSirasi</c> değerine göre döner (1 → 2 → 3 → 4 → 1 ...).
/// Takvim kaydırılmaz: bir devir gecikse bile sonraki haftaların tarihi
/// değişmez — ekip "benim haftam şu hafta" diye plan yapar.
/// </summary>
public class RotasyonServisi(HavuzAracContext db)
{
    /// <summary>Rotasyonun ilk haftası: 17.08.2026 Pazartesi 18:00 (Türkiye).</summary>
    public static readonly DateTime RotasyonBaslangici = new(2026, 8, 17, 18, 0, 0);
    public static readonly TimeSpan HaftaUzunlugu = TimeSpan.FromDays(7);

    /// <summary>Devir beklenen haftalar (Kullanılmadı / Uygulama öncesi hariç).</summary>
    public static bool DevirBeklenir(Atama atama) =>
        atama.Durum is "Planlandi" or "TakasEdildi";

    public Task<Atama?> MevcutHaftaAsync()
    {
        var simdi = Saat.Simdi;
        return db.Atama
            .Include(a => a.PlanlananSurucu)
            .Include(a => a.FiiliSurucu)
            .FirstOrDefaultAsync(a => a.HaftaBaslangic <= simdi && simdi < a.HaftaBitis);
    }

    public Task<List<Kullanici>> RotasyondakilerAsync() =>
        db.Kullanici
            .Where(k => k.Aktif && k.RotasyonSirasi != null)
            .OrderBy(k => k.RotasyonSirasi)
            .ToListAsync();

    /// <summary>
    /// Takvimi bugünden en az <paramref name="ileriHafta"/> hafta sonrasına
    /// kadar uzatır; eklenen hafta sayısını döner. Takvim boşsa rotasyon
    /// başlangıcından, değilse son haftanın sürücüsünden SONRAKİ kişiden
    /// devam eder — zincir kopmaz.
    /// </summary>
    public async Task<int> TakvimiUzatAsync(int ileriHafta = 12)
    {
        var sira = await RotasyondakilerAsync();
        if (sira.Count == 0) return 0;

        var son = await db.Atama.OrderByDescending(a => a.HaftaBaslangic).FirstOrDefaultAsync();
        DateTime baslangic;
        int siradaki;
        if (son is null)
        {
            baslangic = RotasyonBaslangici;
            siradaki = 0;
        }
        else
        {
            baslangic = son.HaftaBitis;
            // Son haftanın sahibi artık rotasyonda değilse (-1) baştan başlanır.
            siradaki = (sira.FindIndex(k => k.Id == son.PlanlananSurucuId) + 1) % sira.Count;
        }

        var hedef = Saat.Simdi.AddDays(7 * ileriHafta);
        var eklenen = 0;
        while (baslangic < hedef)
        {
            var surucu = sira[siradaki];
            db.Atama.Add(new Atama
            {
                HaftaBaslangic = baslangic,
                HaftaBitis = baslangic + HaftaUzunlugu,
                PlanlananSurucuId = surucu.Id,
                FiiliSurucuId = surucu.Id,
                Durum = "Planlandi",
            });
            baslangic += HaftaUzunlugu;
            siradaki = (siradaki + 1) % sira.Count;
            eklenen++;
        }

        await db.SaveChangesAsync();
        return eklenen;
    }

    /// <summary>
    /// İki haftanın FİİLİ sürücülerini değiştirir. Planlanan sürücü değişmez:
    /// takvimde "hak sahibi" olarak üstü çizili görünmeye devam eder.
    /// Hata varsa açıklamasını, başarılıysa null döner.
    /// </summary>
    public async Task<string?> TakasYapAsync(int birinciId, int ikinciId, string neden, string? aciklama)
    {
        if (birinciId == ikinciId) return "Aynı hafta iki kez seçildi.";

        var a = await db.Atama.FindAsync(birinciId);
        var b = await db.Atama.FindAsync(ikinciId);
        if (a is null || b is null) return "Seçilen hafta bulunamadı.";

        var simdi = Saat.Simdi;
        if (a.HaftaBaslangic <= simdi || b.HaftaBaslangic <= simdi)
            return "Yalnızca henüz başlamamış haftalar takas edilebilir.";
        if (!DevirBeklenir(a) || !DevirBeklenir(b))
            return "'Kullanılmadı' işaretli hafta takas edilemez.";
        if (a.FiiliSurucuId == b.FiiliSurucuId)
            return "İki hafta da aynı kişide; takas bir şey değiştirmez.";

        (a.FiiliSurucuId, b.FiiliSurucuId) = (b.FiiliSurucuId, a.FiiliSurucuId);

        foreach (var (hafta, karsi) in new[] { (a, b), (b, a) })
        {
            if (hafta.FiiliSurucuId == hafta.PlanlananSurucuId)
            {
                // Geri takas: hafta asıl sahibine döndü
                hafta.Durum = "Planlandi";
                hafta.TakasAtamaId = null;
                hafta.TakasNedeni = null;
                hafta.TakasAciklama = null;
            }
            else
            {
                hafta.Durum = "TakasEdildi";
                hafta.TakasAtamaId = karsi.Id;
                hafta.TakasNedeni = neden;
                hafta.TakasAciklama = string.IsNullOrWhiteSpace(aciklama) ? null : aciklama.Trim();
            }
        }

        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>
    /// Verilen haftalarda, haftanın fiili sürücüsünün müsait olmadığı
    /// kayıtlar. Anahtar: Atama.Id.
    /// </summary>
    public async Task<Dictionary<int, List<Musaitsizlik>>> CakismalarAsync(IReadOnlyCollection<Atama> haftalar)
    {
        var sonuc = new Dictionary<int, List<Musaitsizlik>>();
        if (haftalar.Count == 0) return sonuc;

        var ilk = DateOnly.FromDateTime(haftalar.Min(h => h.HaftaBaslangic));
        var son = DateOnly.FromDateTime(haftalar.Max(h => h.HaftaBitis));
        var kayitlar = await db.Musaitsizlik.AsNoTracking()
            .Where(m => m.BaslangicTarihi <= son && m.BitisTarihi >= ilk)
            .ToListAsync();

        foreach (var hafta in haftalar)
        {
            var bas = DateOnly.FromDateTime(hafta.HaftaBaslangic);
            var bit = DateOnly.FromDateTime(hafta.HaftaBitis);
            var cakisan = kayitlar
                .Where(m => m.KullaniciId == hafta.FiiliSurucuId
                            && m.BaslangicTarihi <= bit && m.BitisTarihi >= bas)
                .ToList();
            if (cakisan.Count > 0) sonuc[hafta.Id] = cakisan;
        }
        return sonuc;
    }
}
