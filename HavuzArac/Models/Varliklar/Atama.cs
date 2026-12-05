using System;
using System.Collections.Generic;

namespace HavuzArac.Models.Varliklar;

public partial class Atama
{
    public int Id { get; set; }

    public DateTime HaftaBaslangic { get; set; }

    public DateTime HaftaBitis { get; set; }

    public int PlanlananSurucuId { get; set; }

    public int? FiiliSurucuId { get; set; }

    public string Durum { get; set; } = null!;

    public int? TakasAtamaId { get; set; }

    public string? TakasNedeni { get; set; }

    public string? TakasAciklama { get; set; }

    public virtual Kullanici? FiiliSurucu { get; set; }

    public virtual ICollection<Atama> InverseTakasAtama { get; set; } = new List<Atama>();

    public virtual Kullanici PlanlananSurucu { get; set; } = null!;

    public virtual Atama? TakasAtama { get; set; }

    public virtual ICollection<Tutanak> Tutanak { get; set; } = new List<Tutanak>();
}
