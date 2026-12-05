using Microsoft.AspNetCore.Mvc.Rendering;

namespace HavuzArac.Altyapi;

/// <summary>
/// Veritabanındaki sabit değerlerin (CHECK kısıtlı sütunlar) ekrandaki
/// Türkçe karşılıkları. Değerlerin kendisi 01-sema.sql'deki listelerle
/// aynıdır; burada yalnızca gösterim adı eklenir.
/// </summary>
public static class Etiketler
{
    public static readonly IReadOnlyDictionary<string, string> Yakit = new Dictionary<string, string>
    {
        ["Bos"] = "Boş", ["Ceyrek"] = "1/4", ["Yarim"] = "1/2", ["UcCeyrek"] = "3/4", ["Full"] = "Dolu",
    };

    public static readonly IReadOnlyDictionary<string, string> Temizlik = new Dictionary<string, string>
    {
        ["Temiz"] = "Temiz", ["Normal"] = "Normal", ["KirliYikamaGerekli"] = "Kirli — yıkama gerekli",
    };

    public static readonly IReadOnlyDictionary<string, string> MusaitsizlikNedeni = new Dictionary<string, string>
    {
        ["Izin"] = "İzin", ["Seyahat"] = "Seyahat", ["Hastalik"] = "Hastalık", ["Diger"] = "Diğer",
    };

    public static readonly IReadOnlyDictionary<string, string> AtamaDurumu = new Dictionary<string, string>
    {
        ["Planlandi"] = "Planlandı", ["TakasEdildi"] = "Takas edildi",
        ["Kullanilmadi"] = "Kullanılmadı", ["KayitOncesi"] = "Uygulama öncesi",
    };

    public static readonly IReadOnlyDictionary<string, string> TutanakDurumu = new Dictionary<string, string>
    {
        ["OnayBekliyor"] = "Onay bekliyor", ["Tamamlandi"] = "Tamamlandı",
    };

    public static readonly IReadOnlyDictionary<string, string> TutanakTipi = new Dictionary<string, string>
    {
        ["Acilis"] = "Açılış", ["Devir"] = "Devir", ["Duzeltme"] = "Düzeltme",
    };

    /// <summary>Devir/Açılış tutanağında ZORUNLU fotoğraflar, çekim sırasıyla.</summary>
    public static readonly IReadOnlyDictionary<string, string> ZorunluFotograflar = new Dictionary<string, string>
    {
        ["on"] = "Ön", ["arka"] = "Arka", ["sol"] = "Sol", ["sag"] = "Sağ",
        ["km-gostergesi"] = "Km göstergesi", ["yakit-gostergesi"] = "Yakıt göstergesi",
    };

    public static string FotografKonumu(string konum) =>
        konum == "hasar" ? "Hasar" : ZorunluFotograflar.GetValueOrDefault(konum, konum);

    public static string Ad(this IReadOnlyDictionary<string, string> sozluk, string? kod) =>
        kod is null ? "—" : sozluk.GetValueOrDefault(kod, kod);

    public static SelectList Secenekler(this IReadOnlyDictionary<string, string> sozluk, string? secili = null) =>
        new(sozluk, "Key", "Value", secili);

    public static string AtamaDurumRengi(string durum) => durum switch
    {
        "TakasEdildi" => "text-bg-info",
        "Kullanilmadi" => "text-bg-secondary",
        "KayitOncesi" => "text-bg-light border",
        _ => "text-bg-primary",
    };

    public static string TutanakDurumRengi(string durum) =>
        durum == "Tamamlandi" ? "text-bg-success" : "text-bg-warning";
}
