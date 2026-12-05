using System;
using System.Collections.Generic;

namespace HavuzArac.Models.Varliklar;

public partial class Fotograf
{
    public int Id { get; set; }

    public int TutanakId { get; set; }

    public string Konum { get; set; } = null!;

    public string IcerikTuru { get; set; } = null!;

    public byte[] Icerik { get; set; } = null!;

    public int Boyut { get; set; }

    public string Sha256 { get; set; } = null!;

    public DateTime YuklemeTarihi { get; set; }

    public virtual Tutanak Tutanak { get; set; } = null!;
}
