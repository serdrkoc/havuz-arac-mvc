using HavuzArac.Models.Varliklar;
using HavuzArac.Servisler;

namespace HavuzArac.Models.Gorunum;

// Görünüm modelleri: bir sayfanın ihtiyaç duyduğu veriyi tek nesnede toplar.
// Controller doldurur, View yalnızca gösterir — View veritabanına gitmez.

/// <summary>Panelde gösterilen uyarı. Seviye: danger / warning / info (Bootstrap renkleri).</summary>
public record Uyari(string Seviye, string Metin, string? Baglanti = null, string? BaglantiMetni = null);

public record DengeSatiri(string AdSoyad, int Sira, int HaftaSayisi, int FiiliGun);

public class PanelModel
{
    public Arac? Arac { get; set; }
    public Kullanici? AracKimde { get; set; }
    public DateTime? AracKimdeSince { get; set; }
    public Atama? BuHafta { get; set; }
    public bool BuHaftaDevirYapildi { get; set; }
    public List<Atama> SonrakiHaftalar { get; set; } = [];
    public List<Uyari> Uyarilar { get; set; } = [];
    public List<DengeSatiri> KullanimDengesi { get; set; } = [];
}

public class TakvimSatiri
{
    public required Atama Atama { get; init; }
    public bool BuHafta { get; init; }
    public bool Gecmis { get; init; }
    public Tutanak? Tutanak { get; init; }
    public List<Musaitsizlik> Cakismalar { get; init; } = [];
}

public class TutanakListeSatiri
{
    public required Tutanak Tutanak { get; init; }
    public required EtkinDegerler Etkin { get; init; }
    public bool OnayimiBekliyor { get; init; }
}

/// <summary>Fotoğrafın içeriği olmadan bilgisi — sayfada &lt;img src="/Tutanak/Fotograf/Id"&gt; ile gösterilir.</summary>
public record FotografBilgisi(int Id, string Konum, int Boyut);

public class TutanakDetayModel
{
    public required Tutanak Tutanak { get; init; }
    public required EtkinDegerler Etkin { get; init; }
    public List<FotografBilgisi> Fotograflar { get; init; } = [];
    public bool OnayimiBekliyor { get; init; }
    public bool Duzenlenebilir { get; init; }
    public bool Duzeltilebilir { get; init; }
}

/// <summary>Tutanak formunun gösterimi için: form değerleri + sistemin belirlediği bağlam.</summary>
public class TutanakFormSayfasi
{
    public required Formlar.TutanakFormModel Form { get; init; }
    public List<Atama> Haftalar { get; init; } = [];
    public TutanakBaglami? Baglam { get; init; }
    /// <summary>Düzenlemede mevcut fotoğraflar.</summary>
    public List<FotografBilgisi> MevcutFotograflar { get; init; } = [];
    public string Mod { get; init; } = "Olustur";   // Olustur | Duzenle | Duzeltme
    public Tutanak? Kaynak { get; init; }
}
