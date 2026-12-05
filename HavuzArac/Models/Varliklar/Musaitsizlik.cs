using System;
using System.Collections.Generic;

namespace HavuzArac.Models.Varliklar;

public partial class Musaitsizlik
{
    public int Id { get; set; }

    public int KullaniciId { get; set; }

    public DateOnly BaslangicTarihi { get; set; }

    public DateOnly BitisTarihi { get; set; }

    public string Neden { get; set; } = null!;

    public string? Aciklama { get; set; }

    public DateTime OlusturmaTarihi { get; set; }

    public virtual Kullanici Kullanici { get; set; } = null!;
}
