using System.ComponentModel.DataAnnotations;
using HavuzArac.Altyapi;

namespace HavuzArac.Models.Formlar;

public class AracFormModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Plaka zorunludur.")]
    [StringLength(15, ErrorMessage = "Plaka en fazla 15 karakter olabilir.")]
    [RegularExpression(@"^\s*\d{2}\s*[A-Za-zÇĞİÖŞÜçğıöşü]{1,3}\s*\d{2,4}\s*$",
        ErrorMessage = "Plaka '34 ABC 123' biçiminde olmalıdır.")]
    [Display(Name = "Plaka")]
    public string Plaka { get; set; } = "";

    [Required(ErrorMessage = "Marka/model zorunludur.")]
    [StringLength(100)]
    [Display(Name = "Marka / model")]
    public string MarkaModel { get; set; } = "";

    [Range(1990, 2100, ErrorMessage = "Model yılı 1990-2100 arasında olmalıdır.")]
    [Display(Name = "Model yılı")]
    public short? ModelYili { get; set; }

    [Required(ErrorMessage = "Kilometre zorunludur.")]
    [Range(0, 2_000_000, ErrorMessage = "Kilometre 0 veya daha büyük olmalıdır.")]
    [Display(Name = "Güncel km")]
    public int GuncelKm { get; set; }

    [Display(Name = "Havuzdaki aktif araç")]
    public bool Aktif { get; set; }
}

public class KullaniciFormModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Ad soyad zorunludur.")]
    [StringLength(100, MinimumLength = 3, ErrorMessage = "Ad soyad 3-100 karakter olmalıdır.")]
    [Display(Name = "Ad soyad")]
    public string AdSoyad { get; set; } = "";

    [Required(ErrorMessage = "E-posta zorunludur.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi girin.")]
    [StringLength(256)]
    [Display(Name = "E-posta")]
    public string Eposta { get; set; } = "";

    [Required(ErrorMessage = "Rol seçin.")]
    [Display(Name = "Rol")]
    public byte RolId { get; set; }

    [Range(1, 50, ErrorMessage = "Sıra 1-50 arasında olmalıdır.")]
    [Display(Name = "Rotasyon sırası")]
    public byte? RotasyonSirasi { get; set; }

    [Display(Name = "Aktif")]
    public bool Aktif { get; set; } = true;

    /// <summary>Yalnızca yeni kullanıcıda zorunlu; düzenlemede boş bırakılırsa şifre değişmez.</summary>
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Şifre en az 8 karakter olmalıdır.")]
    [DataType(DataType.Password)]
    [Display(Name = "Şifre")]
    public string? Sifre { get; set; }
}

public class MusaitsizlikFormModel : IValidatableObject
{
    public int Id { get; set; }

    /// <summary>Yalnızca filo yöneticisi başkası adına kayıt girebilir.</summary>
    [Display(Name = "Sürücü")]
    public int? KullaniciId { get; set; }

    [Required(ErrorMessage = "Başlangıç tarihi zorunludur.")]
    [Display(Name = "Başlangıç")]
    public DateOnly? BaslangicTarihi { get; set; }

    [Required(ErrorMessage = "Bitiş tarihi zorunludur.")]
    [Display(Name = "Bitiş")]
    public DateOnly? BitisTarihi { get; set; }

    [Required(ErrorMessage = "Neden seçin.")]
    [Display(Name = "Neden")]
    public string Neden { get; set; } = "Izin";

    [StringLength(500)]
    [Display(Name = "Açıklama")]
    public string? Aciklama { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext baglam)
    {
        if (BaslangicTarihi is not null && BitisTarihi is not null && BitisTarihi < BaslangicTarihi)
            yield return new ValidationResult("Bitiş tarihi başlangıçtan önce olamaz.", [nameof(BitisTarihi)]);
        if (!Etiketler.MusaitsizlikNedeni.ContainsKey(Neden))
            yield return new ValidationResult("Geçersiz neden.", [nameof(Neden)]);
    }
}

public class TakasFormModel : IValidatableObject
{
    [Required(ErrorMessage = "Birinci haftayı seçin.")]
    [Display(Name = "Birinci hafta")]
    public int? BirinciAtamaId { get; set; }

    [Required(ErrorMessage = "İkinci haftayı seçin.")]
    [Display(Name = "İkinci hafta")]
    public int? IkinciAtamaId { get; set; }

    [Required]
    [Display(Name = "Neden")]
    public string Neden { get; set; } = "Izin";

    [StringLength(500)]
    [Display(Name = "Açıklama")]
    public string? Aciklama { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext baglam)
    {
        // Takas nedenleri müsaitsizlik nedenleriyle aynı listedir (01-sema.sql)
        if (!Etiketler.MusaitsizlikNedeni.ContainsKey(Neden))
            yield return new ValidationResult("Geçersiz neden.", [nameof(Neden)]);
    }
}
