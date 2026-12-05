using System;
using System.Collections.Generic;

namespace HavuzArac.Models.Varliklar;

public partial class Arac
{
    public int Id { get; set; }

    public string Plaka { get; set; } = null!;

    public string MarkaModel { get; set; } = null!;

    public short? ModelYili { get; set; }

    public int GuncelKm { get; set; }

    public bool Aktif { get; set; }

    public virtual ICollection<Tutanak> Tutanak { get; set; } = new List<Tutanak>();
}
