using System.Globalization;
using System.Security.Claims;
using HavuzArac.Altyapi;
using HavuzArac.Data;
using HavuzArac.Models.Gorunum;
using Microsoft.EntityFrameworkCore;

namespace HavuzArac.Servisler;

/// <summary>Ana sayfa (panel) verisi: araç kimde, bu hafta, uyarılar, kullanım dengesi.</summary>
public class PanelServisi(HavuzAracContext db, RotasyonServisi rotasyon, TutanakServisi tutanaklar)
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public async Task<PanelModel> PanelAsync(ClaimsPrincipal kullanici)
    {
        var simdi = Saat.Simdi;
        var model = new PanelModel
        {
            Arac = await tutanaklar.AktifAracAsync(),
            BuHafta = await rotasyon.MevcutHaftaAsync(),
        };

        var sonDevir = await tutanaklar.SonDevirAsync();
        model.AracKimde = sonDevir?.Devralan;
        model.AracKimdeSince = sonDevir?.DevirTarihi;

        if (model.BuHafta is not null)
            model.BuHaftaDevirYapildi = await db.Tutanak.AnyAsync(t => t.AtamaId == model.BuHafta.Id && t.Tip != "Duzeltme");

        model.SonrakiHaftalar = await db.Atama.AsNoTracking()
            .Include(a => a.FiiliSurucu).Include(a => a.PlanlananSurucu)
            .Where(a => a.HaftaBaslangic > simdi)
            .OrderBy(a => a.HaftaBaslangic)
            .Take(4)
            .ToListAsync();

        model.Uyarilar = await UyarilarAsync(kullanici);
        model.KullanimDengesi = await KullanimDengesiAsync();
        return model;
    }

    /// <summary>
    /// Kullanıcıya göre uyarılar. Panelde AJAX ile ayrıca yenilenir
    /// (PanelController.Uyarilar).
    /// </summary>
    public async Task<List<Uyari>> UyarilarAsync(ClaimsPrincipal kullanici)
    {
        var liste = new List<Uyari>();
        var simdi = Saat.Simdi;
        var benId = kullanici.KullaniciId();
        var yonetici = kullanici.YoneticiMi();

        // 1) Bu haftanın devri yapıldı mı?
        var buHafta = await rotasyon.MevcutHaftaAsync();
        var sonDevir = await tutanaklar.SonDevirAsync();
        if (buHafta is not null && RotasyonServisi.DevirBeklenir(buHafta)
            && sonDevir?.DevralanId != buHafta.FiiliSurucuId)
        {
            var tutanakVar = await db.Tutanak.AnyAsync(t => t.AtamaId == buHafta.Id && t.Tip != "Duzeltme");
            if (!tutanakVar)
            {
                var kimden = sonDevir?.Devralan.AdSoyad ?? "—";
                var kime = buHafta.FiiliSurucu?.AdSoyad ?? "—";
                var gecikmis = simdi - buHafta.HaftaBaslangic > TimeSpan.FromHours(24);
                liste.Add(new Uyari(
                    gecikmis ? "danger" : "warning",
                    gecikmis
                        ? $"Gecikmiş devir: {kimden} → {kime} devri {buHafta.HaftaBaslangic.ToString("dd.MM.yyyy HH:mm", Tr)}'den beri kaydedilmedi."
                        : $"Bu haftanın devri bekleniyor: {kimden} → {kime}.",
                    "/Tutanak/Olustur", "Tutanak aç"));
            }
        }

        // 2) Onay bekleyen tutanaklar
        var bekleyenler = await db.Tutanak.AsNoTracking()
            .Include(t => t.Devreden).Include(t => t.Devralan)
            .Where(t => t.Durum == "OnayBekliyor")
            .ToListAsync();
        foreach (var t in bekleyenler)
        {
            if (TutanakServisi.OnayiBekleniyorMu(t, benId))
                liste.Add(new Uyari("warning", $"#{t.TutanakNo} numaralı tutanak onayınızı bekliyor.",
                                    $"/Tutanak/Detay/{t.Id}", "İncele ve onayla"));
            else if (yonetici || t.OlusturanId == benId)
            {
                var kim = t.DevralanOnayTarihi is null ? t.Devralan.AdSoyad : t.Devreden?.AdSoyad;
                liste.Add(new Uyari("info", $"#{t.TutanakNo} numaralı tutanak {kim} onayını bekliyor.",
                                    $"/Tutanak/Detay/{t.Id}", "Görüntüle"));
            }
        }

        // 3) Yaklaşan haftalar: benim haftam ve müsaitsizlik çakışmaları
        var yaklasan = await db.Atama.AsNoTracking()
            .Include(a => a.FiiliSurucu)
            .Where(a => a.HaftaBaslangic > simdi && a.HaftaBaslangic <= simdi.AddDays(28))
            .OrderBy(a => a.HaftaBaslangic)
            .ToListAsync();

        var benimSiradaki = yaklasan.FirstOrDefault(a => a.FiiliSurucuId == benId && RotasyonServisi.DevirBeklenir(a));
        if (benimSiradaki is not null)
            liste.Add(new Uyari("info",
                $"Araç {benimSiradaki.HaftaBaslangic.ToString("dd.MM.yyyy dddd HH:mm", Tr)}'de size geçiyor."));

        var cakismalar = await rotasyon.CakismalarAsync(yaklasan);
        foreach (var hafta in yaklasan.Where(h => cakismalar.ContainsKey(h.Id)))
        {
            if (!yonetici && hafta.FiiliSurucuId != benId) continue;
            var m = cakismalar[hafta.Id][0];
            liste.Add(new Uyari("warning",
                $"{hafta.FiiliSurucu?.AdSoyad}, {hafta.HaftaBaslangic:dd.MM} haftasında müsait değil " +
                $"({Etiketler.MusaitsizlikNedeni.Ad(m.Neden)}: {m.BaslangicTarihi:dd.MM}–{m.BitisTarihi:dd.MM}). Takas gerekebilir.",
                "/Takvim", "Takvime git"));
        }

        return liste;
    }

    /// <summary>
    /// Kullanım dengesi: kim kaç hafta ve FİİLİ kaç gün aracı kullandı.
    ///
    /// Fiili gün, devirden devire geçen gerçek süredir: bir devir gecikirse
    /// teslim eden fazla, alan eksik gün kullanmış görünür. Uygulama öncesi
    /// yaşanan hafta (KayitOncesi) için tutanak yoktur; 7 gün sayılır.
    /// </summary>
    public async Task<List<DengeSatiri>> KullanimDengesiAsync()
    {
        var simdi = Saat.Simdi;
        var surucular = await db.Kullanici.AsNoTracking()
            .Where(k => k.RotasyonSirasi != null)
            .OrderBy(k => k.RotasyonSirasi)
            .ToListAsync();

        var haftalar = await db.Atama.AsNoTracking()
            .Where(a => a.HaftaBaslangic <= simdi && a.Durum != "Kullanilmadi")
            .ToListAsync();

        var devirler = await db.Tutanak.AsNoTracking()
            .Where(t => t.Durum == "Tamamlandi" && t.Tip != "Duzeltme")
            .OrderBy(t => t.DevirTarihi).ThenBy(t => t.TutanakNo)
            .Select(t => new { t.DevralanId, t.DevirTarihi })
            .ToListAsync();

        var gunler = new Dictionary<int, double>();
        for (var i = 0; i < devirler.Count; i++)
        {
            var bitis = i + 1 < devirler.Count ? devirler[i + 1].DevirTarihi : simdi;
            gunler[devirler[i].DevralanId] =
                gunler.GetValueOrDefault(devirler[i].DevralanId) + (bitis - devirler[i].DevirTarihi).TotalDays;
        }
        foreach (var h in haftalar.Where(h => h.Durum == "KayitOncesi" && h.FiiliSurucuId is not null))
            gunler[h.FiiliSurucuId!.Value] = gunler.GetValueOrDefault(h.FiiliSurucuId.Value) + 7;

        return surucular
            .Select(s => new DengeSatiri(
                s.AdSoyad,
                s.RotasyonSirasi!.Value,
                haftalar.Count(h => h.FiiliSurucuId == s.Id),
                (int)Math.Round(gunler.GetValueOrDefault(s.Id))))
            .ToList();
    }
}
