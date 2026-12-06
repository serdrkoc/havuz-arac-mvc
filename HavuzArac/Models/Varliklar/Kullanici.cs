using System;
using System.Collections.Generic;

namespace HavuzArac.Models.Varliklar;

public partial class Kullanici
{
    public int Id { get; set; }

    public string AdSoyad { get; set; } = null!;

    public string Eposta { get; set; } = null!;

    public string? SifreHash { get; set; }

    public byte RolId { get; set; }

    public byte? RotasyonSirasi { get; set; }

    public bool Aktif { get; set; }

    public DateTime KayitTarihi { get; set; }

    public DateTime? SonGirisTarihi { get; set; }

    public virtual ICollection<Atama> AtamaFiiliSurucu { get; set; } = new List<Atama>();

    public virtual ICollection<Atama> AtamaPlanlananSurucu { get; set; } = new List<Atama>();

    public virtual ICollection<Musaitsizlik> Musaitsizlik { get; set; } = new List<Musaitsizlik>();

    public virtual Rol Rol { get; set; } = null!;

    public virtual ICollection<SifreSifirlama> SifreSifirlama { get; set; } = new List<SifreSifirlama>();

    public virtual ICollection<Tutanak> TutanakDevralan { get; set; } = new List<Tutanak>();

    public virtual ICollection<Tutanak> TutanakDevreden { get; set; } = new List<Tutanak>();

    public virtual ICollection<Tutanak> TutanakOlusturan { get; set; } = new List<Tutanak>();
}
