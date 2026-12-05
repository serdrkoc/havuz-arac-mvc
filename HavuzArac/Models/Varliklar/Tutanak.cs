using System;
using System.Collections.Generic;

namespace HavuzArac.Models.Varliklar;

public partial class Tutanak
{
    public int Id { get; set; }

    public int TutanakNo { get; set; }

    public string Tip { get; set; } = null!;

    public int AracId { get; set; }

    public int AtamaId { get; set; }

    public int? DevredenId { get; set; }

    public int DevralanId { get; set; }

    public int OlusturanId { get; set; }

    public DateTime DevirTarihi { get; set; }

    public int Km { get; set; }

    public string YakitSeviyesi { get; set; } = null!;

    public string TemizlikDurumu { get; set; } = null!;

    public bool HasarVarMi { get; set; }

    public string? HasarAciklama { get; set; }

    public string? Notlar { get; set; }

    public string Durum { get; set; } = null!;

    public DateTime? DevredenOnayTarihi { get; set; }

    public DateTime? DevralanOnayTarihi { get; set; }

    public int? DuzeltilenTutanakId { get; set; }

    public string? DuzeltmeGerekcesi { get; set; }

    public DateTime KayitZamani { get; set; }

    public virtual Arac Arac { get; set; } = null!;

    public virtual Atama Atama { get; set; } = null!;

    public virtual Kullanici Devralan { get; set; } = null!;

    public virtual Kullanici? Devreden { get; set; }

    public virtual Tutanak? DuzeltilenTutanak { get; set; }

    public virtual ICollection<Fotograf> Fotograf { get; set; } = new List<Fotograf>();

    public virtual ICollection<Tutanak> InverseDuzeltilenTutanak { get; set; } = new List<Tutanak>();

    public virtual Kullanici Olusturan { get; set; } = null!;
}
