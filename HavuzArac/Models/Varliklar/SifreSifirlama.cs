using System;
using System.Collections.Generic;

namespace HavuzArac.Models.Varliklar;

public partial class SifreSifirlama
{
    public int Id { get; set; }

    public int KullaniciId { get; set; }

    public string AnahtarOzeti { get; set; } = null!;

    public DateTime OlusturmaTarihi { get; set; }

    public DateTime SonGecerlilik { get; set; }

    public DateTime? KullanimTarihi { get; set; }

    public virtual Kullanici Kullanici { get; set; } = null!;
}
