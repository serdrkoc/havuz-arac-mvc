using System;
using System.Collections.Generic;

namespace HavuzArac.Models.Varliklar;

public partial class Rol
{
    public byte Id { get; set; }

    public string Kod { get; set; } = null!;

    public string Ad { get; set; } = null!;

    public virtual ICollection<Kullanici> Kullanici { get; set; } = new List<Kullanici>();
}
